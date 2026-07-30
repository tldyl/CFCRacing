using Godot;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Sts2RacingMod.Sts2RacingMod.Models;

namespace Sts2RacingMod.Sts2RacingMod.Nodes;

public partial class NSLIcon : Control {
    public SLIconModel? model;
    public bool isCombatSl = false;

    public void ReassignModel(SLIconModel newModel, Action action) {
        if (model != null) {
            model.CounterChanged -= action;
        }
        model = newModel;
        model.CounterChanged += action;
    }

    public override void _Ready() {
        Connect(Control.SignalName.MouseEntered, Callable.From(onHovered));
        Connect(Control.SignalName.MouseExited, Callable.From(onUnhovered));
    }

    public void onHovered() {
        CreateTween().TweenProperty(GetNode<TextureRect>("Icon"), "scale", new Vector2(1.25f, 1.25f), 0.05);
        NHoverTipSet.CreateAndShow(this, [new HoverTip(new LocString("relics", $"{(isCombatSl ? "STS2_RACING_MOD-COMBAT_SL":"STS2_RACING_MOD-EVENT_SL")}.title"), new LocString("relics", $"{(isCombatSl ? "STS2_RACING_MOD-COMBAT_SL":"STS2_RACING_MOD-EVENT_SL")}.description"))]).SetAlignment(this, HoverTipAlignment.Right);
    }

    public void onUnhovered() {
        CreateTween().TweenProperty(GetNode<TextureRect>("Icon"), "scale", new Vector2(1.0f, 1.0f), 0.5).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        NHoverTipSet.Remove(this);
    }
}
