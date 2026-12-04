using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

internal static class ZeroCallbackTweenPatch {
    private sealed class Shape { public int Callbacks; public bool Other; }
    private static readonly ConditionalWeakTable<Tween, Shape> shapes = new();
    private static readonly ConditionalWeakTable<CallbackTweener, Shape> delays = new();

    internal static void Install(Harmony harmony) {
        HarmonyMethod Patch(string name) => new(typeof(ZeroCallbackTweenPatch), name);
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.TweenCallback)), postfix: Patch(nameof(Callback)));
        foreach (string name in new[] {"TweenProperty", "TweenInterval", "TweenMethod", "TweenSubtween"})
            harmony.Patch(TimingPatches.Method(typeof(Tween), name), prefix: Patch(nameof(Other)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.SetLoops)), prefix: Patch(nameof(Loops)));
        harmony.Patch(TimingPatches.Method(typeof(CallbackTweener), nameof(CallbackTweener.SetDelay)), prefix: Patch(nameof(Delay)));
        harmony.Patch(TimingPatches.Method(typeof(TweenHelper), nameof(TweenHelper.AwaitFinished)), prefix: Patch(nameof(BeforeAwait)), postfix: Patch(nameof(AfterAwait)));
    }

    // Classify even while disabled, so enabling cannot mistake an existing timed tween for callbacks only.
    private static void Callback(Tween __instance, CallbackTweener __result) {
        Shape shape = shapes.GetValue(__instance, _ => new()); shape.Callbacks++;
        delays.Add(__result, shape);
    }
    private static void Other(Tween __instance) => shapes.GetValue(__instance, _ => new()).Other = true;
    private static void Loops(Tween __instance, int __0) { if (__0 != 1) Other(__instance); }
    private static void Delay(CallbackTweener __instance, double __0) { if (__0 != 0 && delays.TryGetValue(__instance, out var shape)) shape.Other = true; }
    private static bool CanStep(Tween tween, Node owner, CancellationToken token) =>
        TimingPatches.Enabled(nameof(ZeroCallbackTweenPatch)) && !token.IsCancellationRequested
        && GodotObject.IsInstanceValid(owner) && owner.IsInsideTree() && tween.IsValid() && tween.IsRunning();
    private static void BeforeAwait(Tween tween, Node owner, CancellationToken ct, out bool __state) =>
        __state = shapes.TryGetValue(tween, out var shape) && !shape.Other && shape.Callbacks > 0 && CanStep(tween, owner, ct);
    private static void AfterAwait(Tween tween, Node owner, CancellationToken ct, Task<TweenOutcome> __result, bool __state) {
        // Vanilla owns entry rejection, subscriptions and owner/cancellation precedence.
        if (__state && !__result.IsCompleted && CanStep(tween, owner, ct)) tween.CustomStep(1e-9);
    }
}
