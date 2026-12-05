using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 随机控制的归属判定。
///
/// 装了 Seedline 时，两套重播种同时介入会互相覆盖，所以必须只留一方：
/// 随机一致性交给 Seedline，本 mod 只保留赛事侧（SL 计次、计时、统计、海选模式）
/// 和轨迹观测。所有 RNG 干预补丁在 <see cref="Delegated"/> 为真时直接短路。
///
/// 只根据游戏 mod 列表中的加载状态委派，不依赖轨迹观测是否可用。
/// </summary>
public static class Determinism {
    private static bool seedlineDetected;

    /// <summary>随机控制是否已交给外部（Seedline）。为真时所有 RNG 干预补丁短路。</summary>
    public static bool Delegated => seedlineDetected;

    /// <summary>Seedline 是否已启用并加载。</summary>
    public static bool SeedlineDetected => seedlineDetected;

    /// <summary>初始化、主菜单就绪与开新局时刷新，兼容 Seedline 后加载。</summary>
    public static void Refresh() {
        bool was = seedlineDetected;
        seedlineDetected = ModManager.Mods.Any(mod => mod.state == ModLoadState.Loaded
            && string.Equals(mod.manifest?.id, "Seedline", StringComparison.OrdinalIgnoreCase));
        if (seedlineDetected && !was) {
            Log.Info("[CFCRacingMod] Seedline 已加载：随机控制交由它托管，本 mod 只保留赛事侧与轨迹观测。");
        }
    }
}
