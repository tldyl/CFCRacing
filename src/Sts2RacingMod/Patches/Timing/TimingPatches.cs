using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.Timing;

/// <summary>独立事务安装，不交给全局 HarmonyPatch 扫描器。</summary>
internal static class TimingPatches {
    private static readonly HashSet<string> installed = [];
    private static bool initialized;

    internal static bool Configured => CFCRacingMod.ConfigSave?.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).normalizeFpsTiming ?? true;
    internal static bool Enabled(string feature) => installed.Contains(feature) && Configured
        && SaveManager.Instance?.PrefsSave?.FastMode != FastModeType.Instant;

    internal static void InstallAll() {
        if (initialized) return;
        initialized = true;
        Install(nameof(PhysicsWaitPatch), PhysicsWaitPatch.Install);
        Install(nameof(ScopedCardDrawTweenPatch), ScopedCardDrawTweenPatch.Install);
        Install(nameof(ActionExecutorWaitPatch), ActionExecutorWaitPatch.Install);
        Install(nameof(ZeroCallbackTweenPatch), ZeroCallbackTweenPatch.Install);
        Install(nameof(ShuffleCadencePatch), ShuffleCadencePatch.Install);
    }

    private static void Install(string feature, Action<Harmony> patch) {
        var harmony = new Harmony("CFCRacingMod.Timing." + feature);
        try {
            patch(harmony);
            installed.Add(feature); // No runtime feature is active before every seam succeeds.
            Log.Info($"[CFCRacingMod] Timing installed {feature}");
        } catch (Exception e) {
            try { harmony.UnpatchAll(harmony.Id); }
            catch (Exception rollback) { Log.Error($"[CFCRacingMod] Timing rollback failed {feature}: {rollback.Message}"); }
            CFCRacingMod.FailedPatches.Add("Timing." + feature);
            Log.Error($"[CFCRacingMod] Timing install failed {feature}: {e.Message}");
        }
    }

    internal static MethodInfo Method(Type type, string name, Type[]? parameters = null) =>
        AccessTools.Method(type, name, parameters) ?? throw new MissingMethodException(type.FullName, name);

    internal static MethodInfo MoveNext(MethodInfo method) {
        Type state = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
            ?? throw new InvalidOperationException($"Missing async state machine: {method}");
        return Method(state, "MoveNext");
    }
}
