using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class MerchantRoomPatch {
    [HarmonyPatch(typeof(MerchantRoom), nameof(MerchantRoom.EnterInternal))]
    public static class PatchEnterInternal {
        public static void Prefix(MerchantRoom __instance, IRunState? runState, bool isRestoringRoomStackBase) {
            Sts2RacingMod.RunSave.Modify((RunState)runState, save => {
                save.shopEntered++;
            });
        }
    }
}
