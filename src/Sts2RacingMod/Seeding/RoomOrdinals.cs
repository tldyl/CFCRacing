using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 作用域与「作用域内序号」的持久化。
///
/// 作用域必须是「房型 + 该房型的计数器」，也就是**决策序号**，不能是楼层/坐标：
/// 本 mod 要保证的是「不同路线的第 N 场战斗结果一致」，而不同路线第 N 场战斗所在的楼层不同，
/// 用楼层做作用域会让两条路线在第 2 场战斗就分叉。
///
/// 序号按 purpose 各存一条（scope + value），scope 变化（换房间）时自动归零。
/// 落盘后读档不会归零，所以也不能靠读档把房间内奖励重排一遍。
/// </summary>
public static class RoomOrdinals {
    /// <summary>该房型已经历过多少次（决策序号）。</summary>
    public static long Counter(RaceRunSave save, RoomType roomType) {
        return roomType switch {
            RoomType.Elite => save.eliteKilled,
            RoomType.Boss => save.bossKilled,
            RoomType.Shop => save.shopEntered,
            RoomType.Event => save.eventEntered,
            RoomType.Treasure => save.treasureEntered,
            // Monster / RestSite / Map / Unassigned：沿用原实现的兜底口径。
            _ => save.monsterKilled
        };
    }

    /// <summary>当前作用域标识。不含楼层，保证不同路线的同一个决策点对齐。</summary>
    public static string Scope(RaceRunSave save, RoomType roomType) {
        return $"{roomType}|{Counter(save, roomType)}";
    }

    /// <summary>记录本次进入房间的作用域（只在变化时写盘）。</summary>
    public static void SetRoomScope(RunState runState, string scope) {
        if (CFCRacingMod.RunSave.Get(runState).roomScope == scope) {
            return;
        }
        CFCRacingMod.RunSave.Modify(runState, save => save.roomScope = scope);
    }

    /// <summary>
    /// 卡牌奖励用的作用域：取「进入本房间时」记录的那个，而不是调用时刻现算的计数器。
    ///
    /// 因为 ExtraRewards（转经轮、白星这类额外掉牌）的 CardReward 是在 killed 递增之前创建的，
    /// 而基础奖励是在之后创建的。如果各自现算作用域，同一房间内的多组奖励会落在不同 scope 上、
    /// 各自从 0 开始，两个额外奖励就会拿到完全相同的序号（重复发同一组牌）。
    /// </summary>
    public static string CardRewardScope(RaceRunSave save, RoomType roomType) {
        return string.IsNullOrEmpty(save.roomScope) ? Scope(save, roomType) : save.roomScope;
    }

    /// <summary>读取当前序号但不推进。</summary>
    public static int Peek(RunState runState, string purpose, string scope) {
        Dictionary<string, RaceOrdinal>? map = CFCRacingMod.RunSave.Get(runState).ordinals;
        if (map != null && map.TryGetValue(purpose, out RaceOrdinal? entry)
                       && entry != null && entry.scope == scope) {
            return entry.value;
        }
        return 0;
    }

    /// <summary>取走一个序号并推进（落盘，读档后不会归零）。作用域变化时自动从 0 重新开始。</summary>
    public static int Take(RunState runState, string purpose, string scope) {
        int value = 0;
        CFCRacingMod.RunSave.Modify(runState, save => {
            save.ordinals ??= [];
            if (!save.ordinals.TryGetValue(purpose, out RaceOrdinal? entry) || entry == null || entry.scope != scope) {
                save.ordinals[purpose] = entry = new RaceOrdinal {scope = scope, value = 0};
            }
            value = entry.value;
            entry.value = value + 1;
        });
        return value;
    }
}
