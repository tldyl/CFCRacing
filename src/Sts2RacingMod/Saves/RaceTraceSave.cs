using System.Collections.Generic;

namespace Sts2RacingMod.Sts2RacingMod.Saves;

/// <summary>
/// 一局的随机轨迹。每个关键决策点记一条 (purpose, scope, ordinals, seed)，
/// 赛后把两名选手的 trace 按 purpose 对齐 diff，就能定位「第几场战斗的哪个随机点开始分叉」。
/// </summary>
public class RaceTraceSave {
    public string seed { get; set; } = "";
    public string startTime { get; set; } = "";
    // 预留：环境快照（game build / mod 版本等），P4-11 填。
    public string build { get; set; } = "";
    // 条目数达到上限后停止记录，避免异常局把存档写爆。
    public bool truncated { get; set; }
    public List<RaceTraceEntry> entries { get; set; } = [];
}

public class RaceTraceEntry {
    public int seq { get; set; }
    public int act { get; set; }
    public int floor { get; set; }
    public string room { get; set; } = "";
    public string purpose { get; set; } = "";
    public string scope { get; set; } = "";
    public string ordinals { get; set; } = "";
    public string seed { get; set; } = "";
}
