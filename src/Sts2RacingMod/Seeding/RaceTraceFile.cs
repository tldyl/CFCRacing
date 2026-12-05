using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MegaCrit.Sts2.Core.Logging;
using ProjectSettings = Godot.ProjectSettings;
using STS2RitsuLib.Utils.Persistence;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>每局独立文件，不注册到 ModDataStore；路径在绑定时固定，切换 profile 不会串写。</summary>
internal sealed class RaceTraceFile {
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    // 只保留未能落盘的中断记录；解绑后仍可重试，但绝不能恢复追加。
    private static readonly Dictionary<string, RaceTraceSave> PendingTruncations = new(StringComparer.Ordinal);
    private readonly string path;

    public RaceTraceFile(string key) {
        if (string.IsNullOrEmpty(key) || key.Length > 80 ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) {
            throw new InvalidDataException("存档没有有效的轨迹标识，停止记录以保留已有轨迹。");
        }
        // 与 ModDataStore 的 Profile 槽使用同一解析规则，但不触发加载、迁移或损坏文件重命名。
        path = ProjectSettings.GlobalizePath(ProfileManager.Instance.GetFilePath(
            $"race_trace_{key}.json", SaveScope.Profile, "CFCRacingMod"));
    }

    public RaceTraceSave? Read() => JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(path));

    public bool TruncationPending => PendingTruncations.ContainsKey(path);

    public void Write(string key, RaceTraceSave snapshot) {
        try {
            WriteAtomic(path, snapshot);
            PendingTruncations.Remove(path);
        } catch {
            if (snapshot.truncated) PendingTruncations[path] = snapshot;
            throw;
        }
    }

    public static void RetryPendingTruncations() {
        foreach (var (path, pending) in PendingTruncations.ToArray()) {
            try {
                RaceTraceSave? disk = JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(path));
                if (!RaceTrace.IsValid(pending.startTime, pending.seed, pending.build, disk)) continue;
                // 磁盘仍是待写快照的前缀时补齐采样；否则保留新读到的有效内容，只标记中断。
                bool prefix = disk!.entries.Count <= pending.entries.Count && disk.entries.Zip(pending.entries)
                    .All(pair => JsonSerializer.Serialize(pair.First) == JsonSerializer.Serialize(pair.Second));
                RaceTraceSave snapshot = prefix ? pending : disk;
                snapshot.truncated = true;
                WriteAtomic(path, snapshot);
                PendingTruncations.Remove(path);
            } catch (Exception e) {
                Log.Warn($"[CFCRacingMod] 轨迹中断标记重试失败（不影响游戏）：{e.Message}");
            }
        }
    }

    private static void WriteAtomic(string path, RaceTraceSave snapshot) {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(stream, snapshot, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            // 同目录替换；写入失败时保留旧文件，不留下半份 JSON。
            File.Move(temporary, path, overwrite: true);
        } finally {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
