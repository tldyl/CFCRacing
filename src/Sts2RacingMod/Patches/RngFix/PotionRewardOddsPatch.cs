using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PotionRewardOddsPatch {
    [HarmonyPatch(typeof(PotionRewardOdds), nameof(PotionRewardOdds.Roll))]
    public static class PatchRoll {
        public static void Prefix(PotionRewardOdds __instance, Player player, RoomType roomType) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            Rng ovride = new Rng(runState.GetPlayer((ulong)LocalContext.NetId).PlayerRng.Seed + (ulong)(runSave.randomPotionDropCall * 8520 + 2580));
            AccessTools.Field(typeof(AbstractOdds), "_rng").SetValue(__instance, ovride);
            CFCRacingMod.RunSave.Modify(runState, save => {
                save.randomPotionDropCall++;
            });
        }
    }
}
