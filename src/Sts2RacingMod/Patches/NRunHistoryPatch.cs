using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using Sts2RacingMod.Sts2RacingMod.Nodes;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class NRunHistoryPatch {
    [HarmonyPatch(typeof(NRunHistory), nameof(NRunHistory._Ready))]
    public static class PatchReady {
        public static void Postfix(NRunHistory __instance) {
            NRaceRunHistoryButton button = PreloadManager.Cache.GetScene("res://CFCRacingMod/scenes/race_run_history_button.tscn").Instantiate<NRaceRunHistoryButton>();
            button.Position = new Vector2(800, 964);
            __instance.AddChild(button);
        }
    }
}
