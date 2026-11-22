using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class EncounterModelPatch {
    [HarmonyPatch(typeof(EncounterModel), "GenerateMonstersWithSlots")]
    public static class PatchGenerateMonstersWithSlots {
        public static void Prefix(EncounterModel __instance, IRunState runState) {
            __instance.AssertMutable();
            if (Determinism.Delegated) {
                return;
            }
            if (runState is not RunState state) {
                return;
            }
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(state);
            // 作用域 = 房型 + 该房型计数器，保证「不同路线的第 N 场战斗」拿到同一个怪物构成。
            string scope = RoomOrdinals.Scope(runSave, state.CurrentRoom.RoomType);
            long encounterHash = unchecked((long) StringHelper.GetDeterministicHashCode(__instance.Id.Entry));
            Rng rng = RngSeeds.New(state.Rng.Seed, "encounter.monsters", scope, encounterHash);
            AccessTools.Field(typeof(EncounterModel), "_rng").SetValue(__instance, rng);
        }
    }
}
