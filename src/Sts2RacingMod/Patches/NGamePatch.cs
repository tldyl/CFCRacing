using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class NGamePatch {
    [HarmonyPatch(typeof(NGame), "StartRun")]
    public static class PatchStartRun {
        public static ulong outCombatTimestamp;
        public static ulong inCombatTimestamp;
        
        public static void Prefix(NGame __instance, RunState runState) {
            CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
                save.restCombatSL = 1;
                save.restEventSL = 1;
            });
            CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
            CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
                save.inCombatTime = 0;
                save.outCombatTime = 0;
                save.cardsPlayed = 0;
                save.act1To2Time = 0;
                save.act2To3Time = 0;
            });
            CFCRacingMod.ConfigSave.Save(CFCRacingMod.CurrentStatRunSaveKey);
            outCombatTimestamp = Time.GetTicksUsec();
        }
    }
}
