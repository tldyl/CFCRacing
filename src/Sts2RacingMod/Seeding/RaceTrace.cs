using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 随机轨迹记录（旁路，任何异常都不能影响游戏）。
///
/// 每个 <see cref="RngSeeds.New"/> 派生点自动记一条，内容包括当时的 act/floor/房间类型，
/// 以及 (purpose, scope, ordinals, seed)。赛后把两份 trace 按 purpose 顺序对齐 diff：
/// 第一个不同的 (scope, ordinals) 就是分叉点；若 scope/ordinals 相同但 seed 不同，
/// 说明派生输入（run seed）本身就不一致。
///
/// 只保留最近一局的记录；进入新房间和收局时批量落盘，崩溃时最多丢一个房间的轨迹。
/// </summary>
public static class RaceTrace {
    /// <summary>单局条目上限。正常一局大约 500~1500 条（每场战斗 8 条通道 + 每房间几次奖励）。</summary>
    private const int MaxEntries = 20000;

    private static readonly List<RaceTraceEntry> Entries = [];
    private static string currentKey = "";
    private static string currentSeed = "";
    private static string currentBuild = "";
    private static bool truncated;
    private static bool enabled = true;

    /// <summary>写盘委托，由 <see cref="CFCRacingMod"/> 开局或读档时绑定到本局文件。</summary>
    public static Action<string, RaceTraceSave>? Writer;

    public static string CurrentKey => currentKey;
    public static bool IsRecording => enabled && !truncated && currentKey.Length > 0;

    /// <summary>当前累积的轨迹快照（导出/测试用）。</summary>
    public static IReadOnlyList<RaceTraceEntry> Snapshot => Entries;

    /// <summary>开新局：清空并把轨迹绑定到本局。</summary>
    public static void Begin(string key, string seed, bool traceEnabled, string build = "") {
        currentKey = traceEnabled ? key : "";
        currentSeed = seed;
        currentBuild = build;
        Entries.Clear();
        truncated = false;
        enabled = traceEnabled;
    }

    /// <summary>恢复已落盘的完整前缀；校验失败时解绑，禁止覆盖原文件。</summary>
    public static bool Resume(string key, string seed, string build, bool traceEnabled, RaceTraceSave saved) {
        Begin("", "", false);
        if (!traceEnabled || !IsValid(key, seed, build, saved)) return false;
        Begin(key, seed, true, build);
        Entries.AddRange(saved.entries);
        truncated = saved.truncated;
        return true;
    }

    public static bool IsValid(string key, string seed, string build, RaceTraceSave? saved) {
        if (key.Length == 0 || string.IsNullOrWhiteSpace(seed) || string.IsNullOrWhiteSpace(build) ||
            Regex.IsMatch(build, "(^|/)unknown(/|$)", RegexOptions.IgnoreCase) ||
            saved == null || saved.startTime != key || saved.seed != seed || saved.build != build ||
            saved.entries == null || saved.entries.Count > MaxEntries) {
            return false;
        }
        for (int i = 0; i < saved.entries.Count; i++) {
            RaceTraceEntry? entry = saved.entries[i];
            // 与比对脚本保持同一条目格式，损坏的内容不能在读档时被改写。
            if (entry == null || entry.seq != i || string.IsNullOrWhiteSpace(entry.purpose) ||
                entry.scope == null || entry.ordinals == null || entry.seed == null ||
                !Regex.IsMatch(entry.ordinals, @"\A(?:-?[0-9]+(?:,-?[0-9]+)*)?\z") ||
                !Regex.IsMatch(entry.seed, @"\A0[xX][0-9a-fA-F]{16}\z")) {
                return false;
            }
        }
        return true;
    }

    /// <summary>离开本局前落盘并解绑，菜单或下一局的采样不能写进旧轨迹。</summary>
    public static bool End() {
        bool written = Flush();
        Begin("", "", false);
        Writer = null;
        return written;
    }

    /// <summary>记录中断后，保留的前缀必须显式标为不完整。</summary>
    public static void Stop() {
        truncated = true;
        End();
    }

    /// <summary>记录一个派生点。永不抛异常。</summary>
    public static void Record(string purpose, string? scope, long[] ordinals, ulong seed) {
        if (!enabled || truncated || currentKey.Length == 0) {
            return;
        }
        if (Entries.Count >= MaxEntries) {
            truncated = true;
            return;
        }
        try {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            Entries.Add(new RaceTraceEntry {
                seq = Entries.Count,
                act = runState?.CurrentActIndex ?? -1,
                floor = runState?.TotalFloor ?? -1,
                room = runState?.CurrentRoom?.RoomType.ToString() ?? "",
                purpose = purpose,
                scope = scope ?? "",
                ordinals = string.Join(",", ordinals),
                seed = "0x" + seed.ToString("X16", CultureInfo.InvariantCulture)
            });
        } catch {
            // 轨迹只是诊断数据，绝不能影响游戏。
        }
    }

    /// <summary>
    /// 记录一次 Seedline 的随机采样。
    /// address 的完整 key 放进 scope，attempt 放进 ordinals，采样值放进 seed ——
    /// 比对脚本按 purpose 分组、按 (scope, ordinals) 配对即可，无需改动。
    /// </summary>
    public static void RecordSeedline(string purpose, string addressKey, long attempt, ulong value) {
        Record(purpose, addressKey, [attempt], value);
    }

    /// <summary>把当前累积的轨迹交给写盘委托。</summary>
    public static bool Flush() {
        RaceTraceFile.RetryPendingTruncations();
        if (!enabled || currentKey.Length == 0 || Writer == null) {
            return false;
        }
        RaceTraceSave snapshot = new() {
            seed = currentSeed,
            startTime = currentKey,
            build = currentBuild,
            truncated = truncated,
            entries = [..Entries]
        };
        try {
            Writer(currentKey, snapshot);
            return true;
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 轨迹写入失败（不影响游戏）：{e.Message}");
            return false;
        }
    }
}
