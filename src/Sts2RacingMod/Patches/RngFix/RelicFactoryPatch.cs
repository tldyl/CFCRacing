using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RelicFactoryPatch {
    /// <summary>
    /// 遗物稀有度改为「按序消费预生成序列」，不再消耗原版 RNG，这样两名选手的第 N 次
    /// RollRarity 必然拿到同一个稀有度，与之前 roll 过多少次、有没有触发额外 roll 无关。
    /// 序列在 <see cref="CFCRacingMod.EnsureRelicRarityList"/> 里按 (seed, batch) 确定性生成，
    /// 耗尽时自动续一批（以前只有开局那 400 项，第 401 次直接 IndexOutOfRange）。
    /// </summary>
    [HarmonyPatch(typeof(RelicFactory), "RollRarity", typeof(Rng))]
    public static class PatchRollRarity1 {
        public static bool Prefix(Rng rng, ref RelicRarity __result) {
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RelicRarity rarity = RelicRarity.Common;
            // 「续一批 + 取用 + 移除」放在同一次 Modify 里，避免读到与写回不一致的列表。
            CFCRacingMod.RunSave.Modify(runState, save => {
                CFCRacingMod.EnsureRelicRarityList(runState, save);
                rarity = save.relicRarityList[0];
                save.relicRarityList.RemoveAt(0);
            });
            __result = rarity;
            return false;
        }
    }
}
