using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PotionRewardOddsPatch {
    /// <summary>
    /// 药水掉落 roll 的流按房间派生，不再按「调用次数」计数。
    ///
    /// 原版 <see cref="PotionRewardOdds.Roll"/> 在 Hook.ShouldForcePotionReward 命中时会提前
    /// return，根本不消耗 RNG；以前在 Prefix 里无条件 randomPotionDropCall++，等于把
    /// 「白象雕像/事件强制掉落」也算成一次消耗，让之后的药水序列整体错位。
    /// 这里只在 Prefix 里换掉本次 roll 用的实例（不消耗、不计数），与原版消耗行为严格对齐。
    /// </summary>
    [HarmonyPatch(typeof(PotionRewardOdds), nameof(PotionRewardOdds.Roll))]
    public static class PatchRoll {
        public static void Prefix(PotionRewardOdds __instance, Player player, RoomType roomType) {
            if (Determinism.Delegated) {
                return;
            }
            if (player.RunState is not RunState runState) {
                return;
            }
            string scope = RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(runState), roomType);
            AccessTools.Field(typeof(AbstractOdds), "_rng").SetValue(
                __instance,
                RngSeeds.New(runState.Rng.Seed, "potion.drop", scope));
        }
    }
}
