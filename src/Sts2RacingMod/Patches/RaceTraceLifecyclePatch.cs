using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public static class RaceTraceLifecyclePatch {
    // RitsuLib 已在 RunState.FromSerializable 后导入 RunSave。
    // 在房间校验、OnRunLoaded 及后续 LoadRun 产生采样前绑定本局轨迹。
    [HarmonyPatch(typeof(RunManager), "InitializeSavedRun")]
    public static class Load {
        public static void Prefix(RunManager __instance) {
            // 多人和回放也走 InitializeSavedRun，但只能恢复单人局轨迹。
            if (__instance.NetService.Type != NetGameType.Singleplayer ||
                __instance.DebugOnlyGetState() is not { } runState) {
                RaceTrace.End();
                return;
            }
            CFCRacingMod.ResumeTrace(runState);
        }
    }

    [HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
    public static class Leave {
        public static void Prefix() => RaceTrace.End();
    }
}
