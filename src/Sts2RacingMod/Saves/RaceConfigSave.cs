namespace Sts2RacingMod.Sts2RacingMod.Saves;
public class RaceConfigSave {
    public bool MassAuditionMode { get; set; }
    /// <summary>是否记录随机轨迹（赛后可比对两名选手是否在某一点分叉）。默认开启。</summary>
    public bool enableRngTrace { get; set; } = true;
}
