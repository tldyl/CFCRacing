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
            if (value == _currentIndex) return;
            if (value >= 0) {
                if (lowerBoundSelector) {
                    if (value > anotherSelector.CurrentIndex) {
                        return;
                    }
                } else {
                    if (value < anotherSelector.CurrentIndex) {
                        return;
                    }
                }
                NRaceRunHistoryEntry? entry = raceRunHistory.GetNRaceRunHistoryEntryAt(value);
                if (entry != null) {
                    Vector2 position = entry.GlobalPosition;
                    position += new Vector2(74, 195.5f);
                    if (lowerBoundSelector) {
                        position.X -= 40.0f;
                    } else {
                        position.X += 40.0f;
                    }
                    GetParent<Area2D>().GlobalPosition = position;
                }
                _currentIndex = value;
                Log.Info($"Changed index to {_currentIndex}");
                IndexChanged?.Invoke();
            } else {
                Visible = false;
            }
        }
    }
}
