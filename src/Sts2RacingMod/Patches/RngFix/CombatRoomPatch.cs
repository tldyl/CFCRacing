using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CombatRoomPatch {
    [HarmonyPatch(typeof(CombatRoom), nameof(CombatRoom.OfferRoomEndRewards))]
    public static class PatchOfferRoomEndRewards {
        public static void Prefix(CombatRoom __instance) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            switch (__instance.RoomType) {
                case RoomType.Monster:
                    Sts2RacingMod.RunSave.Modify(runState, save => {
                        save.monsterKilled++;
                    });
                    break;
                case RoomType.Elite:
                    Sts2RacingMod.RunSave.Modify(runState, save => {
                        save.eliteKilled++;
                    });
                    break;
                case RoomType.Boss:
                    Sts2RacingMod.RunSave.Modify(runState, save => {
                        save.bossKilled++;
                    });
                    break;
            }
        }
    }
}
