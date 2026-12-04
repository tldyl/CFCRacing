using System.Reflection.Emit;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

internal static class ShuffleCadencePatch {
    internal static void Install(Harmony harmony) => harmony.Patch(
        TimingPatches.MoveNext(TimingPatches.Method(typeof(CardPileCmd), nameof(CardPileCmd.Shuffle))),
        transpiler: new HarmonyMethod(typeof(ShuffleCadencePatch), nameof(Transpile)));

    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> code) {
        int count = 0;
        foreach (var instruction in code) {
            if (instruction.Calls(TimingPatches.Method(typeof(Node), nameof(Node.GetProcessDeltaTime)))) {
                count++; instruction.opcode = OpCodes.Call;
                instruction.operand = TimingPatches.Method(typeof(ShuffleCadencePatch), nameof(Delta));
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Shuffle cadence seam changed: {count}");
    }

    private static double Delta(Node node) => TimingPatches.Enabled(nameof(ShuffleCadencePatch)) ? 1d / 60 : node.GetProcessDeltaTime();
}
