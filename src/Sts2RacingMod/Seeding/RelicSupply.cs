using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 接管遗物抽取，让「第 N 个宝箱 / 第 N 场精英 / 第 N 次商店」的遗物在两条路线上尽量一致。
///
/// 原版的问题是两层耦合：
///   * 稀有度：<c>RelicFactory.RollRarity</c> 只有一个全局序列，路线一变，「第 N 次抽遗物」
///     就落在不同房间，稀有度整体平移；
///   * 身份：<c>RelicGrabBag</c> 全局按稀有度 FIFO，谁先被抽走取决于路线。
///
/// 这里改成：
///   * 稀有度按 (房型, 该房型计数器, 房内序号) 派生 —— 和卡牌奖励同一套口径；
///   * 身份按「来源 + 稀有度」分袋，每个袋子有自己的固定顺序（由 seed 派生排序、落盘），
///     抽取时取袋内第一个「未被取走、合法、通过 filter」的项。
///
/// 注意：遗物是全局唯一的，所以当一个来源抽走了某个遗物，别的袋子里同一件也会被跳过。
/// 这种跨来源的互相影响无法完全消除（Seedline 也只能用 borrow 缓解），
/// 分袋的价值是把影响局部化：绝大多数情况下「第 N 个宝箱」在两条路线上是同一件。
/// </summary>
public static class RelicSupply {
    /// <summary>开局时把玩家已有遗物记为「已取走」（初始遗物等）。</summary>
    public static void Initialize(RunState runState) {
        if (!Enabled) {
            return;
        }
        try {
            List<string> taken = [];
            foreach (Player player in runState.Players) {
                foreach (RelicModel relic in player.Relics) {
                    if (!taken.Contains(relic.Id.Entry)) {
                        taken.Add(relic.Id.Entry);
                    }
                }
            }
            CFCRacingMod.RunSave.Modify(runState, save => {
                save.takenRelics ??= [];
                foreach (string id in taken) {
                    if (!save.takenRelics.Contains(id)) {
                        save.takenRelics.Add(id);
                    }
                }
            });
        } catch (Exception e) {
            MegaCrit.Sts2.Core.Logging.Log.Warn($"[CFCRacingMod] 初始化遗物袋失败：{e.Message}");
        }
    }

    public static bool Enabled {
        get {
            try {
                return CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).deterministicRelics;
            } catch {
                return false;
            }
        }
    }

    /// <summary>把房型映射成遗物来源（分袋用）。</summary>
    public static string SourceOf(RoomType roomType) {
        return roomType switch {
            RoomType.Treasure => "chest",
            RoomType.Shop => "shop",
            RoomType.Event => "event",
            _ => "combat"
        };
    }

    /// <summary>稀有度：按 (房型 + 计数器, 房内序号) 派生，跨路线对齐。</summary>
    public static RelicRarity RollRarity(RunState runState, RoomType roomType) {
        RaceRunSave save = CFCRacingMod.RunSave.Get(runState);
        string scope = RoomOrdinals.Scope(save, roomType);
        int index = RoomOrdinals.Take(runState, "relic.rarity", scope);
        Rng rng = RngSeeds.New(runState.Rng.Seed, "relic.rarity", scope, index);
        float value = rng.NextFloat();
        return value < 0.5f ? RelicRarity.Common : value < 0.83f ? RelicRarity.Uncommon : RelicRarity.Rare;
    }

    /// <summary>从「来源 + 稀有度」的袋子里取下一件遗物；取不到返回 null（调用方回退到 Circlet）。</summary>
    public static RelicModel? Draw(Player player, RoomType roomType, RelicRarity rarity, Func<RelicModel, bool>? filter) {
        RunState runState = (RunState) player.RunState;
        RaceRunSave save = CFCRacingMod.RunSave.Get(runState);
        string source = SourceOf(roomType);
        string bagKey = $"{source}|{rarity}";
        List<string> order = EnsureOrder(player, runState, bagKey, rarity);
        Dictionary<string, RelicModel> byId = Pool(player)
            .Where(relic => relic.Rarity == rarity)
            .ToDictionary(relic => relic.Id.Entry, StringComparer.Ordinal);
        HashSet<string> taken = save.takenRelics.ToHashSet(StringComparer.Ordinal);

        for (int i = 0; i < order.Count; i++) {
            string id = order[i];
            if (taken.Contains(id)) {
                continue;
            }
            if (!byId.TryGetValue(id, out RelicModel? relic)) {
                continue;
            }
            if (!relic.IsAllowed(runState)) {
                continue;
            }
            if (filter != null && !filter(relic)) {
                continue;
            }
            Retire(runState, id);
            // 轨迹里记下「哪个袋子、第几个位置、命中哪件」，赛后能直接看出遗物层面的差异。
            RaceTrace.Record("relic.draw", bagKey,
                [i, unchecked((long) StringHelper.GetDeterministicHashCode(id))],
                RngSeeds.Derive(runState.Rng.Seed, "relic.draw", bagKey, i));
            return relic;
        }
        MegaCrit.Sts2.Core.Logging.Log.Warn($"[CFCRacingMod] 遗物袋已空：{bagKey}");
        return null;
    }

    /// <summary>标记某件遗物本局已经取走（获得遗物时调用，保证不会被再抽到）。</summary>
    public static void Retire(RunState runState, string relicId) {
        CFCRacingMod.RunSave.Modify(runState, save => {
            save.takenRelics ??= [];
            if (!save.takenRelics.Contains(relicId)) {
                save.takenRelics.Add(relicId);
            }
        });
    }

    /// <summary>袋子内遗物的固定顺序：由 (run seed, 袋子 key, 遗物 id) 派生排序，首次使用时构建并落盘。</summary>
    private static List<string> EnsureOrder(Player player, RunState runState, string bagKey, RelicRarity rarity) {
        RaceRunSave save = CFCRacingMod.RunSave.Get(runState);
        List<RelicModel> pool = Pool(player).Where(relic => relic.Rarity == rarity).ToList();
        HashSet<string> poolIds = pool.Select(relic => relic.Id.Entry).ToHashSet(StringComparer.Ordinal);
        if (save.relicOrders.TryGetValue(bagKey, out List<string>? cached) && cached is {Count: > 0}) {
            // 池子内容理论上不变；若真变了（换角色/解锁变化）就重建。
            if (cached.All(poolIds.Contains)) {
                return cached;
            }
        }
        List<string> ordered = pool
            .OrderBy(relic => RngSeeds.Derive(runState.Rng.Seed, "relic.order", bagKey,
                unchecked((long) StringHelper.GetDeterministicHashCode(relic.Id.Entry))))
            .ThenBy(relic => relic.Id.Entry, StringComparer.Ordinal)
            .Select(relic => relic.Id.Entry)
            .ToList();
        CFCRacingMod.RunSave.Modify(runState, save1 => {
            save1.relicOrders ??= [];
            save1.relicOrders[bagKey] = ordered;
        });
        return ordered;
    }

    private static IEnumerable<RelicModel> Pool(Player player) {
        return ModelDb.RelicPool<SharedRelicPool>()
            .GetUnlockedRelics(player.UnlockState)
            .Concat(player.Character.RelicPool.GetUnlockedRelics(player.UnlockState));
    }
}
