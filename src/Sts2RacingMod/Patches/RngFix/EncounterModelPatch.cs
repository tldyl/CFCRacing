using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class EncounterModelPatch {
    [HarmonyPatch(typeof(EncounterModel), "GenerateMonstersWithSlots")]
    public static class PatchGenerateMonstersWithSlots {
        public static void Prefix(EncounterModel __instance, IRunState runState) {
            __instance.AssertMutable();
            if (runState is not RunState runState1) {
                return;
            }
            RaceRunSave runSave = Sts2RacingMod.RunSave.Get(runState1);
            Rng rng;
            switch (__instance.RoomType) {
                case RoomType.Monster:
                    rng = new Rng((uint) (runState.Rng.Seed + runSave.monsterKilled + StringHelper.GetDeterministicHashCode(__instance.Id.Entry)));
                    break;
                case RoomType.Elite:
                    rng = new Rng((uint) (runState.Rng.Seed + runSave.eliteKilled + StringHelper.GetDeterministicHashCode(__instance.Id.Entry)));
                    break;
                case RoomType.Boss:
                    rng = new Rng((uint) (runState.Rng.Seed + runSave.bossKilled + StringHelper.GetDeterministicHashCode(__instance.Id.Entry)));
                    break;
                default:
                    rng = new Rng((uint) (runState.Rng.Seed + runSave.eventEntered + StringHelper.GetDeterministicHashCode(__instance.Id.Entry)));
                    break;
            }
            AccessTools.Field(typeof(EncounterModel), "_rng").SetValue(__instance, rng);
        }
    }
}
