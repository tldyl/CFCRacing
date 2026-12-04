using System.Collections.Generic;

namespace Sts2RacingMod.Sts2RacingMod.Saves;

/// <summary>
/// 开局时的运行环境快照。两名选手的「同种子一致」只有在环境一致时才成立：
/// 游戏版本不同、装的内容 mod 不同、解锁进度不同，内容池就不一样，同种子也会走出不同结果。
/// 这份快照在开局写入存档，读档时校验，不一致就告警（不阻断，因为本 mod 定位是共存而非替代）。
/// </summary>
public class RaceEnvironment {
    /// <summary>游戏程序集的 SHA256（与 Seedline 的判定口径一致）。</summary>
    public string gameBuild { get; set; } = "";
    public string modVersion { get; set; } = "";
    /// <summary>开局时已加载的其它 mod id（排序后，便于直接比对）。</summary>
    public List<string> mods { get; set; } = [];
    public int ascensionLevel { get; set; }
    public bool customGame { get; set; }
    public string gameMode { get; set; } = "";
    public int playerCount { get; set; }
    /// <summary>解锁内容摘要（数量），用于发现「一方解锁更多内容」这种合法歪种来源。</summary>
    public string unlocks { get; set; } = "";
    /// <summary>旧存档缺失时为 null，不推断其时序配置。</summary>
    public bool? normalizeFpsTiming { get; set; }
}
