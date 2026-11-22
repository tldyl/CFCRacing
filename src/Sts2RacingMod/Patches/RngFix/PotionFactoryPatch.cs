using HarmonyLib;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class PotionFactoryPatch {
    /// <summary>
    /// 药水生成流：按 (房间, 房间内第几次生成) 派生。
    ///
    /// 序号只在真的产出药水之后才推进（Postfix），所以 count == 0 或提前 return 的调用
    /// 不会白白吃掉一个序号。以前是在 Prefix 里无条件 ++，任何空调用都会让后续序列漂移。
    /// </summary>
    [HarmonyPatch(typeof(PotionFactory), "CreateRandomPotions")]
    public static class PatchCreateRandomPotions {
        public static void Prefix(IEnumerable<PotionModel> options, int count, ref Rng rng) {
            if (Determinism.Delegated || count <= 0) {
                return;
            }
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            string scope = RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(runState), runState.CurrentRoom.RoomType);
            rng = RngSeeds.New(runState.Rng.Seed, "potion.generate", scope,
                RoomOrdinals.Peek(runState, "potion.generate", scope));
        }

        public static void Postfix(int count) {
            if (Determinism.Delegated || count <= 0) {
                return;
            }
            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RoomOrdinals.Take(runState, "potion.generate", RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(runState), runState.CurrentRoom.RoomType));
        }
    }
}
