using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class NGamePatch {
    [HarmonyPatch(typeof(NGame), "StartRun")]
    public static class PatchStartRun {
        public static void Prefix(NGame __instance, RunState runState) {
            Sts2RacingMod.SLSave.Modify<RaceSLSave>(Sts2RacingMod.SLSaveKey, save => {
                save.restCombatSL = 1;
                save.restEventSL = 1;
            });
            Sts2RacingMod.SLSave.Save(Sts2RacingMod.SLSaveKey);
        }
    }
}
