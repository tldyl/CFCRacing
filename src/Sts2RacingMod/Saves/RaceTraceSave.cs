using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Sts2RacingMod.Sts2RacingMod.Saves;

/// <summary>
/// 一局的随机轨迹。每个关键决策点记一条 (purpose, scope, ordinals, seed)，
/// 赛后把两名选手的 trace 按 purpose 对齐 diff，就能定位「第几场战斗的哪个随机点开始分叉」。
/// </summary>
public class RaceTraceSave {
    [JsonRequired]
    public string seed { get; set; } = "";
    [JsonRequired]
    public string startTime { get; set; } = "";
    // 游戏程序集 SHA256 / mod 版本，读档前必须一致。
    [JsonRequired]
    public string build { get; set; } = "";
    // 达到上限或中途关闭记录时为 true，明确标识不完整前缀。
    [JsonRequired]
    public bool truncated { get; set; }
    [JsonRequired]
    public List<RaceTraceEntry> entries { get; set; } = [];
}

public class RaceTraceEntry {
    [JsonRequired]
    public int seq { get; set; }
    public int act { get; set; }
    public int floor { get; set; }
    public string room { get; set; } = "";
    [JsonRequired]
    public string purpose { get; set; } = "";
    [JsonRequired]
    public string scope { get; set; } = "";
    [JsonRequired]
    public string ordinals { get; set; } = "";
    [JsonRequired]
    public string seed { get; set; } = "";
}
