using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PlayerPatch {
    /// <summary>
    /// 战斗开场洗牌流：按 (房间, 本局第几场战斗, 遭遇战) 派生。
    ///
    /// 原来 Boss 战分支是 new Rng(hash(encounterId))，完全不含 run seed ——
    /// 所有种子下同一 Boss 的首抽顺序完全一样，等于可以背板。现在统一混入 run seed。
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.PopulateCombatState))]
    public static class PatchPopulateCombatState {
        public static void Prefix(Player __instance, ref Rng rng, CombatState state) {
            RunState runState = (RunState) state.RunState;
            RaceRunSave runSave = CFCRacingMod.RunSave.Get(runState);
            string roomKey = RoomOrdinals.RoomKey(runState, runState.CurrentRoom.RoomType);
            long combatIndex = RoomOrdinals.CombatIndex(runSave, runState.CurrentRoom.RoomType);
            long encounterHash = runState.CurrentRoom is CombatRoom combatRoom
                ? unchecked((long) StringHelper.GetDeterministicHashCode(combatRoom.Encounter.Id.Entry))
                : 0L;
            rng = RngSeeds.New(runState.Rng.Seed, "combat.shuffle", roomKey, combatIndex, encounterHash);

            // 战斗内的重洗（CardPileCmd.Shuffle）走的是 RunRngSet.Shuffle，必须指向同一个新实例。
            Dictionary<RunRngType, Rng> rngs = (Dictionary<RunRngType, Rng>) AccessTools.Field(typeof(RunRngSet), "_rngs").GetValue(runState.Rng)!;
            rngs[RunRngType.Shuffle] = rng;
        }
    }
}
