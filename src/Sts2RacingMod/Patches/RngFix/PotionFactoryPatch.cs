using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PotionFactoryPatch {
    [HarmonyPatch(typeof(PotionFactory), "CreateRandomPotions")]
    public static class PatchCreateRandomPotions {
        public static void Prefix(IEnumerable<PotionModel> options, int count, ref Rng rng) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            Rng ovride = new Rng(runState.GetPlayer((ulong)LocalContext.NetId).PlayerRng.Seed + (ulong)(runSave.randomPotionPopulateCall * 8521 + 2580));
            rng = ovride;
            CFCRacingMod.RunSave.Modify(runState, save => {
                save.randomPotionPopulateCall++;
            });
        }
    }
}
