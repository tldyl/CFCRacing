using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NRaceRunHistorySelectorDraggingArea : Area2D {
    private bool _isDragging = false;
    private GridContainer gridContainer;
    private NRaceRunHistorySelector _selector;

    public override void _Ready() {
        InputPickable = true;
        gridContainer = GetNode<GridContainer>("%GridContainer");
        _selector = GetChild<NRaceRunHistorySelector>(0);
    }

    public override void _Input(InputEvent @event) {
        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed && mouseButton.ButtonIndex == MouseButton.Left) {
            Vector2 mousePos = GetGlobalMousePosition();
            
            Rect2 shapeRect = new Rect2(GlobalPosition - new Vector2(16, 24), new Vector2(32, 48));
            if (shapeRect.HasPoint(mousePos)) {
                Log.Info("Start dragging.");
                _isDragging = true;
            }
        }
    }

    public override void _Process(double delta) {
        if (!_isDragging) {
            return;
        }
        
        if (!Input.IsMouseButtonPressed(MouseButton.Left)) {
            _isDragging = false;
            Log.Info("End dragging.");
            return;
        }

        Control controlUnderMouse = GetViewport().GuiGetHoveredControl();
        if (controlUnderMouse is NRaceRunHistoryEntry entry) {
            _selector.CurrentIndex = entry.Index;
        }
    }
}
