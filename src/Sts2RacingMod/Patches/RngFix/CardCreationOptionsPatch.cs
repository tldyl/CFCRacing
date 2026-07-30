using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CardCreationOptionsPatch {
    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithUniformOdds))]
    public static class PatchForNonCombatWithUniformOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            ulong seed = runState.Rng.Seed;
            Rng rng = new Rng(seed + (ulong) (CFCRacingMod.RunSave.Get(runState).eventEntered + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284);
            __result.WithRngOverride(rng);
            CardRarityOddsPatch.PatchEnterRoom.cardRngIndex++;
        }
    }
    
    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithDefaultOdds), typeof(IEnumerable<CardPoolModel>), typeof(Func<CardModel, bool>))]
    public static class PatchForNonCombatWithDefaultOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            ulong seed = runState.Rng.Seed;
            Rng rng = new Rng(seed + (ulong) (CFCRacingMod.RunSave.Get(runState).eventEntered + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284);
            __result.WithRngOverride(rng);
            CardRarityOddsPatch.PatchEnterRoom.cardRngIndex++;
        }
    }
}
