namespace Sts2RacingMod.Sts2RacingMod.Saves;
public class RaceConfigSave {
    public bool MassAuditionMode { get; set; }
    /// <summary>是否记录随机轨迹（赛后可比对两名选手是否在某一点分叉）。默认开启。</summary>
    public bool enableRngTrace { get; set; } = true;
    /// <summary>
    /// 本局是否临时开放全部内容（比赛用）。解锁进度不同会让内容池不同，
    /// 于是同一个种子在不同账号上生成不同结果 —— 这是最大的「合法歪种」来源。
    /// 只影响本局，不改存档解锁进度。
    /// </summary>
    public bool unlockAllContent { get; set; }
}
