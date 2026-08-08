using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class NonupeipePatch {
    [HarmonyPatch(typeof(Nonupeipe), "get_OptionPool")]
    public static class PatchGetOptionPool {
        public static bool Prefix(Nonupeipe __instance, ref IEnumerable<EventOption> __result) {
            if (!CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).MassAuditionMode) {
                return true;
            }

            __result = [
                RelicOption<BlessedAntler>(__instance),
                RelicOption<BrilliantScarf>(__instance),
                RelicOption<DelicateFrond>(__instance),
                RelicOption<DiamondDiadem>(__instance),
                RelicOption<Glitter>(__instance),
                RelicOption<JewelryBox>(__instance),
                RelicOption<LoomingFruit>(__instance),
                RelicOption<SignetRing>(__instance)
            ];
            return false;
        }
        
        private static EventOption RelicOption<T>(Nonupeipe __instance, string pageName = "INITIAL", string? customDonePage = null) where T : RelicModel {
            return (EventOption) AccessTools.Method(typeof(AncientEventModel), "RelicOption", [typeof(string), typeof(string)], [typeof(T)]).Invoke(__instance, [pageName, customDonePage]);
        }
    }
}
