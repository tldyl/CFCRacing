using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 房间内序号的持久化。
///
/// 原来这些序号是进程内静态字段（<c>cardRngIndex</c>），存档退出再进会归零，
/// 等于给了「读档把房间内奖励重排一遍」的口子。现在按「房间 key + purpose」记进 run save，
/// 同一个房间内读档不会重置。
///
/// 房间 key 用 (RoomType, ActIndex, TotalFloor) 而不是击杀计数：
/// 楼层在一局内唯一，天然是「第几个房间」，也不受「计数器在房间进入前后才递增」的时机影响。
/// 同一层最多同时存在一个事件房和一个事件内战斗房，RoomType 不同，互不干扰。
/// </summary>
public static class RoomOrdinals {
    /// <summary>保留最近几个房间的序号（房间栈最深是「事件 → 战斗」，留 4 层足够）。</summary>
    private const int RoomHistory = 4;

    public static string RoomKey(IRunState runState, RoomType roomType) {
        return $"{roomType}|{runState.CurrentActIndex}|{runState.TotalFloor}";
    }

    /// <summary>进入房间时登记序号作用域，并裁掉过旧的房间，避免存档无限膨胀。</summary>
    public static void OnRoomEnter(RunState runState, string roomKey) {
        // 已经在当前房间栈顶端就无需写盘（房间栈重建会重复调用 Enter）。
        List<string>? order = CFCRacingMod.RunSave.Get(runState).roomKeyOrder;
        if (order is {Count: > 0} && order[^1] == roomKey) {
            return;
        }
        CFCRacingMod.RunSave.Modify(runState, save => {
            save.roomKeyOrder ??= [];
            save.roomOrdinals ??= [];
            if (save.roomKeyOrder.Count == 0 || save.roomKeyOrder[^1] != roomKey) {
                save.roomKeyOrder.Add(roomKey);
            }
            while (save.roomKeyOrder.Count > RoomHistory) {
                string dropped = save.roomKeyOrder[0];
                save.roomKeyOrder.RemoveAt(0);
                save.roomOrdinals.Remove(dropped);
            }
        });
    }

    /// <summary>读取当前序号但不推进。</summary>
    public static int Peek(RunState runState, string purpose, string roomKey) {
        Dictionary<string, Dictionary<string, int>>? map = CFCRacingMod.RunSave.Get(runState).roomOrdinals;
        if (map != null && map.TryGetValue(roomKey, out Dictionary<string, int>? purposes)
                       && purposes.TryGetValue(purpose, out int value)) {
            return value;
        }
        return 0;
    }

    /// <summary>取走一个序号并推进（同时落盘，读档后不会归零）。</summary>
    public static int Take(RunState runState, string purpose, string roomKey) {
        int value = 0;
        CFCRacingMod.RunSave.Modify(runState, save => {
            save.roomOrdinals ??= [];
            if (!save.roomOrdinals.TryGetValue(roomKey, out Dictionary<string, int>? purposes)) {
                save.roomOrdinals[roomKey] = purposes = new Dictionary<string, int>(StringComparer.Ordinal);
            }
            purposes.TryGetValue(purpose, out value);
            purposes[purpose] = value + 1;
        });
        return value;
    }

    /// <summary>
    /// 战斗计数：每场战斗唯一（在战斗结束时递增，所以「战斗开始时」的值天然不重复）。
    /// 用于区分「同一层内的多场战斗」（例如事件里连续两场）。
    /// </summary>
    public static long CombatIndex(RaceRunSave save, RoomType roomType) {
        return roomType switch {
            RoomType.Elite => save.eliteKilled,
            RoomType.Boss => save.bossKilled,
            _ => save.monsterKilled
        };
    }
}
