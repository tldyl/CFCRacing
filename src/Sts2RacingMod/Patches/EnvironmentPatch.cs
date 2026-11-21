using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

/// <summary>
/// 读档时校验运行环境是否与开局一致（见 <see cref="EnvironmentSnapshot"/>）。
/// </summary>
[HarmonyPatch(typeof(RunManager), "InitializeSavedRun")]
public static class EnvironmentPatch {
    public static void Postfix() {
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState != null) {
            EnvironmentSnapshot.VerifyOnLoad(runState);
        }
    }
}
