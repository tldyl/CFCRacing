using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ProjectSettings = Godot.ProjectSettings;
using STS2RitsuLib.Utils.Persistence;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>每局独立文件，不注册到 ModDataStore；路径在绑定时固定，切换 profile 不会串写。</summary>
internal sealed class RaceTraceFile {
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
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

    public bool Stopped => File.Exists(path + ".stopped");

    public RaceTraceSave? Read() => JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(path));

    public void Write(string key, RaceTraceSave snapshot) {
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

    // 不改写轨迹本身。即使重新载入关闭追踪前的旧存档，也不能拼接出貌似完整的轨迹。
    public void Stop() {
        using FileStream marker = new(path + ".stopped", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        marker.Flush(flushToDisk: true);
    }
}
