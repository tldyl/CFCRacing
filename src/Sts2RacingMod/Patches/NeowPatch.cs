using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class NeowPatch {
    [HarmonyPatch(typeof(Neow), "get_PositiveOptions")]
    public static class PatchGetPositiveOptions {
        public static bool Prefix(NeowPatch __instance, ref IEnumerable<EventOption> __result) {
            if (!CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).MassAuditionMode) {
                return true;
            }
            __result = [
                RelicOption<ArcaneScroll>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<BoomingConch>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<FishingRod>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<GoldenPearl>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<Kaleidoscope>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<LeadPaperweight>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<LostCoffer>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<MassiveScroll>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<NeowsTorment>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<NewLeaf>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<PhialHolster>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<PreciseScissors>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description"),
                RelicOption<ScrollBoxes>(__instance, customDonePage: "NEOW.pages.DONE.POSITIVE.description")
            ];
            return false;
        }

        private static EventOption RelicOption<T>(NeowPatch __instance, string pageName = "INITIAL", string? customDonePage = null) where T : RelicModel {
            return (EventOption) AccessTools.Method(typeof(AncientEventModel), "RelicOption", [typeof(string), typeof(string)], [typeof(T)]).Invoke(__instance, [pageName, customDonePage]);
        }
    }
}
