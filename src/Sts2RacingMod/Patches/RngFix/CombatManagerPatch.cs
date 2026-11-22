using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

/// <summary>
/// 战斗开始时重建所有战斗内随机通道（见 <see cref="CombatScope"/>）。
/// SetUpCombat 在 PopulateCombatState 之前执行，所以开场洗牌拿到的一定是本场战斗的新实例。
/// </summary>
[HarmonyPatch(typeof(CombatManager), "SetUpCombat")]
public static class CombatManagerPatch {
    public static void Prefix(CombatState state) {
        if (Determinism.Delegated) {
            return;
        }
        if (state?.RunState is RunState runState) {
            CombatScope.Rebuild(runState);
        }
    }
}
