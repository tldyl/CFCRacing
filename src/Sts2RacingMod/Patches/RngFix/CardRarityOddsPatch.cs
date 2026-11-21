using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib.RunData;

namespace Sts2RacingMod.Sts2RacingMod.Patches.RngFix;

public class CardRarityOddsPatch {
    [HarmonyPatch(typeof(CardRarityOdds), nameof(CardRarityOdds.Roll))]
    public static class PatchRoll {
        public static void Prefix(CardRarityOdds __instance, CardRarityOddsType type) {
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            float replacedValue = type switch {
                CardRarityOddsType.RegularEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds,
                CardRarityOddsType.EliteEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).eliteRarityOdds,
                CardRarityOddsType.BossEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).bossRarityOdds,
                CardRarityOddsType.Shop => runSave.Get(RunManager.Instance.DebugOnlyGetState()).shopRarityOdds,
                _ => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds
            };
            AccessTools.PropertySetter(typeof(CardRarityOdds), "CurrentValue").Invoke(__instance, [replacedValue]);
        }

        public static void Postfix(CardRarityOdds __instance, CardRarityOddsType type, CardRarity __result) {
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            runSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                if (__result == CardRarity.Rare) {
                    switch (type) {
                        case CardRarityOddsType.RegularEncounter:
                        case CardRarityOddsType.Uniform:
                            save.monsterRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.EliteEncounter:
                            save.eliteRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.BossEncounter:
                            save.bossRarityOdds = -0.05f;
                            break;
                        case CardRarityOddsType.Shop:
                            save.shopRarityOdds = -0.05f;
                            break;
                    }
                } else {
                    switch (type) {
                        case CardRarityOddsType.RegularEncounter:
                        case CardRarityOddsType.Uniform:
                            save.monsterRarityOdds = Math.Min(save.monsterRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.EliteEncounter:
                            save.eliteRarityOdds = Math.Min(save.eliteRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.BossEncounter:
                            save.bossRarityOdds = Math.Min(save.bossRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                        case CardRarityOddsType.Shop:
                            save.shopRarityOdds = Math.Min(save.shopRarityOdds + __instance.RarityGrowth, 0.4f);
                            break;
                    }
                }
            });
        }
    }

    [HarmonyPatch(typeof(AbstractRoom), "Enter")]
    public static class PatchEnterRoom {
        public static bool shouldResetRarityRng;
        public static int cardRngIndex;
        
        public static void Prefix(AbstractRoom __instance, IRunState? runState, bool isRestoringRoomStackBase) {
            shouldResetRarityRng = true;
            cardRngIndex = 0;
            foreach (Player player in RunManager.Instance.DebugOnlyGetState().Players) {
                Rng? rng;
                ulong seed = player.RunState.Rng.Seed;
                rng = __instance.RoomType switch {
                    RoomType.Monster => new Rng(seed + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).monsterKilled * 5280)),
                    RoomType.Elite => new Rng(seed + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).eliteKilled * 5281)),
                    RoomType.Boss => new Rng(seed + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).bossKilled * 5282)),
                    RoomType.Shop => new Rng(seed + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).shopEntered * 5283)),
                    _ => new Rng(seed + (ulong)(CFCRacingMod.RunSave.Get((RunState) player.RunState).monsterKilled * 5280))
                };
                Dictionary<PlayerRngType, Rng> _rngs = AccessTools.Field(typeof(PlayerRngSet), "_rngs").GetValue(player.PlayerRng) as Dictionary<PlayerRngType, Rng>;
                _rngs[PlayerRngType.Rewards] = rng;
            }
        }
    }
    
    // 注意：签名必须写全。v0.113 起两个重载的末尾 Rng 参数是可选参数（= null），
    // Harmony 的 AccessTools.Method 不会用可选参数补齐缺失的类型，省略会解析为 null 导致 PatchAll 抛异常。
    [HarmonyPatch(typeof(CardRarityOdds), "RollWithoutChangingFutureOdds", [typeof(CardRarityOddsType), typeof(Rng)])]
    public static class PatchRollWithoutChangingFutureOdds1 {
        public static void Prefix(CardRarityOdds __instance, CardRarityOddsType oddsType) {
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            float replacedValue = oddsType switch {
                CardRarityOddsType.RegularEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds,
                CardRarityOddsType.EliteEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).eliteRarityOdds,
                CardRarityOddsType.BossEncounter => runSave.Get(RunManager.Instance.DebugOnlyGetState()).bossRarityOdds,
                CardRarityOddsType.Shop => runSave.Get(RunManager.Instance.DebugOnlyGetState()).shopRarityOdds,
                _ => runSave.Get(RunManager.Instance.DebugOnlyGetState()).monsterRarityOdds
            };
            AccessTools.PropertySetter(typeof(CardRarityOdds), "CurrentValue").Invoke(__instance, [replacedValue]);
        }
    }

    [HarmonyPatch(typeof(CardRarityOdds), "RollWithoutChangingFutureOdds", [typeof(CardRarityOddsType), typeof(float), typeof(Rng)])]
    public static class PatchRollWithoutChangingFutureOdds2 {
        public static void Prefix(CardRarityOdds __instance, CardRarityOddsType type, float offset) {
            if (!PatchEnterRoom.shouldResetRarityRng) {
                return;
            }
            PatchEnterRoom.shouldResetRarityRng = false;
            Rng _rng = (Rng) AccessTools.Field(typeof(AbstractOdds), "_rng").GetValue(__instance);
            MegaRandom _random = (MegaRandom) AccessTools.Field(typeof(Rng), "_random").GetValue(_rng);

            RunState runState = RunManager.Instance.DebugOnlyGetState();
            RunSavedData<RaceRunSave> runSave = CFCRacingMod.RunSave;
            RaceRunSave raceRunSave = runSave.Get(runState);
            
            ulong seed = type switch {
                CardRarityOddsType.RegularEncounter => runState.Rng.Seed + (ulong) raceRunSave.monsterKilled * 8520,
                CardRarityOddsType.EliteEncounter => runState.Rng.Seed + (ulong) raceRunSave.eliteKilled * 8521,
                CardRarityOddsType.BossEncounter => runState.Rng.Seed + (ulong) raceRunSave.bossKilled * 8522,
                CardRarityOddsType.Shop => runState.Rng.Seed + (ulong) raceRunSave.shopEntered * 8523,
                _ => runState.Rng.Seed + (ulong) raceRunSave.monsterKilled * 8520
            };

            if (seed > 0) {
                AccessTools.Field(typeof(Rng), "_counter").SetValue(_rng, 0);
                _random.Reinitialise(seed);
            }
        }
    }
}
