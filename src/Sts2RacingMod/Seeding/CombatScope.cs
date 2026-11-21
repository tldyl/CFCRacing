using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 战斗作用域：把「战斗内专用」的随机通道一次性按 (run seed, 第 N 场战斗, 遭遇战) 重建。
///
/// 原版只有在战斗开场洗牌时被重播种，而 MonsterAi / 战斗内抽牌选择 / 随机目标 / 能量消耗
/// 这些通道仍是从开局一路累计的流。结果就是：一场战斗里多打一张随机牌、多触发一次敌人 AI 分支，
/// 都会把之后所有战斗的这些通道推偏。现在每场战斗开始时整体重建，战斗内与战斗外、
/// 以及不同战斗之间彻底解耦。
///
/// 重建带「本场已经重建过」的记忆：读档恢复战斗时会再次经过 SetUpCombat，此时必须保留
/// 存档里恢复出来的通道状态，否则读档就等于把战斗内的随机重掷一遍。
/// </summary>
public static class CombatScope {
    /// <summary>只重建战斗内专用的通道。UpFront / UnknownMapPoint / Niche / TreasureRoomRelics 不动。</summary>
    private static readonly RunRngType[] Channels = [
        RunRngType.Shuffle,
        RunRngType.MonsterAi,
        RunRngType.CombatCardGeneration,
        RunRngType.CombatPotionGeneration,
        RunRngType.CombatCardSelection,
        RunRngType.CombatEnergyCosts,
        RunRngType.CombatTargets,
        RunRngType.CombatOrbs
    ];

    public static string Scope(RunState runState) {
        return RoomOrdinals.Scope(CFCRacingMod.RunSave.Get(runState), runState.CurrentRoom.RoomType);
    }

    public static long EncounterHash(RunState runState) {
        return runState.CurrentRoom is CombatRoom combatRoom
            ? unchecked((long) StringHelper.GetDeterministicHashCode(combatRoom.Encounter.Id.Entry))
            : 0L;
    }

    /// <summary>本场战斗的作用域标识，用于判断是否需要重建。</summary>
    public static string Key(RunState runState) {
        return $"{Scope(runState)}|{EncounterHash(runState)}";
    }

    /// <summary>按本场战斗的作用域重建所有战斗内通道。已经重建过则什么也不做。</summary>
    public static void Rebuild(RunState runState) {
        string key = Key(runState);
        if (CFCRacingMod.RunSave.Get(runState).combatScope == key) {
            return;
        }
        CFCRacingMod.RunSave.Modify(runState, save => save.combatScope = key);

        string scope = Scope(runState);
        long encounterHash = EncounterHash(runState);
        Dictionary<RunRngType, Rng> rngs =
            (Dictionary<RunRngType, Rng>) AccessTools.Field(typeof(RunRngSet), "_rngs").GetValue(runState.Rng)!;
        foreach (RunRngType channel in Channels) {
            rngs[channel] = RngSeeds.New(runState.Rng.Seed, $"combat.{channel}", scope, encounterHash);
        }
    }
}
