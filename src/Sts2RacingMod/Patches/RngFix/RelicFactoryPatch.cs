using HarmonyLib;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RelicFactoryPatch {
    [HarmonyPatch(typeof(RelicFactory), "RollRarity", typeof(Rng))]
    public static class PatchRollRarity1 {
        public static void Prefix(ref Rng rng) {
            RaceRunSave runSave = Sts2RacingMod.RunSave.Get(RunManager.Instance.DebugOnlyGetState());
            Sts2RacingMod.RunSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                save.randomRelicDropped++;
            });
            rng = new Rng(RunManager.Instance.DebugOnlyGetState().Rng.Seed + (uint)runSave.randomRelicDropped * 2584);
        }
    }
}
