using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class RewardsSetPatch {
    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
    public static class PatchWithRewardsFromRoom {
        public static void Postfix(RewardsSet __instance, AbstractRoom room) {
            Player player = __instance.Player;
            // if (!CardRarityOddsPatch.PatchEnterRoom.shouldResetCardRng) {
            //     return;
            // }
            // CardRarityOddsPatch.PatchEnterRoom.shouldResetCardRng = false;
            uint rewardIndex = 0;
            foreach (Reward reward in __instance.Rewards) {
                if (reward is not CardReward cardReward) {
                    continue;
                }
                Rng? rng;
                Rng? rerollRng;
                ulong seed = player.RunState.Rng.Seed;
                rng = room.RoomType switch {
                    RoomType.Monster => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).monsterKilled * 2580)),
                    RoomType.Elite => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).eliteKilled * 2581)),
                    RoomType.Boss => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).bossKilled * 2582)),
                    RoomType.Shop => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).shopEntered * 2583)),
                    _ => null
                };
                seed += 1290;
                rerollRng = room.RoomType switch {
                    RoomType.Monster => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).monsterKilled * 2580)),
                    RoomType.Elite => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).eliteKilled * 2581)),
                    RoomType.Boss => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).bossKilled * 2582)),
                    RoomType.Shop => new Rng(seed + rewardIndex + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).shopEntered * 2583)),
                    _ => null
                };
                if (rng != null) {
                    CardCreationOptions options = (CardCreationOptions) AccessTools.PropertyGetter(typeof(CardReward), "Options").Invoke(cardReward, []);
                    CardCreationOptions rerollOptions = (CardCreationOptions) AccessTools.PropertyGetter(typeof(CardReward), "RerollOptions").Invoke(cardReward, []);
                    options.WithRngOverride(rng);
                    if (rerollOptions != null) {
                        rerollOptions.WithRngOverride(rerollRng);
                    }
                }
                rewardIndex++;
            }
        }
    }

    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithCustomRewards))]
    public static class PatchWithCustomRewards {
        public static void Postfix(RewardsSet __instance, List<Reward> rewards) {
            Player player = __instance.Player;
            uint rewardIndex = 0;
            foreach (Reward reward in rewards) {
                if (reward is not CardReward cardReward) {
                    continue;
                }
                Rng? rng;
                Rng? rerollRng;
                ulong seed = player.RunState.Rng.Seed;
                RaceRunSave runSave = CFCRacingMod.RunSave.Get((RunState) player.RunState);
                if (player.RunState.CurrentRoom is EventRoom eventRoom) {
                    if (eventRoom.CanonicalEvent is AncientEventModel) {
                        rng = new Rng(seed + rewardIndex + (ulong)runSave.ancientVisited * 2585);
                        seed += 1290;
                        rerollRng = new Rng(seed + rewardIndex + (ulong)runSave.ancientVisited * 2585);
                    } else {
                        rng = new Rng(seed + rewardIndex + (ulong)runSave.eventEntered * 2584);
                        seed += 1290;
                        rerollRng = new Rng(seed + rewardIndex + (ulong)runSave.eventEntered * 2584);
                    }
                } else {
                    PatchWithRewardsFromRoom.Postfix(__instance, player.RunState.CurrentRoom);
                    return;
                }
                if (rng != null) {
                    CardCreationOptions options = (CardCreationOptions) AccessTools.PropertyGetter(typeof(CardReward), "Options").Invoke(cardReward, []);
                    CardCreationOptions rerollOptions = (CardCreationOptions) AccessTools.PropertyGetter(typeof(CardReward), "RerollOptions").Invoke(cardReward, []);
                    options.WithRngOverride(rng);
                    if (rerollOptions != null) {
                        rerollOptions.WithRngOverride(rerollRng);
                    }
                }
                rewardIndex++;
            }
        }
    }
}
