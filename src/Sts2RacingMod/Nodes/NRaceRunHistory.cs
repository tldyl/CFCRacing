using System.IO;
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
    /// <summary>滚动内容的最小高度（与场景里 ScrollContainer 的原始可视高度一致）。</summary>
    private const float MinScrollContentHeight = 860f;

    private Line2D displayedData;
    private Path2D avgGameLength;
    private Path2D cps;
    private Path2D avg1To2Time;
    private Path2D avg2To3Time;
    private Path2D winRate;
    private GridContainer gridContainer;
    private Button closeButton;
    private Button clearButton;
    private Control scrollContentRoot;
    private CenterContainer gridCenter;
    private NRaceRunHistorySelector leftSelector;
    private NRaceRunHistorySelector rightSelector;
    private bool isClosing;
    private OrderedDictionary<RunHistory, RaceStatSave> raceStatSaveByRunHistory;
    /// <summary>按添加顺序缓存的条目，Index 即列表下标（查找 O(1)，供选择器每帧定位）。</summary>
    private readonly List<NRaceRunHistoryEntry> entries = [];
    private bool clearArmed;
    private SceneTreeTimer? clearTimer;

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
        clearButton = GetNode<Button>("%ClearButton");
        scrollContentRoot = GetNode<Control>("Content/RunFilter/ScrollContainer/Control");
        gridCenter = GetNode<CenterContainer>("Content/RunFilter/ScrollContainer/Control/CenterContainer");
        leftSelector = GetNode<NRaceRunHistorySelector>("%LeftSelector");
        leftSelector.lowerBoundSelector = true;
        leftSelector.raceRunHistory = this;
        rightSelector = GetNode<NRaceRunHistorySelector>("%RightSelector");
        rightSelector.raceRunHistory = this;
        leftSelector.anotherSelector = rightSelector;
        rightSelector.anotherSelector = leftSelector;

        closeButton.Pressed += OnCloseButtonPressed;
        clearButton.Pressed += OnClearButtonPressed;
        // 条目变多时把滚动内容撑高，ScrollContainer 才会出现纵向滚动条。
        // 以前滚动内容的高度是场景里写死的 860，GridContainer 超出的部分直接被裁掉。
        gridContainer.MinimumSizeChanged += SyncScrollContentHeight;
        gridContainer.Resized += SyncScrollContentHeight;
        Tween tween = GetParent().CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(GetNode("Content"), "global_position:y", 0, 0.5);
        
        RunHistory? currentRunHistory = (RunHistory) AccessTools.Field(typeof(NRunHistory), "_history").GetValue(GetParent<NRunHistory>());
        BoundedRaceStatSave boundedRaceStatSave = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
        List<string> runHistoryNames = SaveManager.Instance.GetAllRunHistoryNames();
        raceStatSaveByRunHistory = new OrderedDictionary<RunHistory, RaceStatSave>();
        if (boundedRaceStatSave.boundedRuns is {Length: > 0}) {
            foreach (string runName in boundedRaceStatSave.boundedRuns.Reverse()) {
                if (runHistoryNames.Contains(runName + ".run")) {
                    raceStatSaveByRunHistory.Add(SaveManager.Instance.LoadRunHistory(runName + ".run").SaveData, CFCRacingMod.ConfigSave.Get<RaceStatSave>(CFCRacingMod.RaceRunHistoryPrefix + runName));
                }
            }
            foreach (RunHistory runHistory in raceStatSaveByRunHistory.Keys) {
                NRaceRunHistoryEntry entry = NRaceRunHistoryEntry.Create(runHistory, raceStatSaveByRunHistory[runHistory], entries.Count);
                gridContainer.AddChild(entry);
                entries.Add(entry);
            }
            SyncScrollContentHeight();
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

    public override void _Process(double delta) {
        // 每帧贴合条目：窗口分辨率、ScrollContainer 布局、滚动位置任何变化都会自动纠正箭头。
        leftSelector?.RefreshPosition();
        rightSelector?.RefreshPosition();
    }

    public override void _ExitTree() {
        if (gridContainer != null) {
            gridContainer.MinimumSizeChanged -= SyncScrollContentHeight;
            gridContainer.Resized -= SyncScrollContentHeight;
        }
        if (clearTimer != null) {
            clearTimer.Timeout -= DisarmClear;
            clearTimer = null;
        }
    }

    /// <summary>
    /// 让 ScrollContainer 的滚动内容高度跟随 GridContainer 的实际最小高度。
    /// 内容不足一屏时保持 <see cref="MinScrollContentHeight"/>，避免没有滚动条时布局跳动。
    /// </summary>
    private void SyncScrollContentHeight() {
        if (scrollContentRoot == null || gridCenter == null || gridContainer == null) {
            return;
        }
        float needed = Math.Max(gridContainer.GetCombinedMinimumSize().Y, MinScrollContentHeight);
        if (Mathf.IsEqualApprox(scrollContentRoot.CustomMinimumSize.Y, needed)) {
            return;
        }
        scrollContentRoot.CustomMinimumSize = new Vector2(scrollContentRoot.CustomMinimumSize.X, needed);
        gridCenter.CustomMinimumSize = new Vector2(gridCenter.CustomMinimumSize.X, needed);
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
        if (selectedEntries.Count == 0) {
            return;
        }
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
        if (selectedEntries.Count == 0) {
            return;
        }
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
        if (leftSelector.CurrentIndex < 0 || rightSelector.CurrentIndex < 0) {
            return;
        }
        List<NRaceRunHistoryEntry> selectedEntries = GetNRaceRunHistoryEntryRange(leftSelector.CurrentIndex, rightSelector.CurrentIndex);
        if (selectedEntries.Count == 0) {
            return;
        }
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
        return index >= 0 && index < entries.Count ? entries[index] : null;
    }

    public List<NRaceRunHistoryEntry> GetNRaceRunHistoryEntryRange(int fromIndex, int toIndex) {
        List<NRaceRunHistoryEntry> ret = [];
        int from = Math.Max(fromIndex, 0);
        int to = Math.Min(toIndex, entries.Count - 1);
        for (int i = from; i <= to; i++) {
            ret.Add(entries[i]);
        }
        return ret;
    }

    /// <summary>
    /// 清除记录是两步操作：第一次点击把按钮变成「确认清除？」并在 3 秒后自动复位，
    /// 第二次点击才真正执行，避免误触把比赛数据清掉。
    /// </summary>
    private void OnClearButtonPressed() {
        if (!clearArmed) {
            clearArmed = true;
            clearButton.Text = "确认清除？";
            clearButton.Modulate = new Color(1f, 0.45f, 0.45f);
            clearTimer = GetTree().CreateTimer(3.0);
            clearTimer.Timeout += DisarmClear;
            return;
        }
        DisarmClear();
        ClearAllRecords();
    }

    private void DisarmClear() {
        clearArmed = false;
        // 定时器可能在界面关闭之后才到点，此时按钮已经释放。
        if (!IsInstanceValid(clearButton)) {
            return;
        }
        clearButton.Text = "清除记录";
        clearButton.Modulate = Colors.White;
        if (clearTimer != null) {
            clearTimer.Timeout -= DisarmClear;
            clearTimer = null;
        }
    }

    /// <summary>
    /// 清空所有已记录的对局统计，并顺带删掉 mod 自己生成的随机轨迹文件。
    ///
    /// 只清 mod 自己的数据：游戏原生的 RunHistory（.run）保持不动，
    /// 因为玩家可能还想在游戏自带的记录界面里看。
    /// </summary>
    private void ClearAllRecords() {
        int removedRuns = 0;
        try {
            BoundedRaceStatSave bounded = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
            List<string> names = bounded.boundedRuns?.ToList() ?? [];
            removedRuns = names.Count;
            foreach (string name in names) {
                string key = CFCRacingMod.RaceRunHistoryPrefix + name;
                try {
                    CFCRacingMod.ConfigSave.Modify<RaceStatSave>(key, save => {
                        save.inCombatTime = 0;
                        save.outCombatTime = 0;
                        save.cardsPlayed = 0;
                        save.act1To2Time = 0;
                        save.act2To3Time = 0;
                    });
                    CFCRacingMod.ConfigSave.Save(key);
                } catch (Exception e) {
                    Log.Warn($"[CFCRacingMod] 清空统计失败 {key}: {e.Message}");
                }
            }
            CFCRacingMod.ConfigSave.Modify<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey, save => save.boundedRuns = []);
            CFCRacingMod.ConfigSave.Save(CFCRacingMod.BoundedStatRunSaveKey);
        } catch (Exception e) {
            Log.Error($"[CFCRacingMod] 清除对局记录失败: {e.Message}");
        }

        int deletedTraces = DeleteTraceFiles();

        foreach (NRaceRunHistoryEntry entry in entries) {
            entry.QueueFreeSafely();
        }
        entries.Clear();
        raceStatSaveByRunHistory.Clear();
        leftSelector.CurrentIndex = -1;
        rightSelector.CurrentIndex = -1;
        leftSelector.Visible = false;
        rightSelector.Visible = false;
        GetNode<Label>("%EmptyDataNotice").Visible = true;
        SyncScrollContentHeight();
        Log.Info($"[CFCRacingMod] 已清除 {removedRuns} 条对局记录，删除 {deletedTraces} 个轨迹文件。");
    }

    /// <summary>删除 user:// 下本 mod 生成的 race_trace_*.json（只匹配这个前缀，避免误删）。</summary>
    private static int DeleteTraceFiles() {
        int deleted = 0;
        try {
            string root = ProjectSettings.GlobalizePath("user://");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) {
                return 0;
            }
            foreach (string path in Directory.EnumerateFiles(root, "race_trace_*.json", SearchOption.AllDirectories)) {
                try {
                    File.Delete(path);
                    deleted++;
                } catch {
                    // 单个文件删不掉不影响其它
                }
            }
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 删除轨迹文件失败: {e.Message}");
        }
        return deleted;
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
        clearButton.Pressed -= OnClearButtonPressed;
        this.QueueFreeSafely();
    }
}
