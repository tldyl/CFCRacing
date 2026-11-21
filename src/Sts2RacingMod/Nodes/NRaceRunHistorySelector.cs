using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NRaceRunHistorySelector : Sprite2D {
    public bool lowerBoundSelector;
    public NRaceRunHistorySelector anotherSelector;
    public NRaceRunHistory raceRunHistory;
    private int _currentIndex = -1;
    public event Action? IndexChanged;

    public int CurrentIndex {
        get => _currentIndex;
        set {
            if (value == _currentIndex) {
                return;
            }
            if (value < 0) {
                _currentIndex = value;
                Visible = false;
                return;
            }
            if (lowerBoundSelector) {
                if (value > anotherSelector.CurrentIndex) {
                    return;
                }
            } else {
                if (value < anotherSelector.CurrentIndex) {
                    return;
                }
            }
            _currentIndex = value;
            RefreshPosition();
            Log.Info($"Changed index to {_currentIndex}");
            IndexChanged?.Invoke();
        }
    }

    /// <summary>
    /// 按当前 index 重新贴合对应条目的位置。
    ///
    /// 每帧由 <see cref="NRaceRunHistory"/> 调用：以前只在 index 变化时算一次，而且用的是
    /// 硬编码偏移 (74, 195.5)。窗口分辨率/布局一变（ScrollContainer 重排、RunFilter 靠右对齐
    /// 导致的整体位移）箭头就会偏。现在按条目的实际尺寸与位置计算，布局一变下一帧自动纠正。
    /// </summary>
    public void RefreshPosition() {
        if (_currentIndex < 0 || raceRunHistory == null) {
            return;
        }
        NRaceRunHistoryEntry? entry = raceRunHistory.GetNRaceRunHistoryEntryAt(_currentIndex);
        if (entry == null) {
            return;
        }
        Vector2 size = entry.Size;
        // 箭头中心在条目内左右各内缩 23%、垂直 92.7% 处（对应 148x211 下的 34 / 195.5）。
        float x = lowerBoundSelector ? size.X * 0.23f : size.X * 0.77f;
        float y = size.Y * 0.927f;
        Vector2 target = entry.GlobalPosition + new Vector2(x, y);
        Area2D area = GetParent<Area2D>();
        if (!area.GlobalPosition.IsEqualApprox(target)) {
            area.GlobalPosition = target;
        }
    }
}
