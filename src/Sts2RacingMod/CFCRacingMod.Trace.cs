using System;
using System.IO;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Utils.Persistence;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod;

public partial class CFCRacingMod {
    private static RaceTraceFile? traceFile;
    private static string TraceBuild => $"{EnvironmentSnapshot.GameBuild}/{EnvironmentSnapshot.ModVersion}";

    private static void InitializeTraceLifecycle() {
        RitsuLibFramework.SubscribeLifecycle<RunSavingEvent>(_ => RaceTrace.Flush());
        ProfileManager.Instance.ProfileChanged += (_, _) => RaceTrace.End();
    }

    internal static void StartTrace(RunStartedEvent evt) {
        RaceTrace.End();
        SeedlineTrace.ResetCounters();
        traceFile = null;
        if (evt.IsMultiplayer || RunManager.Instance?.NetService?.Type != NetGameType.Singleplayer) return;
        RunState runState = evt.RunState;
        try {
            // 关闭时不生成标识、不绑定也不写空文件；中途开启只能从下一局开始。
            RunSave.Modify(runState, save => save.traceKey = "");
            if (!ConfigSave.Get<RaceConfigSave>(ConfigSaveKey).enableRngTrace) return;
            string key = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N");
            traceFile = new RaceTraceFile(key);
            RunSave.Modify(runState, save => save.traceKey = key);
            RaceTrace.Begin(key, runState.Rng.StringSeed, true, TraceBuild);
            RaceTrace.Writer = traceFile.Write;
            // 记录启用的空前缀也需要身份信息，下一次读档才能验证归属。
            RaceTrace.Flush();
        } catch (Exception e) {
            RaceTrace.Begin("", "", false);
            Log.Warn($"[CFCRacingMod] 轨迹初始化失败（不影响游戏）：{e.Message}");
        }
    }

    public static void ResumeTrace(RunState runState) {
        // CleanUp / RunSaving 已负责写盘。加载时不得先把旧内存覆盖到待校验文件。
        RaceTrace.Begin("", "", false);
        RaceTrace.Writer = null;
        SeedlineTrace.ResetCounters();
        traceFile = null;
        try {
            string key = RunSave.Get(runState).traceKey;
            if (string.IsNullOrEmpty(key)) return;
            RaceTraceFile file = new(key);
            RaceTraceSave? saved = file.Read();
            if (!RaceTrace.IsValid(key, runState.Rng.StringSeed, TraceBuild, saved)) {
                throw new InvalidDataException("轨迹文件损坏、不属于本局或版本不兼容，停止记录且不覆盖原文件。");
            }
            if (!ConfigSave.Get<RaceConfigSave>(ConfigSaveKey).enableRngTrace) {
                file.Stop();
                RunSave.Modify(runState, save => save.traceKey = "");
                return;
            }
            if (file.Stopped) {
                throw new InvalidDataException("本局曾关闭轨迹记录，不能继续拼接已有轨迹。");
            }
            if (!RaceTrace.Resume(key, runState.Rng.StringSeed, TraceBuild, true, saved!)) return;
            traceFile = file;
            RaceTrace.Writer = file.Write;
            SeedlineTrace.RestoreCounters();
            Determinism.Refresh();
            SeedlineTrace.TryAttach(Harmony);
        } catch (Exception e) {
            RaceTrace.Begin("", "", false);
            Log.Warn($"[CFCRacingMod] 轨迹恢复失败（不影响游戏）：{e.Message}");
        }
    }

    internal static void SetTraceEnabled(RaceConfigSave config, bool value) {
        config.enableRngTrace = value;
        if (value || RaceTrace.CurrentKey.Length == 0) return;
        try {
            // 先保存已观测的前缀，再永久停止本局。旧存档也会被旁路标记挡住。
            RaceTrace.Stop();
            traceFile?.Stop();
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 轨迹停止标记写入失败（不影响游戏）：{e.Message}");
        } finally {
            RaceTrace.Begin("", "", false);
            RaceTrace.Writer = null;
        }
    }

    internal static void FinishTrace() {
        if (RaceTrace.Flush()) {
            Log.Info($"[CFCRacingMod] 随机轨迹已写入 race_trace_{RaceTrace.CurrentKey}.json");
        }
    }
}
