using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RelicFactoryPatch {
    /// <summary>
    /// 遗物稀有度。
    ///
    /// 开关打开时按 (房型 + 该房型第几次, 房内序号) 派生，和卡牌奖励同一套口径，
    /// 于是「第 N 个宝箱 / 第 N 场精英 / 第 N 次商店」的稀有度在两条路线上一致。
    /// 开关关闭时退回旧行为（按序消费 <see cref="CFCRacingMod.EnsureRelicRarityList"/> 的预生成序列）。
    /// </summary>
    [HarmonyPatch(typeof(RelicFactory), "RollRarity", typeof(Rng))]
    public static class PatchRollRarity1 {
        public static bool Prefix(Rng rng, ref RelicRarity __result) {
            if (Determinism.Delegated) {
                return true;
            }
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            if (RelicSupply.Enabled) {
                __result = RelicSupply.RollRarity(runState, runState.CurrentRoom.RoomType);
                return false;
            }
            RelicRarity rarity = RelicRarity.Common;
            // 「续一批 + 取用 + 移除」放在同一次 Modify 里，避免读到与写回不一致的列表。
            CFCRacingMod.RunSave.Modify(runState, save => {
                CFCRacingMod.EnsureRelicRarityList(runState, save);
                rarity = save.relicRarityList[0];
                save.relicRarityList.RemoveAt(0);
            });
            __result = rarity;
            return false;
        }
    }

    /// <summary>
    /// 遗物身份（从前往后取，战斗奖励 / 事件走这里）：改为从「来源 + 稀有度」的袋子取。
    /// </summary>
    [HarmonyPatch(typeof(RelicFactory), "PullNextRelicFromFront",
        [typeof(Player), typeof(RelicRarity), typeof(Func<RelicModel, bool>)])]
    public static class PatchPullNextRelicFromFront {
        public static bool Prefix(Player player, RelicRarity rarity, Func<RelicModel, bool>? filter, ref RelicModel __result) {
            if (Determinism.Delegated || !RelicSupply.Enabled) {
                return true;
            }
            RelicModel? relic = RelicSupply.Draw(player, ((RunState) player.RunState).CurrentRoom.RoomType, rarity, filter);
            __result = relic ?? RelicFactory.FallbackRelic;
            player.RunState.SharedRelicGrabBag.Remove(__result);
            return false;
        }
    }

    /// <summary>
    /// 遗物身份（从后往前取，商店走这里）：与从前往后共用同一套袋子。
    /// 袋子顺序本身就是 seed 派生打乱的，方向没有额外语义。
    /// </summary>
    [HarmonyPatch(typeof(RelicFactory), "PullNextRelicFromBack",
        [typeof(Player), typeof(RelicRarity), typeof(Func<RelicModel, bool>)])]
    public static class PatchPullNextRelicFromBack {
        public static bool Prefix(Player player, RelicRarity rarity, Func<RelicModel, bool>? filter, ref RelicModel __result) {
            if (Determinism.Delegated || !RelicSupply.Enabled) {
                return true;
            }
            RelicModel? relic = RelicSupply.Draw(player, ((RunState) player.RunState).CurrentRoom.RoomType, rarity, filter);
            __result = relic ?? RelicFactory.FallbackRelic;
            player.RunState.SharedRelicGrabBag.Remove(__result);
            return false;
        }
    }

    /// <summary>
    /// 任何途径获得遗物（事件直接给、商店购买、Boss 遗物……）都记为「已取走」，
    /// 否则它还会留在袋子里，下一件就可能重复发同一件。
    /// </summary>
    [HarmonyPatch(typeof(Player), "AddRelicInternal")]
    public static class PatchAddRelicInternal {
        public static void Postfix(Player __instance, RelicModel relic) {
            if (Determinism.Delegated || !RelicSupply.Enabled) {
                return;
            }
            if (__instance.RunState is RunState runState) {
                RelicSupply.Retire(runState, relic.Id.Entry);
            }
        }
    }
}
