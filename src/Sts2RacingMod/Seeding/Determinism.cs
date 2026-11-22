using MegaCrit.Sts2.Core.Logging;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 随机控制的归属判定。
///
/// 装了 Seedline 时，两套重播种同时介入会互相覆盖，所以必须只留一方：
/// 随机一致性交给 Seedline，本 mod 只保留赛事侧（SL 计次、计时、统计、海选模式）
/// 和轨迹观测。所有 RNG 干预补丁在 <see cref="Delegated"/> 为真时直接短路。
///
/// 检测到 Seedline 程序集时**强制**委派，不看配置——因为 Seedline 一旦加载就会
/// 全量接管随机，我们这边再插一脚只会把结果弄歪。
/// </summary>
public static class Determinism {
    private static bool delegated;
    private static bool seedlineDetected;

    /// <summary>随机控制是否已交给外部（Seedline）。为真时所有 RNG 干预补丁短路。</summary>
    public static bool Delegated => delegated;

    /// <summary>是否检测到 Seedline。</summary>
    public static bool SeedlineDetected => seedlineDetected;

    /// <summary>刷新判定。初始化与开新局时各调一次即可（配置不会在局内变更）。</summary>
    public static void Refresh() {
        seedlineDetected = SeedlineTrace.AddressRandomType() != null;
        bool configured = false;
        try {
            configured = CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).delegateDeterminismToSeedline;
        } catch {
            // 配置还没就绪时按未配置处理
        }
        bool was = delegated;
        delegated = configured || seedlineDetected;
        if (seedlineDetected && !configured && !was) {
            Log.Warn("[CFCRacingMod] 检测到 Seedline：随机控制已强制交由它托管，本 mod 只保留赛事侧与轨迹观测。");
        } else if (configured && !was) {
            Log.Info("[CFCRacingMod] 配置要求：随机控制交给 Seedline，本 mod 只保留赛事侧与轨迹观测。");
        }
    }
}
