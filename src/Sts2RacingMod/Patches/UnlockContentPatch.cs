using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

/// <summary>
/// 比赛用的「本局开放全部内容」（P4-12）。
///
/// 解锁进度不同 ⇒ 卡池/遗物池/药水池/章节/事件池不同 ⇒ 同一个种子在不同账号上生成不同结果。
/// 这是竞速里最大的「合法歪种」来源，也是 Seedline 那个「不歪种神器」的核心卖点。
///
/// 打开开关后：
///   * 开局大厅的 UnlockState 直接返回 all（保证地图/初始选项/Neow 在内容池层面就一致）；
///   * 开局后再对 Player / RunState 兜底赋一次 all（覆盖已在进行中的状态）。
/// 只影响本局，不写回存档解锁进度。
/// </summary>
public static class UnlockContentPatch {
    public static bool Enabled {
        get {
            try {
                return CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).unlockAllContent;
            } catch {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(StartRunLobby), "GetUnlockState")]
    public static class PatchGetUnlockState {
        public static void Postfix(StartRunLobby __instance, ref UnlockState __result) {
            if (!Enabled) {
                return;
            }
            // 多人 / 自定义模式不处理，避免影响别人的 lobby。
            if (__instance.NetService.Type != NetGameType.Singleplayer || __instance.IsCustom) {
                return;
            }
            __result = UnlockState.all;
        }
    }

    /// <summary>开局后兜底：把 Player / RunState 的解锁状态也置为 all。</summary>
    public static void Grant(RunState runState) {
        if (!Enabled) {
            return;
        }
        try {
            foreach (Player player in runState.Players) {
                AccessTools.Field(typeof(Player), "<UnlockState>k__BackingField").SetValue(player, UnlockState.all);
            }
            AccessTools.Property(typeof(RunState), "UnlockState")?.SetValue(runState, UnlockState.all);
        } catch (Exception e) {
            MegaCrit.Sts2.Core.Logging.Log.Warn($"[CFCRacingMod] 开放全部内容失败：{e.Message}");
        }
    }
}
