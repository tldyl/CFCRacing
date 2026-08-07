using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Exceptions;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NRaceRunHistoryEntry : Control {
    private RunHistory _runHistory;
    private RaceStatSave _raceStatSave;
    public RunHistory RunHistory => _runHistory;
    public RaceStatSave RaceStatSave => _raceStatSave;
    private int index;
    public int Index => index;
    
    public static NRaceRunHistoryEntry Create(RunHistory runHistory, RaceStatSave raceStatSave, int index) {
        NRaceRunHistoryEntry ret = PreloadManager.Cache.GetScene("res://CFCRacingMod/scenes/race_run_history_entry.tscn").Instantiate<NRaceRunHistoryEntry>();
        ret._runHistory = runHistory;
        ret._raceStatSave = raceStatSave;
        ret.index = index;
        return ret;
    }

    public override void _Ready() {
        if (_runHistory.Win) {
            GetNode<ColorRect>("ColorRect").Color = Color.FromHtml("2abb27");
        }
        try {
            CharacterModel characterModel = ModelDb.GetById<CharacterModel>(_runHistory.Players[0].Character);
            GetNode<TextureRect>("TextureRect").Texture = characterModel.CharacterSelectIcon;
        } catch (ModelNotFoundException e) {
            
        }
    }
}
