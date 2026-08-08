using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CardCreationOptionsPatch {
    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithUniformOdds))]
    public static class PatchForNonCombatWithUniformOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            ulong seed = runState.Rng.Seed;
            int index = runState.CurrentRoom is EventRoom {CanonicalEvent: AncientEventModel} ? CFCRacingMod.RunSave.Get(runState).ancientVisited : CFCRacingMod.RunSave.Get(runState).eventEntered;
            Rng rng = new Rng(seed + (ulong) (index + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284);
            __result.WithRngOverride(rng);
            CardRarityOddsPatch.PatchEnterRoom.cardRngIndex++;
        }
    }
    
    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithDefaultOdds), typeof(IEnumerable<CardPoolModel>), typeof(Func<CardModel, bool>))]
    public static class PatchForNonCombatWithDefaultOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            ulong seed = runState.Rng.Seed;
            int index = runState.CurrentRoom is EventRoom {CanonicalEvent: AncientEventModel} ? CFCRacingMod.RunSave.Get(runState).ancientVisited : CFCRacingMod.RunSave.Get(runState).eventEntered;
            Rng rng = new Rng(seed + (ulong) (index + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284);
            __result.WithRngOverride(rng);
            CardRarityOddsPatch.PatchEnterRoom.cardRngIndex++;
        }
    }

    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForRoom))]
    public static class PatchForRoom {
        public static void Postfix(Player player, RoomType roomType, ref CardCreationOptions __result) {
            RunState runState = (RunState) player.RunState;
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            ulong seed = runState.Rng.Seed;
            seed += runState.CurrentRoom.RoomType switch {
                RoomType.Monster => (ulong)(runSave.monsterKilled + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284,
                RoomType.Elite => (ulong)(runSave.eliteKilled + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284,
                RoomType.Boss => (ulong)(runSave.bossKilled + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284,
                RoomType.Shop => (ulong)(runSave.shopEntered + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284,
                RoomType.Event => throw new InvalidOperationException("ForRoom should not be used in event rooms"),
                _ => (ulong)(runSave.monsterKilled + CardRarityOddsPatch.PatchEnterRoom.cardRngIndex) * 5284
            };
            Rng rng = new Rng(seed);
            __result.WithRngOverride(rng);
            CardRarityOddsPatch.PatchEnterRoom.cardRngIndex++;
        }
    }
}
