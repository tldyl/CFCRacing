using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

/// <summary>Credit belongs only to one DrawInternal result list and its direct Add calls.</summary>
internal static class ScopedCardDrawTweenPatch {
    private sealed class Scope { internal double Credit; internal ulong FinishedFrame; }
    private sealed class Shape {
        internal bool Parallel, NextParallel;
        internal readonly List<double> Steps = [];
    }
    private sealed class Entry(Tween tween, Tween marker, Scope scope, double duration) {
        internal readonly Tween Tween = tween, Marker = marker;
        internal readonly Scope Scope = scope;
        internal readonly double Duration = duration;
        internal readonly ulong Id = tween.GetInstanceId();
        internal Node? Owner;
        internal CancellationToken Token;
        internal double Carry;
        internal bool Awaited, Terminal, Settled, RestorePlayback, AllowCredit;
    }
    private static readonly ConditionalWeakTable<object, Scope> drawScopes = new(), cardScopes = new();
    private static readonly Dictionary<ulong, Shape> shapes = [];
    private static readonly Dictionary<ulong, Entry> selected = [];
    private static readonly Queue<Entry> pending = new();
    private static readonly CancellationTokenSource inlineLifetime = new();
    [ThreadStatic] private static bool building;
    private static bool subscribed;
    private static MethodInfo addOne = null!, addMany = null!, build = null!, awaitFinished = null!;
    private static bool Supported => TimingPatches.Enabled(nameof(ScopedCardDrawTweenPatch)) && Math.Abs(Engine.TimeScale - 1) <= 1e-6;

