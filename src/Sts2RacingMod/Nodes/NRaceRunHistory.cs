using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NRaceRunHistory : Control {
    private Line2D displayedData;
    private Path2D avgGameLength;
    private Path2D cps;
    private Path2D avg1To2Time;
    private Path2D avg2To3Time;
    private Path2D winRate;
    private GridContainer gridContainer;
    private Button closeButton;
    private NRaceRunHistorySelector leftSelector;
    private NRaceRunHistorySelector rightSelector;
    private bool isClosing;
    private OrderedDictionary<RunHistory, RaceStatSave> raceStatSaveByRunHistory;
    
    public override void _Ready() {
        displayedData = GetNode<Line2D>("%DisplayedData");
        avgGameLength = GetNode<Path2D>("%AvgGameLength");
        avgGameLength.GetNode<Label>("Label").Connect(Godot.Control.SignalName.MouseEntered, Callable.From(ShowAvgGameLengthDetail));
        avgGameLength.GetNode<Label>("Label").Connect(Godot.Control.SignalName.MouseExited, Callable.From(HideDetail));
        cps = GetNode<Path2D>("%CPS");
        cps.GetNode<Label>("Label").Connect(Godot.Control.SignalName.MouseEntered, Callable.From(ShowCpsDetail));
        cps.GetNode<Label>("Label").Connect(Godot.Control.SignalName.MouseExited, Callable.From(HideDetail));
        avg1To2Time = GetNode<Path2D>("%Avg1To2Time");
        avg2To3Time = GetNode<Path2D>("%Avg2To3Time");
        winRate = GetNode<Path2D>("%WinRate");
        gridContainer = GetNode<GridContainer>("%GridContainer");
        closeButton = GetNode<Button>("%CloseButton");
        leftSelector = GetNode<NRaceRunHistorySelector>("%LeftSelector");
        leftSelector.lowerBoundSelector = true;
        leftSelector.raceRunHistory = this;
        rightSelector = GetNode<NRaceRunHistorySelector>("%RightSelector");
        rightSelector.raceRunHistory = this;
        leftSelector.anotherSelector = rightSelector;
        rightSelector.anotherSelector = leftSelector;

        closeButton.Pressed += OnCloseButtonPressed;
        Tween tween = GetParent().CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(GetNode("Content"), "global_position:y", 0, 0.5);
        
        RunHistory? currentRunHistory = (RunHistory) AccessTools.Field(typeof(NRunHistory), "_history").GetValue(GetParent<NRunHistory>());
        BoundedRaceStatSave boundedRaceStatSave = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
        List<string> runHistoryNames = SaveManager.Instance.GetAllRunHistoryNames();
        raceStatSaveByRunHistory = new OrderedDictionary<RunHistory, RaceStatSave>();
        if (boundedRaceStatSave.boundedRuns != null) {
            foreach (string runName in boundedRaceStatSave.boundedRuns.Reverse()) {
                if (runHistoryNames.Contains(runName + ".run")) {
                    raceStatSaveByRunHistory.Add(SaveManager.Instance.LoadRunHistory(runName + ".run").SaveData, CFCRacingMod.ConfigSave.Get<RaceStatSave>(CFCRacingMod.RaceRunHistoryPrefix + runName));
                }
            }
            int index = 0;
            foreach (RunHistory runHistory in raceStatSaveByRunHistory.Keys) {
                NRaceRunHistoryEntry entry = NRaceRunHistoryEntry.Create(runHistory, raceStatSaveByRunHistory[runHistory], index);
                gridContainer.AddChild(entry);
                index++;
            }
            if (currentRunHistory != null) {
                currentRunHistory = raceStatSaveByRunHistory.Keys.FirstOrDefault(h => h.StartTime == currentRunHistory.StartTime);
            }
            if (currentRunHistory != null) {
                leftSelector.Visible = true;
                rightSelector.Visible = true;
                GetTree().ProcessFrame += InitializeSelectorPosition;
                
                void InitializeSelectorPosition() {
                    int i = raceStatSaveByRunHistory.IndexOf(currentRunHistory);
                    leftSelector.CurrentIndex = rightSelector.CurrentIndex = i;
                    leftSelector.IndexChanged += OnSelectorIndexChanged;
                    rightSelector.IndexChanged += OnSelectorIndexChanged;
                    OnSelectorIndexChanged();
                    GetTree().ProcessFrame -= InitializeSelectorPosition;
                }
            } else if (raceStatSaveByRunHistory.Count != 0) {
                leftSelector.Visible = true;
                rightSelector.Visible = true;
                GetTree().ProcessFrame += InitializeSelectorPosition;
                
                void InitializeSelectorPosition() {
                    leftSelector.CurrentIndex = rightSelector.CurrentIndex = 0;
                    leftSelector.IndexChanged += OnSelectorIndexChanged;
                    rightSelector.IndexChanged += OnSelectorIndexChanged;
                    OnSelectorIndexChanged();
                    GetTree().ProcessFrame -= InitializeSelectorPosition;
                }
            }
        } else {
            GetNode<Label>("%EmptyDataNotice").Visible = true;
            leftSelector.Visible = false;
            rightSelector.Visible = false;
        }
    }

    private Control? currentHoveredLabel;
    
    private void HideDetail() {
        if (currentHoveredLabel != null) {
            NHoverTipSet.Remove(currentHoveredLabel);
        }
    }
    
    private void ShowAvgGameLengthDetail() {
        Log.Info("ShowAvgGameLengthDetail");
        List<NRaceRunHistoryEntry> selectedEntries = GetNRaceRunHistoryEntryRange(leftSelector.CurrentIndex, rightSelector.CurrentIndex);
        Label label = avgGameLength.GetNode<Label>("Label");
        currentHoveredLabel = label;
        ulong totalTimeInCombatPlayerTurn = 0;
        ulong totalTimeOutCombat = 0;
        foreach (NRaceRunHistoryEntry entry in selectedEntries) {
            totalTimeInCombatPlayerTurn += entry.RaceStatSave.inCombatTime;
            totalTimeOutCombat += entry.RaceStatSave.outCombatTime;
        }
        LocString description = new LocString("stats_screen", "STS2_RACING_MOD-AVG_GAME_LENGTH.description");
        description.Add(new StringVar("InCombatTime", TimerPatch.Decode(totalTimeInCombatPlayerTurn / (selectedEntries.Count * 1000000.0f))));
        description.Add(new StringVar("OutCombatTime", TimerPatch.Decode(totalTimeOutCombat / (selectedEntries.Count * 1000000.0f))));
        NHoverTipSet.CreateAndShow(label, new HoverTip(
            new LocString("stats_screen", "STS2_RACING_MOD-STAT_DETAIL.title"),
            description
        )).SetGlobalPosition(label.GlobalPosition + new Vector2(label.Size.X, 0));
    }
    
    private void ShowCpsDetail() {
        Log.Info("ShowCpsDetail");
        List<NRaceRunHistoryEntry> selectedEntries = GetNRaceRunHistoryEntryRange(leftSelector.CurrentIndex, rightSelector.CurrentIndex);
        Label label = cps.GetNode<Label>("Label");
        currentHoveredLabel = label;
        int totalCardsPlayed = 0;
        foreach (NRaceRunHistoryEntry entry in selectedEntries) {
            totalCardsPlayed += entry.RaceStatSave.cardsPlayed;
        }
        LocString description = new LocString("stats_screen", "STS2_RACING_MOD-CPS.description");
        description.Add(new StringVar("AvgCards", ((float)totalCardsPlayed / selectedEntries.Count).ToString("F2")));
        NHoverTipSet.CreateAndShow(label, new HoverTip(
            new LocString("stats_screen", "STS2_RACING_MOD-STAT_DETAIL.title"),
            description
        )).SetGlobalPosition(label.GlobalPosition + new Vector2(label.Size.X, 0));
    }
    
    private void ShowAvg1To2Detail() {
        
    }
    
    private void ShowAvg2To3Detail() {
        
    }
    
    private void OnSelectorIndexChanged() {
        List<NRaceRunHistoryEntry> selectedEntries = GetNRaceRunHistoryEntryRange(leftSelector.CurrentIndex, rightSelector.CurrentIndex);
        float avgGameLengthSeconds = 0;
        ulong totalTimeInCombatPlayerTurn = 0;
        int totalCardsPlayed = 0;
        ulong avg1To2TimeMicroSeconds = 0;
        ulong avg2To3TimeMicroSeconds = 0;
        foreach (NRaceRunHistoryEntry entry in selectedEntries) {
            totalTimeInCombatPlayerTurn += entry.RaceStatSave.inCombatTime;
            totalCardsPlayed += entry.RaceStatSave.cardsPlayed;
            if (!entry.RunHistory.Win) {
                continue;
            }
            avgGameLengthSeconds += entry.RunHistory.RunTime;
            avg1To2TimeMicroSeconds += entry.RaceStatSave.act1To2Time;
            avg2To3TimeMicroSeconds += entry.RaceStatSave.act2To3Time;
        }
        int winRuns = selectedEntries.Count(entry => entry.RunHistory.Win);
        avgGameLengthSeconds /= winRuns > 0 ? winRuns : 1;
        avg1To2TimeMicroSeconds /= (ulong) (winRuns > 0 ? winRuns : 1);
        avg2To3TimeMicroSeconds /= (ulong) (winRuns > 0 ? winRuns : 1);

        avgGameLength.GetNode<PathFollow2D>("PathFollow2D").ProgressRatio = avgGameLengthSeconds > 0 ? Mathf.Pow(0.9f, avgGameLengthSeconds / 900.0f) : 0.0f;
        cps.GetNode<PathFollow2D>("PathFollow2D").ProgressRatio = Mathf.Pow(0.9f, (totalTimeInCombatPlayerTurn / 1000000.0f / totalCardsPlayed) / 0.7f);
        avg1To2Time.GetNode<PathFollow2D>("PathFollow2D").ProgressRatio = avg1To2TimeMicroSeconds > 0 ? Mathf.Pow(0.9f, avg1To2TimeMicroSeconds / 180000000.0f) : 0.0f;
        avg2To3Time.GetNode<PathFollow2D>("PathFollow2D").ProgressRatio = avg2To3TimeMicroSeconds > 0 ? Mathf.Pow(0.9f, avg2To3TimeMicroSeconds / 420000000.0f) : 0.0f;
        winRate.GetNode<PathFollow2D>("PathFollow2D").ProgressRatio = (float) selectedEntries.Count(entry => entry.RunHistory.Win) / selectedEntries.Count;

        displayedData.Points = [
            avgGameLength.GetNode<PathFollow2D>("PathFollow2D").Position,
            cps.GetNode<PathFollow2D>("PathFollow2D").Position,
            avg1To2Time.GetNode<PathFollow2D>("PathFollow2D").Position,
            avg2To3Time.GetNode<PathFollow2D>("PathFollow2D").Position,
            winRate.GetNode<PathFollow2D>("PathFollow2D").Position
        ];
        avgGameLength.GetNode<Label>("Label2").Text = TimerPatch.Decode(avgGameLengthSeconds);
        cps.GetNode<Label>("Label2").Text = (totalCardsPlayed / (totalTimeInCombatPlayerTurn / 1000000.0f)).ToString("F2") + "张/s";
        avg1To2Time.GetNode<Label>("Label2").Text = TimerPatch.Decode(avg1To2TimeMicroSeconds / 1000000.0f);
        avg2To3Time.GetNode<Label>("Label2").Text = TimerPatch.Decode(avg2To3TimeMicroSeconds / 1000000.0f);
        winRate.GetNode<Label>("Label2").Text = (selectedEntries.Count(entry => entry.RunHistory.Win) * 100.0f / selectedEntries.Count).ToString("F2") + "%";
    }
    
    public NRaceRunHistoryEntry? GetNRaceRunHistoryEntryAt(int index) {
        foreach (Node node in gridContainer.GetChildren()) {
            if (node is NRaceRunHistoryEntry entry && entry.Index == index) {
                return entry;
            }
        }
        return null;
    }

    public List<NRaceRunHistoryEntry> GetNRaceRunHistoryEntryRange(int fromIndex, int toIndex) {
        List<NRaceRunHistoryEntry> ret = [];
        foreach (Node node in gridContainer.GetChildren()) {
            if (node is NRaceRunHistoryEntry entry && entry.Index >= fromIndex && entry.Index <= toIndex) {
                ret.Add(entry);
            }
        }
        return ret;
    }
    
    private void OnCloseButtonPressed() {
        if (isClosing) {
            return;
        }
        isClosing = true;
        closeButton.Disabled = true;
        TaskHelper.RunSafely(OnCloseButtonPressedAsync());
    }

    private async Task OnCloseButtonPressedAsync() {
        Tween tween = GetParent().CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(GetNode("Content"), "global_position:y", 1080, 0.5);
        await tween.AwaitFinished(GetParent());
        closeButton.Pressed -= OnCloseButtonPressed;
        this.QueueFreeSafely();
    }
}
