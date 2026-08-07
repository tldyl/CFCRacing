using Godot;
using MegaCrit.Sts2.Core.Assets;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NRaceRunHistoryButton : TextureButton {
    public override void _Ready() {
        Pressed += OnButtonPressed;
    }

    public override void _ExitTree() {
        Pressed -= OnButtonPressed;
    }

    private void OnButtonPressed() {
        if (GetParent().HasNode("RaceRunHistory")) {
            return;
        }
        NRaceRunHistory raceRunHistory = PreloadManager.Cache.GetScene("res://CFCRacingMod/scenes/race_run_history.tscn").Instantiate<NRaceRunHistory>();
        GetParent().AddChild(raceRunHistory);
    }
}