    internal static void Install(Harmony harmony) {
        addOne = TimingPatches.Method(typeof(CardPileCmd), nameof(CardPileCmd.Add), [typeof(CardModel), typeof(CardPile), typeof(CardPilePosition), typeof(AbstractModel), typeof(bool)]);
        addMany = TimingPatches.Method(typeof(CardPileCmd), nameof(CardPileCmd.Add), [typeof(IEnumerable<CardModel>), typeof(CardPile), typeof(CardPilePosition), typeof(AbstractModel), typeof(bool), typeof(bool)]);
        build = TimingPatches.Method(typeof(CardPileCmd), nameof(CardPileCmd.GetTweenForCardsChangingPiles), [typeof(IEnumerable<CardPileAddResult>), typeof(bool)]);
        awaitFinished = TimingPatches.Method(typeof(TweenHelper), nameof(TweenHelper.AwaitFinished));
        HarmonyMethod Patch(string name) => new(typeof(ScopedCardDrawTweenPatch), name);
        harmony.Patch(TimingPatches.MoveNext(TimingPatches.Method(typeof(CardPileCmd), "DrawInternal")), transpiler: Patch(nameof(DrawTranspiler)));
        harmony.Patch(TimingPatches.MoveNext(addMany), transpiler: Patch(nameof(AddTranspiler)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.SetParallel)), prefix: Patch(nameof(SetParallel)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.Parallel)), prefix: Patch(nameof(Parallel)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.Chain)), prefix: Patch(nameof(Chain)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.TweenProperty)), prefix: Patch(nameof(Property)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.TweenInterval)), prefix: Patch(nameof(Interval)));
        harmony.Patch(TimingPatches.Method(typeof(Tween), nameof(Tween.TweenCallback)), prefix: Patch(nameof(Callback)));
    }

    private static IEnumerable<CodeInstruction> DrawTranspiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod) {
        FieldInfo result = __originalMethod.DeclaringType!.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(List<CardModel>));
        int count = 0;
        foreach (var instruction in code) {
            if (instruction.Calls(addOne)) {
                count++;
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(instruction.labels); load.blocks.AddRange(instruction.blocks);
                yield return load; yield return new(OpCodes.Ldfld, result);
                yield return new(OpCodes.Call, TimingPatches.Method(typeof(ScopedCardDrawTweenPatch), nameof(DrawAdd)));
            } else yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"DrawInternal Add seam changed: {count}");
    }

    private static IEnumerable<CodeInstruction> AddTranspiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod) {
        FieldInfo cards = AccessTools.Field(__originalMethod.DeclaringType, "cards") ?? throw new MissingFieldException("Add.cards");
        int builds = 0, awaits = 0;
        foreach (var instruction in code) {
            if (instruction.Calls(build)) {
                builds++;
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(instruction.labels); load.blocks.AddRange(instruction.blocks);
                yield return load; yield return new(OpCodes.Ldfld, cards);
                yield return new(OpCodes.Call, TimingPatches.Method(typeof(ScopedCardDrawTweenPatch), nameof(BuildForCards)));
            } else if (instruction.Calls(awaitFinished)) {
                awaits++; instruction.operand = TimingPatches.Method(typeof(ScopedCardDrawTweenPatch), nameof(AwaitSelected));
                yield return instruction;
            } else yield return instruction;
        }
        if (builds != 1 || awaits != 1) throw new InvalidOperationException($"CardPile.Add seams changed: {builds}/{awaits}");
    }

    private static async Task<CardPileAddResult> DrawAdd(CardModel card, CardPile pile, CardPilePosition position, AbstractModel? clonedBy, bool skipVisuals, List<CardModel> results) {
        if (!Supported) {
            if (drawScopes.TryGetValue(results, out var old)) old.Credit = 0;
            return await CardPileCmd.Add(card, pile, position, clonedBy, skipVisuals);
        }
        Scope scope = drawScopes.GetValue(results, _ => new());
        var cards = new[] {card}; cardScopes.Add(cards, scope);
        return (await CardPileCmd.Add(cards, pile, position, clonedBy, skipVisuals))[0];
    }

    private static (Tween?, bool) BuildForCards(IEnumerable<CardPileAddResult> results, bool fromSilentAdd, IEnumerable<CardModel> cards) {
        if (!cardScopes.TryGetValue(cards, out var scope)) return CardPileCmd.GetTweenForCardsChangingPiles(results, fromSilentAdd);
        if (!Supported || Engine.GetMainLoop() is not SceneTree tree) {
            scope.Credit = 0;
            return CardPileCmd.GetTweenForCardsChangingPiles(results, fromSilentAdd);
        }
        bool previous = building; building = true;
        try {
            var result = CardPileCmd.GetTweenForCardsChangingPiles(results, fromSilentAdd);
            if (result.Item1 is { } tween && shapes.TryGetValue(tween.GetInstanceId(), out var shape))
                Register(tree, tween, scope, shape.Steps.Sum());
            else scope.Credit = 0;
            return result;
        } finally { building = previous; shapes.Clear(); }
    }

    private static Shape? ShapeFor(Tween tween) {
        if (!building) return null;
        if (!shapes.TryGetValue(tween.GetInstanceId(), out var shape)) shapes[tween.GetInstanceId()] = shape = new();
        return shape;
    }
    private static void SetParallel(Tween __instance, bool __0) { if (ShapeFor(__instance) is { } s) s.Parallel = s.NextParallel = __0; }
    private static void Parallel(Tween __instance) { if (ShapeFor(__instance) is { } s) s.NextParallel = true; }
    private static void Chain(Tween __instance) { if (ShapeFor(__instance) is { } s) s.NextParallel = false; }
    private static void Segment(Tween tween, double duration) {
        if (ShapeFor(tween) is not { } s) return;
        if (s.Steps.Count == 0 || !s.NextParallel) s.Steps.Add(duration);
        else s.Steps[^1] = Math.Max(s.Steps[^1], duration);
        s.NextParallel = s.Parallel;
    }
    private static void Property(Tween __instance, double __3) => Segment(__instance, __3);
    private static void Interval(Tween __instance, double __0) => Segment(__instance, __0);
    private static void Callback(Tween __instance) => Segment(__instance, 0);

    private static void Register(SceneTree tree, Tween tween, Scope scope, double duration) {
        // Install is synchronous and transactional. No engine objects/events are touched until runtime.
        if (!subscribed) { RenderingServer.FramePreDraw += SettleCreationFrames; subscribed = true; }
        var marker = tree.CreateTween(); marker.TweenInterval(3600);
        var entry = new Entry(tween, marker, scope, duration);
        selected.Add(entry.Id, entry); pending.Enqueue(entry);
    }
    private static void Evict(Entry entry) { if (entry.Settled && entry.Terminal) selected.Remove(entry.Id); }

    private static async Task<TweenOutcome> AwaitSelected(Tween tween, Node owner, CancellationToken token = default) {
        if (!selected.TryGetValue(tween.GetInstanceId(), out var entry)) return await tween.AwaitFinished(owner, token);
        entry.Awaited = true;
        try {
            entry.Owner = owner; entry.Token = token; entry.AllowCredit = Supported;
            bool valid = !token.IsCancellationRequested && GodotObject.IsInstanceValid(owner) && owner.IsInsideTree() && tween.IsValid() && tween.IsRunning();
            if (entry.AllowCredit && valid && entry.Duration > 0 && Engine.GetProcessFrames() - entry.Scope.FinishedFrame <= 1)
                entry.Carry = Math.Min(entry.Scope.Credit, Math.Min(1d / 60, entry.Duration / 2));
            entry.Scope.Credit = 0;
            var task = tween.AwaitFinished(owner, entry.AllowCredit && !token.CanBeCanceled ? inlineLifetime.Token : token);
            if (!task.IsCompleted && entry.Carry > 0) { tween.Pause(); entry.RestorePlayback = true; }
            var outcome = await task;
            if (outcome == TweenOutcome.Finished && valid && entry.AllowCredit && Supported && entry.Duration > 0) {
                entry.Scope.Credit = Math.Min(Math.Max(0, tween.GetTotalElapsedTime() - entry.Duration), 1d / 60);
                entry.Scope.FinishedFrame = Engine.GetProcessFrames();
            } else entry.Scope.Credit = 0;
            return outcome;
        } catch { entry.Scope.Credit = 0; entry.AllowCredit = false; throw; }
        finally { entry.Terminal = true; Evict(entry); }
    }

    private static void SettleCreationFrames() {
        while (pending.TryDequeue(out var entry)) {
            try {
                if (!entry.Awaited) { entry.Terminal = true; entry.Scope.Credit = 0; continue; }
                double natural = entry.Marker.GetTotalElapsedTime();
                if (!entry.RestorePlayback || !entry.Tween.IsValid()) continue;
                bool ownerActive = GodotObject.IsInstanceValid(entry.Owner) && entry.Owner!.IsInsideTree();
                double step;
                if (!Supported || !ownerActive || entry.Token.IsCancellationRequested || entry.Terminal) {
                    entry.AllowCredit = false; entry.Scope.Credit = 0;
                    step = ownerActive ? natural : 0;
                } else step = entry.Carry + (entry.Scope.FinishedFrame == Engine.GetProcessFrames() ? 0 : natural);
                if (step > 0) {
                    entry.Tween.Play(); entry.RestorePlayback = false;
                    entry.Tween.CustomStep(step);
                }
            } catch {
                entry.Terminal = true; entry.AllowCredit = false; entry.Scope.Credit = 0;
                throw;
            } finally {
                try {
                    try {
                        if (entry.RestorePlayback && GodotObject.IsInstanceValid(entry.Tween) && entry.Tween.IsValid()) entry.Tween.Play();
                    } finally { try { entry.Marker.Kill(); } finally { entry.Marker.Dispose(); } }
                } finally { entry.RestorePlayback = false; entry.Settled = true; Evict(entry); }
            }
        }
    }
}
