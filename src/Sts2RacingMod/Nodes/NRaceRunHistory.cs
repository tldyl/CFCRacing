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
using STS2RitsuLib.Utils.Persistence;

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
    private Button deleteOldestButton;
    private SpinBox oldestSpin;
    private Control scrollContentRoot;
    private CenterContainer gridCenter;
    private NRaceRunHistorySelector leftSelector;
    private NRaceRunHistorySelector rightSelector;
    private bool isClosing;
    private OrderedDictionary<RunHistory, RaceStatSave> raceStatSaveByRunHistory;
    /// <summary>按添加顺序缓存的条目，Index 即列表下标（查找 O(1)，供选择器每帧定位）。</summary>
    private readonly List<NRaceRunHistoryEntry> entries = [];
    /// <summary>RunHistory → 存档文件名（boundedRuns 里记录的那个 StartTime 字符串）。</summary>
    private readonly Dictionary<RunHistory, string> runNameByHistory = [];
    private Action? pendingConfirm;
    private Button? pendingConfirmButton;
    private string pendingConfirmText = "";
    private SceneTreeTimer? pendingConfirmTimer;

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
        deleteOldestButton = GetNode<Button>("%DeleteOldestButton");
        oldestSpin = GetNode<SpinBox>("%OldestSpin");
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
        clearButton.Pressed += OnClearAllPressed;
        deleteOldestButton.Pressed += OnDeleteOldestPressed;
        oldestSpin.ValueChanged += OnOldestValueChanged;
        oldestSpin.GetLineEdit().AddThemeFontSizeOverride("font_size", 24);
        UpdateDeleteOldestButtonText();
        // 条目变多时把滚动内容撑高，ScrollContainer 才会出现纵向滚动条。
        // 以前滚动内容的高度是场景里写死的 860，GridContainer 超出的部分直接被裁掉。
        gridContainer.MinimumSizeChanged += SyncScrollContentHeight;
        gridContainer.Resized += SyncScrollContentHeight;
        Tween tween = GetParent().CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(GetNode("Content"), "global_position:y", 0, 0.5);

        LoadEntries(focusCurrentRun: true);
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
        if (pendingConfirmTimer != null) {
            pendingConfirmTimer.Timeout -= DisarmConfirm;
            pendingConfirmTimer = null;
        }
    }

    /// <summary>
    /// 按 boundedRuns 重新加载对局列表。首次打开时定位到当前这局，删除记录后定位到最新一条。
    /// </summary>
    private void LoadEntries(bool focusCurrentRun) {
        foreach (NRaceRunHistoryEntry entry in entries) {
            entry.QueueFreeSafely();
        }
        entries.Clear();
        runNameByHistory.Clear();
        raceStatSaveByRunHistory = new OrderedDictionary<RunHistory, RaceStatSave>();

        RunHistory? currentRunHistory = null;
        if (focusCurrentRun) {
            currentRunHistory = (RunHistory) AccessTools.Field(typeof(NRunHistory), "_history").GetValue(GetParent<NRunHistory>());
        }
        BoundedRaceStatSave boundedRaceStatSave = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
        List<string> runHistoryNames = SaveManager.Instance.GetAllRunHistoryNames();
        Label emptyNotice = GetNode<Label>("%EmptyDataNotice");
        if (boundedRaceStatSave.boundedRuns is {Length: > 0}) {
            foreach (string runName in boundedRaceStatSave.boundedRuns.Reverse()) {
                if (!runHistoryNames.Contains(runName + ".run")) {
                    continue;
                }
                RunHistory history = SaveManager.Instance.LoadRunHistory(runName + ".run").SaveData;
                if (raceStatSaveByRunHistory.ContainsKey(history)) {
                    continue;
                }
                raceStatSaveByRunHistory.Add(history, CFCRacingMod.ConfigSave.Get<RaceStatSave>(CFCRacingMod.RaceRunHistoryPrefix + runName));
                runNameByHistory[history] = runName;
            }
            int index = 0;
            foreach (RunHistory runHistory in raceStatSaveByRunHistory.Keys) {
                NRaceRunHistoryEntry entry = NRaceRunHistoryEntry.Create(runHistory, raceStatSaveByRunHistory[runHistory], index);
                gridContainer.AddChild(entry);
                entries.Add(entry);
                index++;
            }
            emptyNotice.Visible = entries.Count == 0;
            SyncScrollContentHeight();
            if (entries.Count > 0) {
                int focus = 0;
                if (currentRunHistory != null) {
                    int found = raceStatSaveByRunHistory.Keys.ToList().FindIndex(h => h.StartTime == currentRunHistory.StartTime);
                    focus = Math.Max(found, 0);
                }
                leftSelector.Visible = true;
                rightSelector.Visible = true;
                // 布局可能还没稳定，但箭头位置由 _Process 每帧 RefreshPosition 兜底纠正。
                InitSelectors(focus);
            } else {
                HideSelectors();
            }
        } else {
            emptyNotice.Visible = true;
            HideSelectors();
        }
    }

    private void HideSelectors() {
        leftSelector.CurrentIndex = -1;
        rightSelector.CurrentIndex = -1;
        leftSelector.Visible = false;
        rightSelector.Visible = false;
    }

    private void InitSelectors(int index) {
        if (!IsInstanceValid(leftSelector) || !IsInstanceValid(rightSelector)) {
            return;
        }
        leftSelector.IndexChanged -= OnSelectorIndexChanged;
        rightSelector.IndexChanged -= OnSelectorIndexChanged;
        leftSelector.CurrentIndex = rightSelector.CurrentIndex = index;
        leftSelector.IndexChanged += OnSelectorIndexChanged;
        rightSelector.IndexChanged += OnSelectorIndexChanged;
        OnSelectorIndexChanged();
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

        // 旧记录可能缺少统计数据（cardsPlayed 与 inCombatTime 都是 0），除法会算出 NaN/Infinity，
        // 而 Godot 的 PathFollow2D.set_progress 收到非有限值会直接报错刷屏，所以统一走带兜底的写法。
        SetProgress(avgGameLength, avgGameLengthSeconds > 0 ? Decay(avgGameLengthSeconds / 900.0f) : 0.0f);
        SetProgress(cps, Decay(totalCardsPlayed > 0 ? (totalTimeInCombatPlayerTurn / 1000000.0f / totalCardsPlayed) / 0.7f : 0.0f));
        SetProgress(avg1To2Time, avg1To2TimeMicroSeconds > 0 ? Decay(avg1To2TimeMicroSeconds / 180000000.0f) : 0.0f);
        SetProgress(avg2To3Time, avg2To3TimeMicroSeconds > 0 ? Decay(avg2To3TimeMicroSeconds / 420000000.0f) : 0.0f);
        SetProgress(winRate, (float) selectedEntries.Count(entry => entry.RunHistory.Win) / selectedEntries.Count);

        displayedData.Points = [
            avgGameLength.GetNode<PathFollow2D>("PathFollow2D").Position,
            cps.GetNode<PathFollow2D>("PathFollow2D").Position,
            avg1To2Time.GetNode<PathFollow2D>("PathFollow2D").Position,
            avg2To3Time.GetNode<PathFollow2D>("PathFollow2D").Position,
            winRate.GetNode<PathFollow2D>("PathFollow2D").Position
        ];
        avgGameLength.GetNode<Label>("Label2").Text = TimerPatch.Decode(float.IsFinite(avgGameLengthSeconds) ? avgGameLengthSeconds : 0.0f);
        cps.GetNode<Label>("Label2").Text = totalTimeInCombatPlayerTurn > 0
            ? (totalCardsPlayed / (totalTimeInCombatPlayerTurn / 1000000.0f)).ToString("F2") + "张/s"
            : "0.00张/s";
        avg1To2Time.GetNode<Label>("Label2").Text = TimerPatch.Decode(avg1To2TimeMicroSeconds / 1000000.0f);
        avg2To3Time.GetNode<Label>("Label2").Text = TimerPatch.Decode(avg2To3TimeMicroSeconds / 1000000.0f);
        winRate.GetNode<Label>("Label2").Text = (selectedEntries.Count(entry => entry.RunHistory.Win) * 100.0f / selectedEntries.Count).ToString("F2") + "%";
    }

    /// <summary>雷达图用的指数衰减；指数非有限（除零得到的 NaN/Infinity）时退化为 0，即最外圈。</summary>
    private static float Decay(float exponent) {
        return float.IsFinite(exponent) ? Mathf.Pow(0.9f, exponent) : 0.0f;
    }

    /// <summary>写 PathFollow2D 之前统一做有限性与 [0,1] 兜底，避免 Godot 的 set_progress 报错。</summary>
    private static void SetProgress(Path2D path, float ratio) {
        PathFollow2D follow = path.GetNode<PathFollow2D>("PathFollow2D");
        follow.ProgressRatio = float.IsFinite(ratio) ? Math.Clamp(ratio, 0.0f, 1.0f) : 0.0f;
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

    /// <summary>把所有删除类操作统一走两步确认：第一次点亮按钮、3 秒后自动复原，第二次才执行。</summary>
    private void ArmConfirm(Button button, Action action) {
        if (pendingConfirm != null && pendingConfirmButton == button) {
            Action run = pendingConfirm;
            DisarmConfirm();
            run();
            return;
        }
        DisarmConfirm();
        pendingConfirm = action;
        pendingConfirmButton = button;
        pendingConfirmText = button.Text;
        button.Text = "确认？";
        button.Modulate = new Color(1f, 0.45f, 0.45f);
        pendingConfirmTimer = GetTree().CreateTimer(3.0);
        pendingConfirmTimer.Timeout += DisarmConfirm;
    }

    private void DisarmConfirm() {
        if (pendingConfirmButton != null && IsInstanceValid(pendingConfirmButton)) {
            pendingConfirmButton.Text = pendingConfirmText;
            pendingConfirmButton.Modulate = Colors.White;
        }
        if (pendingConfirmTimer != null) {
            pendingConfirmTimer.Timeout -= DisarmConfirm;
            pendingConfirmTimer = null;
        }
        pendingConfirm = null;
        pendingConfirmButton = null;
    }

    private void OnOldestValueChanged(double value) {
        if (pendingConfirmButton == deleteOldestButton) {
            DisarmConfirm();
        }
        UpdateDeleteOldestButtonText();
    }

    private void UpdateDeleteOldestButtonText() {
        int n = Math.Max((int) oldestSpin.Value, 1);
        deleteOldestButton.Text = $"删除最旧 {n} 条";
    }

    private void OnDeleteOldestPressed() {
        if (entries.Count == 0) {
            return;
        }
        int count = Math.Clamp((int) oldestSpin.Value, 1, entries.Count);
        ArmConfirm(deleteOldestButton, () => DeleteRecords(entries.Skip(entries.Count - count).ToList(), deleteTraces: false));
    }

    private void OnClearAllPressed() {
        ArmConfirm(clearButton, () => DeleteRecords([..entries], deleteTraces: true));
    }

    /// <summary>
    /// 删除指定条目对应的对局记录。
    ///
    /// 与之前的区别：不再只把统计数据清零，而是把 history_stat_run_save_&lt;time&gt;.json
    /// 文件本身删掉，并从 boundedRuns 里摘除，这样磁盘上也不会留垃圾。
    /// 游戏原生的 .run 记录保持不动。
    /// </summary>
    private void DeleteRecords(List<NRaceRunHistoryEntry> toRemove, bool deleteTraces) {
        if (toRemove.Count == 0) {
            return;
        }
        HashSet<string> removedNames = new(StringComparer.Ordinal);
        foreach (NRaceRunHistoryEntry entry in toRemove) {
            if (runNameByHistory.TryGetValue(entry.RunHistory, out string? runName)) {
                removedNames.Add(runName);
            }
        }

        // 1) 从 boundedRuns 摘除（界面数据源）
        try {
            BoundedRaceStatSave bounded = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
            List<string> remaining = (bounded.boundedRuns ?? []).Where(n => !removedNames.Contains(n)).ToList();
            CFCRacingMod.ConfigSave.Modify<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey, save => save.boundedRuns = [..remaining]);
            CFCRacingMod.ConfigSave.Save(CFCRacingMod.BoundedStatRunSaveKey);
        } catch (Exception e) {
            Log.Error($"[CFCRacingMod] 更新对局记录索引失败: {e.Message}");
        }

        // 2) 删掉对应的统计文件
        int deletedFiles = DeleteFiles($"history_stat_run_save_", removedNames);

        // 3) 全部清除时顺带清掉随机轨迹（轨迹文件名按时间戳命名，无法与单局对应，只在全清时处理）
        int deletedTraces = deleteTraces ? DeleteFiles("race_trace_", null) : 0;

        Log.Info($"[CFCRacingMod] 删除 {removedNames.Count} 条对局记录，删除统计文件 {deletedFiles} 个，轨迹文件 {deletedTraces} 个。");

        LoadEntries(focusCurrentRun: false);
    }

    /// <summary>
    /// 只在当前档案的本 mod 数据目录内删除匹配文件；<paramref name="names"/> 为 null 时删除全部匹配项。
    /// </summary>
    private static int DeleteFiles(string prefix, HashSet<string>? names) {
        int deleted = 0;
        try {
            string root = ProjectSettings.GlobalizePath(ProfileManager.GetBasePath(
                SaveScope.Profile, ProfileManager.Instance.CurrentProfileId, "CFCRacingMod"));
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) {
                Log.Warn($"[CFCRacingMod] 存档目录不存在，跳过文件清理: {root}");
                return 0;
            }
            foreach (string path in Directory.EnumerateFiles(root, prefix + "*.json", SearchOption.TopDirectoryOnly)) {
                if (names != null && !names.Contains(GetRunNameFromFile(Path.GetFileName(path), prefix))) {
                    continue;
                }
                try {
                    File.Delete(path);
                    deleted++;
                } catch (Exception e) {
                    Log.Warn($"[CFCRacingMod] 删除失败 {path}: {e.Message}");
                }
            }
            Log.Info($"[CFCRacingMod] 清理 {prefix}*.json：删除 {deleted} 个（目录 {root}）。");
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 扫描存档目录失败: {e.Message}");
        }
        return deleted;
    }

    /// <summary>history_stat_run_save_&lt;name&gt;.json → &lt;name&gt;。</summary>
    private static string GetRunNameFromFile(string fileName, string prefix) {
        string name = fileName;
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
            name = name.Substring(prefix.Length);
        }
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
            name = name[..^".json".Length];
        }
        return name;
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
        clearButton.Pressed -= OnClearAllPressed;
        deleteOldestButton.Pressed -= OnDeleteOldestPressed;
        oldestSpin.ValueChanged -= OnOldestValueChanged;
        this.QueueFreeSafely();
    }
}
