using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PlayerPatch {
    [HarmonyPatch(typeof(Player), nameof(Player.PopulateCombatState))]
    public static class PatchPopulateCombatState {
        public static void Prefix(Player __instance, ref Rng rng, CombatState state) {
            ulong seed = state.RunState.Rng.Seed;
            RaceRunSave runSave = CFCRacingMod.RunSave.Get((RunState) state.RunState);
            switch (state.RunState.CurrentRoom.RoomType) {
                case RoomType.Monster:
                    rng = new Rng(seed + (ulong)runSave.monsterKilled * 5280);
                    break;
                case RoomType.Elite:
                    rng = new Rng(seed + (ulong)runSave.eliteKilled * 5281);
                    break;
                case RoomType.Boss:
                    if (state.RunState.CurrentRoom is CombatRoom combatRoom) {
                        rng = new Rng(StringHelper.GetDeterministicHashCode(combatRoom.Encounter.Id.Entry));
                    } else {
                        rng = new Rng(seed + (ulong)runSave.bossKilled * 5282);
                    }
                    break;
            }
            Dictionary<RunRngType, Rng> _rngs = AccessTools.Field(typeof(RunRngSet), "_rngs").GetValue(state.RunState.Rng) as Dictionary<RunRngType, Rng>;
            _rngs[RunRngType.Shuffle] = rng;
        }
    }
}
