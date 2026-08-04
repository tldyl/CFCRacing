using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib.Data;

namespace Sts2RacingMod.Sts2RacingMod.Patches;
public class SLPatch {
    public static bool isScreenOn;

    [HarmonyPatch(typeof(NRewardsScreen), "ShowScreen")]
    public static class Patch1 {
        public static void Prefix() {
            isScreenOn = true;
        }
    }

    [HarmonyPatch(typeof(RunManager), "EnterRoom")]
    public static class Patch2 {
        public static void Prefix() {
            isScreenOn = false;
        }
    }

    [HarmonyPatch(typeof(NPauseMenu), "OnSaveAndQuitButtonPressed")]
    public static class PatchOnSaveAndQuitButtonPressed {
        public static bool Prefix(NPauseMenu __instance, NButton _) {
            ModDataStore slSave = CFCRacingMod.SLSave;
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RaceSLSave raceSlSave = slSave.Get<RaceSLSave>(CFCRacingMod.SLSaveKey);
            if (isScreenOn) {
                if (raceSlSave.restEventSL > 0) {
                    slSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => save.restEventSL--);
                    slSave.Save(CFCRacingMod.SLSaveKey);
                    return true;
                }
                return false;
            }
            if (RunManager.Instance.DebugOnlyGetState().BaseRoom is EventRoom) {
                if (raceSlSave.restEventSL > 0) {
                    slSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => save.restEventSL--);
                    slSave.Save(CFCRacingMod.SLSaveKey);
                    return true;
                }
                if (raceSlSave.restCombatSL > 0) {
                    slSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => save.restCombatSL--);
                    slSave.Save(CFCRacingMod.SLSaveKey);
                    return true;
                }
                return false;
            }
            if (NRun.Instance.CombatRoom != null) {
                if (raceSlSave.restCombatSL > 0) {
                    slSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => save.restCombatSL--);
                    slSave.Save(CFCRacingMod.SLSaveKey);
                    return true;
                }
                return false;
            }
            if (raceSlSave.restEventSL > 0) {
                slSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => save.restEventSL--);
                slSave.Save(CFCRacingMod.SLSaveKey);
                return true;
            }
            return false;
        }
    }
}
