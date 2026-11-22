using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Seeding;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RewardsSetPatch {
    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
    public static class PatchWithRewardsFromRoom {
        public static void Postfix(RewardsSet __instance, AbstractRoom room) {
            Fill(__instance, room.RoomType);
        }
    }

    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithCustomRewards))]
    public static class PatchWithCustomRewards {
        public static void Postfix(RewardsSet __instance, List<Reward> rewards) {
            Fill(__instance, __instance.Player.RunState.CurrentRoom.RoomType);
        }
    }

    /// <summary>
    /// 给奖励集合里的每个卡牌奖励确认一个确定的随机流。
    ///
    /// 以前这里对 Options 和 RerollOptions 各调用一次 WithRngOverride，想做成
    /// 「首发用 A、重 roll 用 B（seed+1290）」。但 CardReward 构造里
    /// <c>Options = options.WithFlags(...)</c> 与 <c>RerollOptions = options.WithFlags(...)</c>
    /// 拿到的是同一个对象引用（WithFlags 是 mutate 并返回 this），后一次写入会把前一次覆盖掉，
    /// A/B 分离从未生效，首发其实一直在用 +1290 的那个种子。
    ///
    /// 现在上游（CardCreationOptions.ForRoom / ForNonCombatWith*Odds）已经按房间派生好了确定种子，
    /// 这里只在为 null（未覆盖的路径）时兜底，不再覆盖上游结果。重 roll 会继续消耗同一个
    /// Rng 实例，天然得到与首发不同的一组。
    /// </summary>
    private static void Fill(RewardsSet rewardsSet, RoomType roomType) {
        if (Determinism.Delegated) {
            return;
        }
        Player player = rewardsSet.Player;
        if (player.RunState is not RunState runState) {
            return;
        }
        string scope = RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(runState), roomType);
        int rewardIndex = 0;
        foreach (Reward reward in rewardsSet.Rewards) {
            if (reward is not CardReward cardReward) {
                continue;
            }
            CardCreationOptions? options = (CardCreationOptions?) AccessTools
                .PropertyGetter(typeof(CardReward), "Options")
                .Invoke(cardReward, []);
            if (options is {RngOverride: null}) {
                options.WithRngOverride(RngSeeds.New(runState.Rng.Seed, "card.reward.fallback", scope, rewardIndex));
            }
            rewardIndex++;
        }
    }
}
