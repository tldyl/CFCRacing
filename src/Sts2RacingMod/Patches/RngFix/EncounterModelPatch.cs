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
            if (runState is not RunState state) {
                return;
            }
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(state);
            // roomKey 带楼层，combatIndex 带「本局第几场战斗」，两者都参与派生：
            // 前者保证不同楼层/不同房间类型不同，后者保证同一层内的多场战斗（例如事件里连续两场）不撞。
            string roomKey = RoomOrdinals.RoomKey(state, state.CurrentRoom.RoomType);
            long combatIndex = RoomOrdinals.CombatIndex(runSave, __instance.RoomType);
            long encounterHash = unchecked((long) StringHelper.GetDeterministicHashCode(__instance.Id.Entry));
            Rng rng = RngSeeds.New(state.Rng.Seed, "encounter.monsters", roomKey, combatIndex, encounterHash);
            AccessTools.Field(typeof(EncounterModel), "_rng").SetValue(__instance, rng);
        }
    }
}
