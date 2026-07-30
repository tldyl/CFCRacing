using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class EventRoomPatch {
    [HarmonyPatch(typeof(EventRoom), nameof(EventRoom.EnterInternal))]
    public static class PatchEnterInternal {
        public static void Prefix(EventRoom __instance, IRunState? runState, bool isRestoringRoomStackBase) {
            Sts2RacingMod.RunSave.Modify((RunState)runState, save => {
                save.eventEntered++;
            });
            if (__instance.CanonicalEvent is AncientEventModel) {
                Log.Info("Entered Ancient Event, reset rarity odds.");
                Sts2RacingMod.RunSave.Modify((RunState)runState, save => {
                    save.monsterRarityOdds = -0.05f;
                    save.eliteRarityOdds = -0.05f;
                    save.bossRarityOdds = -0.05f;
                    save.shopRarityOdds = -0.05f;
                    save.ancientVisited++;
                });
            }
        }
    }
}
