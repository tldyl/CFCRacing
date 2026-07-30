namespace Sts2RacingMod.Sts2RacingMod.Models;

public class SLIconModel {
    public event Action CounterChanged;

    public void InvokeCounterChanged() {
        CounterChanged?.Invoke();
    }
}
