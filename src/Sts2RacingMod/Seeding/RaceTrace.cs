using System;
using System.Collections.Generic;
using System.Globalization;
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
    private static bool truncated;
    private static bool enabled = true;

    /// <summary>写盘委托，由 <see cref="CFCRacingMod"/> 初始化时注入；未注入时只保留在内存里。</summary>
    public static Action<string, RaceTraceSave>? Writer;

    public static string CurrentKey => currentKey;

    /// <summary>当前累积的轨迹快照（导出/测试用）。</summary>
    public static IReadOnlyList<RaceTraceEntry> Snapshot => Entries;

    /// <summary>开新局：清空并把轨迹绑定到本局。</summary>
    public static void Begin(string key, string seed, bool traceEnabled) {
        currentKey = key;
        currentSeed = seed;
        Entries.Clear();
        truncated = false;
        enabled = traceEnabled;
    }

    /// <summary>记录一个派生点。永不抛异常。</summary>
    public static void Record(string purpose, string? scope, long[] ordinals, ulong seed) {
        if (!enabled || currentKey.Length == 0) {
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
    /// address 的完整 key 放进 scope（截断），attempt 放进 ordinals，采样值放进 seed ——
    /// 比对脚本按 purpose 分组、按 (scope, ordinals) 配对即可，无需改动。
    /// </summary>
    public static void RecordSeedline(string purpose, string addressKey, long attempt, ulong value) {
        Record(purpose, SeedlineTrace.ClampScope(addressKey), [attempt], value);
    }

    /// <summary>把当前累积的轨迹交给写盘委托。</summary>
    public static void Flush() {
        if (currentKey.Length == 0 || Entries.Count == 0 || Writer == null) {
            return;
        }
        RaceTraceSave snapshot = new() {
            seed = currentSeed,
            startTime = currentKey,
            truncated = truncated,
            entries = [..Entries]
        };
        try {
            Writer(currentKey, snapshot);
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 轨迹写入失败（不影响游戏）：{e.Message}");
        }
    }
}
