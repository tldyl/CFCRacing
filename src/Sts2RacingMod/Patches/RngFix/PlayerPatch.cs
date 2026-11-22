using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PlayerPatch {
    /// <summary>
    /// 开场洗牌只用当前 Shuffle 通道，不再单独派生种子。
    ///
    /// 战斗内所有通道（含 Shuffle）已经在 <see cref="CombatManagerPatch"/> 里按本场战斗的作用域
    /// 统一重建过了，这里如果重新派生一次，读档恢复战斗时就会把 Shuffle 重置回战斗开头，
    /// 等于给了一个重掷抽牌顺序的口子。改成直接取通道实例后：
    ///   * 新战斗 —— 拿到 SetUpCombat 刚重建的新实例；
    ///   * 读档恢复 —— 拿到存档恢复出来的实例，进度不丢。
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.PopulateCombatState))]
    public static class PatchPopulateCombatState {
        public static void Prefix(Player __instance, ref Rng rng, CombatState state) {
            if (Determinism.Delegated) {
                return;
            }
            if (state.RunState is RunState runState) {
                rng = runState.Rng.Shuffle;
            }
        }
    }
}
