namespace Sts2RacingMod.Sts2RacingMod.Saves;
public class RaceConfigSave {
    /// <summary>统一战斗等待与牌堆动画节奏，减少帧率差异。默认开启。</summary>
    public bool normalizeFpsTiming { get; set; } = true;
    public bool MassAuditionMode { get; set; }
    /// <summary>是否记录随机轨迹（赛后可比对两名选手是否在某一点分叉）。默认开启。</summary>
    public bool enableRngTrace { get; set; } = true;
    /// <summary>
    /// 本局是否临时开放全部内容（比赛用）。解锁进度不同会让内容池不同，
    /// 于是同一个种子在不同账号上生成不同结果 —— 这是最大的「合法歪种」来源。
    /// 只影响本局，不改存档解锁进度。
    /// </summary>
    public bool unlockAllContent { get; set; }
    /// <summary>
    /// 遗物是否按「来源 + 稀有度」分袋抽取（P4 遗物一致性）。默认开启。
    /// 关闭后退回原版 RelicGrabBag + 预生成稀有度序列。
    /// </summary>
    public bool deterministicRelics { get; set; } = true;
    /// <summary>
    /// 把整套随机控制交给 Seedline 托管（赛事侧与轨迹观测仍由本 mod 负责）。
    /// 检测到 Seedline 已加载时会强制生效，避免两套重播种同时介入。
    /// </summary>
    public bool delegateDeterminismToSeedline { get; set; }
}
