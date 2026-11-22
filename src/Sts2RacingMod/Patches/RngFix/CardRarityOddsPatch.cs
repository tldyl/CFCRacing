using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;
using STS2RitsuLib.RunData;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CardRarityOddsPatch {
    [HarmonyPatch(typeof(CardRarityOdds), nameof(CardRarityOdds.Roll))]
    public static class PatchRoll {
        public static void Prefix(CardRarityOdds __instance, CardRarityOddsType type) {
            if (Determinism.Delegated) {
                return;
            }
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            float replacedValue = type switch {
                CardRarityOddsType.RegularEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds,
                CardRarityOddsType.EliteEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).eliteRarityOdds,
                CardRarityOddsType.BossEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).bossRarityOdds,
                CardRarityOddsType.Shop => runSave.Get(RunManager.Instance.DebugOnlyGetState()).shopRarityOdds,
                _ => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds
            };
            AccessTools.PropertySetter(typeof(CardRarityOdds), "CurrentValue").Invoke(__instance, [replacedValue]);
        }

        public static void Postfix(CardRarityOdds __instance, CardRarityOddsType type, CardRarity __result) {
            if (Determinism.Delegated) {
                return;
            }
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            runSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                if (__result == CardRarity.Rare) {
                    switch (type) {
                        case CardRarityOddsType.RegularEncounter:
                        case CardRarityOddsType.Uniform:
                            save.monsterRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.EliteEncounter:
                            save.eliteRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.BossEncounter:
                            save.bossRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.Shop:
                            save.shopRarityOdds = -0.05f;
                            break;
                    }
                } else {
                    switch (type) {
                        case CardRarityOddsType.RegularEncounter:
                        case CardRarityOddsType.Uniform:
                            save.monsterRarityOdds = Math.Min(save.monsterRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.EliteEncounter:
                            save.eliteRarityOdds = Math.Min(save.eliteRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.BossEncounter:
                            save.bossRarityOdds = Math.Min(save.bossRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.Shop:
                            save.shopRarityOdds = Math.Min(save.shopRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                    }
                }
            });
        }
    }

    /// <summary>
    /// 进入房间时重建与本房间绑定的随机流。
    ///
    /// 原来这里只替换 <see cref="PlayerRngType.Rewards"/>，而 <see cref="CardRarityOdds"/> 在
    /// <see cref="PlayerOddsSet"/> 构造时就抓住了旧实例，于是「稀有度 roll」和「卡牌生成」实际跑在
    /// 两条互不相干、种子公式也不一样的流上，还得靠静态字段 shouldResetRarityRng 在第一次 roll 时
    /// 补一次 Reinitialise。现在两个流都在这里显式重建，各用各的 purpose：
    ///   * rewards.generic —— 房间奖励兜底流（原版 PlayerRngType.Rewards）
    ///   * rewards.rarity  —— 卡牌稀有度 pity 的 roll 流（CardRarityOdds 持有的实例）
    /// </summary>
    [HarmonyPatch(typeof(AbstractRoom), "Enter")]
    public static class PatchEnterRoom {
        public static void Prefix(AbstractRoom __instance, IRunState? runState, bool isRestoringRoomStackBase) {
            if (Determinism.Delegated) {
                return;
            }
            if (runState is not RunState state) {
                return;
            }
            // 宝箱要按「第几个宝箱」对齐，进入时先自增，后续同一房间内读到的 scope 才是本个宝箱的编号。
            if (__instance.RoomType == RoomType.Treasure) {
                CFCRacingMod.RunSave.Modify(state, save => save.treasureEntered++);
            }
            // 作用域 = 房型 + 该房型的计数器（进入时尚未递增，所以是「第 N 场」这一侧）。
            string scope = RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(state), __instance.RoomType);
            // 记下来给本房间内的卡牌奖励用：同一房间内所有 CardReward 共享这个作用域，
            // 序号才能单调递增（否则额外奖励/基础奖励各自从 0 开始，可能撞成同一组牌）。
            RoomOrdinals.SetRoomScope(state, scope);

            ulong seed = state.Rng.Seed;
            // 这两条流每个玩家各要一个独立实例，所以走 Derive + 手动记一次轨迹，
            // 避免按玩家数重复记录。
            ulong rewardsSeed = RngSeeds.Derive(seed, "rewards.generic", scope);
            ulong raritySeed = RngSeeds.Derive(seed, "rewards.rarity", scope);
            RaceTrace.Record("rewards.generic", scope, [], rewardsSeed);
            RaceTrace.Record("rewards.rarity", scope, [], raritySeed);
            // 每进入一个房间落一次盘：崩溃时最多丢一个房间的轨迹。
            RaceTrace.Flush();

            foreach (Player player in state.Players) {
                // 每个玩家必须持有独立实例，不能用同一个 Rng 对象共享（否则互相推进）。
                Dictionary<PlayerRngType, Rng> rngs =
                    (Dictionary<PlayerRngType, Rng>) AccessTools.Field(typeof(PlayerRngSet), "_rngs").GetValue(player.PlayerRng)!;
                rngs[PlayerRngType.Rewards] = new Rng(rewardsSeed);
                AccessTools.Field(typeof(AbstractOdds), "_rng").SetValue(player.PlayerOdds.CardRarity, new Rng(raritySeed));
            }
        }
    }

    [HarmonyPatch(typeof(CardRarityOdds), "RollWithoutChangingFutureOdds", [typeof(CardRarityOddsType), typeof(Rng)])]
    public static class PatchRollWithoutChangingFutureOdds1 {
        public static void Prefix(CardRarityOdds __instance, CardRarityOddsType oddsType) {
            if (Determinism.Delegated) {
                return;
            }
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            float replacedValue = oddsType switch {
                CardRarityOddsType.RegularEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds,
                CardRarityOddsType.EliteEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).eliteRarityOdds,
                CardRarityOddsType.BossEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).bossRarityOdds,
                CardRarityOddsType.Shop => runSave.Get(RunManager.Instance.DebugOnlyGetState()).shopRarityOdds,
                _ => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds
            };
            AccessTools.PropertySetter(typeof(CardRarityOdds), "CurrentValue").Invoke(__instance, [replacedValue]);
        }
    }
}
