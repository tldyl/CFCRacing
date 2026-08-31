using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RelicFactoryPatch {
    [HarmonyPatch(typeof(RelicFactory), "RollRarity", typeof(Rng))]
    public static class PatchRollRarity1 {
        public static bool Prefix(Rng rng, ref RelicRarity __result) {
            __result = CFCRacingMod.RunSave.Get(RunManager.Instance.DebugOnlyGetState()).relicRarityList[0];
            CFCRacingMod.RunSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                save.relicRarityList.RemoveAt(0);
            });
            return false;
        }
    }
}
