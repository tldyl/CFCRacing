using System.Reflection;
using System.Reflection.Emit;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

internal static class ActionExecutorWaitPatch {
    internal static void Install(Harmony harmony) => harmony.Patch(
        TimingPatches.MoveNext(TimingPatches.Method(typeof(ActionExecutor), "ExecuteActions")),
        transpiler: new HarmonyMethod(typeof(ActionExecutorWaitPatch), nameof(Transpile)));

    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> code, MethodBase __originalMethod) {
        Type state = __originalMethod.DeclaringType!;
        FieldInfo task = state.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Single(f => f.Name.StartsWith("<actionTask>", StringComparison.Ordinal) && f.FieldType == typeof(Task));
        FieldInfo self = AccessTools.Field(state, "<>4__this") ?? throw new MissingFieldException(state.FullName, "<>4__this");
        FieldInfo cancel = AccessTools.Field(typeof(ActionExecutor), "_actionCancelToken") ?? throw new MissingFieldException("_actionCancelToken");
        if (cancel.FieldType != typeof(CancellationTokenSource)) throw new InvalidOperationException("Executor cancellation seam changed");
        int waits = 0, awaiters = 0;
        foreach (var instruction in code) {
            if (instruction.Calls(TimingPatches.Method(typeof(GodotObject), nameof(GodotObject.ToSignal)))) {
                waits++;
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(instruction.labels); load.blocks.AddRange(instruction.blocks);
                yield return load;
                yield return new(OpCodes.Ldfld, task);
                yield return new(OpCodes.Ldarg_0);
                yield return new(OpCodes.Ldfld, self);
                yield return new(OpCodes.Ldfld, cancel);
                yield return new(OpCodes.Call, TimingPatches.Method(typeof(ActionExecutorWaitPatch), nameof(Wait)));
            } else if (instruction.Calls(TimingPatches.Method(typeof(SignalAwaiter), nameof(SignalAwaiter.GetAwaiter)))) {
                awaiters++; instruction.opcode = OpCodes.Nop; instruction.operand = null;
                yield return instruction;
            } else yield return instruction;
        }
        if (waits != 1 || awaiters != 1) throw new InvalidOperationException($"Executor wait seam changed: {waits}/{awaiters}");
    }

    private static IAwaiter<Variant[]> Wait(GodotObject target, GodotObject source, StringName signal, Task action, CancellationTokenSource cancellation) =>
        TimingPatches.Enabled(nameof(ActionExecutorWaitPatch))
            ? new ReadyAwaiter(WaitReady(action, cancellation.Token)) : target.ToSignal(source, signal).GetAwaiter();

    private static async Task WaitReady(Task action, CancellationToken token) {
        if (action.IsCompleted || token.IsCancellationRequested) return;
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => cancelled.TrySetResult());
        // Do not await the winning action. The original IsFaulted/Log.Error branch owns faults.
        await Task.WhenAny(action, cancelled.Task);
    }

    private sealed class ReadyAwaiter(Task task) : IAwaiter<Variant[]> {
        public bool IsCompleted => task.IsCompleted;
        public void OnCompleted(Action continuation) => task.GetAwaiter().OnCompleted(continuation);
        public Variant[] GetResult() { task.GetAwaiter().GetResult(); return []; }
    }
}
