using System.Reflection.Emit;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

internal static class PhysicsWaitPatch {
    internal static void Install(Harmony harmony) => harmony.Patch(
        TimingPatches.MoveNext(TimingPatches.Method(typeof(Cmd), nameof(Cmd.Wait), [typeof(float), typeof(CancellationToken), typeof(bool)])),
        transpiler: new HarmonyMethod(typeof(PhysicsWaitPatch), nameof(Transpile)));

    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> code) {
        int count = 0;
        foreach (var instruction in code) {
            if (instruction.Calls(TimingPatches.Method(typeof(SceneTree), nameof(SceneTree.CreateTimer)))) {
                count++;
                instruction.opcode = OpCodes.Call;
                instruction.operand = TimingPatches.Method(typeof(PhysicsWaitPatch), nameof(CreateTimer));
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Cmd.Wait timer seam changed: {count}");
    }

    // Only this original call changes. All Cmd.Wait guards and cancellation remain native.
    private static SceneTreeTimer CreateTimer(SceneTree tree, double seconds, bool processAlways, bool processInPhysics, bool ignoreTimeScale) {
        if (TimingPatches.Enabled(nameof(PhysicsWaitPatch)) && Engine.PhysicsTicksPerSecond == 60) {
            processInPhysics = true;
            seconds = Math.Max(0, seconds - 1e-6);
        }
        return tree.CreateTimer(seconds, processAlways, processInPhysics, ignoreTimeScale);
    }
}
