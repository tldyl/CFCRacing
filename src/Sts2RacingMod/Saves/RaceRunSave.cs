using MegaCrit.Sts2.Core.Entities.Relics;

namespace Sts2RacingMod.Sts2RacingMod.Saves;

public class RaceRunSave {
    // 本局独立轨迹文件的标识；不随房间读档回退，不能用种子猜测另一局的文件。
    public string traceKey { get; set; } = "";
    public int monsterKilled {get; set;}
    public int eliteKilled {get; set;}
    public int bossKilled {get; set;}
    public int eventEntered {get; set;}
    public int ancientVisited {get; set;}
    public int shopEntered {get; set;}
    /// <summary>进过几个宝箱房。宝箱的遗物稀有度/身份要按「第几个宝箱」对齐。</summary>
    public int treasureEntered {get; set;}
    // 已废弃：药水掉落/生成改为按房间派生，不再按调用次数计数。字段保留仅为兼容旧存档。
    public int randomPotionDropCall {get; set;}
    public int randomPotionPopulateCall {get; set;}
    public int randomRelicDropped {get; set;}
    public float monsterRarityOdds {get; set;}
    public float eliteRarityOdds {get; set;}
    public float bossRarityOdds {get; set;}
    public float shopRarityOdds {get; set;}
    public float lastEnterTime {get; set;}
    public bool act3BossSlain {get; set;}
    public List<RelicRarity> relicRarityList { get; set; } = [];
    // 遗物稀有度序列已经补充过几批（每批 400 项）。列表耗尽时按批次继续确定性地续生成。
    public int relicRarityBatch {get; set;}
    // 本局启动时未能成功挂载的补丁（版本漂移诊断用）。非空说明本局 RNG 一致性无保障。
    public List<string> failedPatches { get; set; } = [];
    // 每个 purpose 在「当前作用域」内已经用到第几个序号。作用域变化（换房间）时自动归零。
    // 只保留每个 purpose 的一条记录，所以大小固定，不会随局内进度增长。
    public Dictionary<string, RaceOrdinal> ordinals { get; set; } = new(StringComparer.Ordinal);
    // 进入当前房间时的作用域。同一房间内所有卡牌奖励共用它，
    // 避免「额外奖励在计数器递增前创建、基础奖励在之后创建」导致序号从 0 重来。
    public string roomScope { get; set; } = "";
    // 已经按哪个战斗作用域重建过战斗内随机通道。读档恢复战斗时用它避免重置通道状态。
    public string combatScope { get; set; } = "";
    // 开局时的运行环境快照（游戏版本 / mod 列表 / 解锁进度等），读档时比对告警。
    public RaceEnvironment environment { get; set; } = new();
    // 遗物供应袋：key = "{来源}|{稀有度}"，value = 该袋内遗物 id 的固定顺序（首次使用时构建并落盘）。
    public Dictionary<string, List<string>> relicOrders { get; set; } = new(StringComparer.Ordinal);
    // 本局已经取走的遗物 id（跨袋去重，遗物全局唯一）。
    public List<string> takenRelics { get; set; } = [];
}

/// <summary>某个 purpose 的序号状态：作用域标识 + 已用次数。</summary>
public class RaceOrdinal {
    public string scope { get; set; } = "";
    public int value { get; set; }
}
