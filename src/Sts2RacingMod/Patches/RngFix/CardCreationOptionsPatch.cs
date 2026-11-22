using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CardCreationOptionsPatch {
    // 注意：这里的种子以前是 seed + (计数器 + cardRngIndex) * 5284，
    // 把「房间计数」和「房间内序号」加在一起，会让本房间第 2 次生成与下房间第 1 次生成撞成同一个种子。
    // 现在两维分开传入派生函数：房间用 roomKey（含楼层）标识，房间内用持久化序号。

    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithUniformOdds))]
    public static class PatchForNonCombatWithUniformOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            Apply(__result);
        }

        internal static void Apply(CardCreationOptions result) {
            if (Determinism.Delegated) {
                return;
            }
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            RoomType roomType = runState.CurrentRoom.RoomType;
            string scope = RoomOrdinals.Scope(runSave, roomType);
            string purpose = runState.CurrentRoom is EventRoom {CanonicalEvent: AncientEventModel} ? "card.ancient" : "card.event";
            int index = RoomOrdinals.Take(runState, purpose, scope);
            result.WithRngOverride(RngSeeds.New(runState.Rng.Seed, purpose, scope, index));
        }
    }
    
    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForNonCombatWithDefaultOdds), typeof(IEnumerable<CardPoolModel>), typeof(Func<CardModel, bool>))]
    public static class PatchForNonCombatWithDefaultOdds {
        public static void Postfix(IEnumerable<CardPoolModel> cardPools, Func<CardModel, bool>? cardPoolFilter, ref CardCreationOptions __result) {
            PatchForNonCombatWithUniformOdds.Apply(__result);
        }
    }

    [HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.ForRoom))]
    public static class PatchForRoom {
        public static void Postfix(Player player, RoomType roomType, ref CardCreationOptions __result) {
            if (Determinism.Delegated) {
                return;
            }
            RunState runState = (RunState) player.RunState;
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            // 用「进入房间时」的作用域，同一房间内多组奖励（含额外掉牌）序号单调递增。
            string scope = RoomOrdinals.CardRewardScope(runSave, roomType);
            int index = RoomOrdinals.Take(runState, "card.reward", scope);
            __result.WithRngOverride(RngSeeds.New(runState.Rng.Seed, "card.reward", scope, index));
        }
    }
}
