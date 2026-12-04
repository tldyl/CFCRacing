using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod;

/// <summary>
/// 运行环境快照与校验（P4-11）。
///
/// 「同种子一致」只在环境一致时成立：游戏版本、已加载的内容 mod、解锁进度、难度、
/// 人数任何一项不同，内容池/概率就不同。开局把快照写进存档，读档时比对并告警。
/// </summary>
public static class EnvironmentSnapshot {
    private static string? cachedGameBuild;

    /// <summary>游戏程序集 SHA256（与 Seedline 的判定口径一致），只算一次。</summary>
    public static string GameBuild {
        get {
            if (cachedGameBuild != null) {
                return cachedGameBuild;
            }
            try {
                using FileStream stream = File.OpenRead(typeof(RunManager).Assembly.Location);
                cachedGameBuild = Convert.ToHexString(SHA256.HashData(stream));
            } catch (Exception e) {
                Log.Warn($"[CFCRacingMod] 读取游戏程序集哈希失败：{e.Message}");
                cachedGameBuild = "unknown";
            }
            return cachedGameBuild;
        }
    }

    public static string ModVersion {
        get {
            Version? version = typeof(CFCRacingMod).Assembly.GetName().Version;
            return version?.ToString() ?? "unknown";
        }
    }

    /// <summary>当前环境快照。</summary>
    public static RaceEnvironment Capture(RunState runState) {
        List<string> mods = [];
        try {
            mods = ModManager.Mods
                .Where(m => m.state == ModLoadState.Loaded)
                .Select(m => m.manifest?.id ?? m.GetType().Name)
                .Where(id => !string.IsNullOrEmpty(id))
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 读取 mod 列表失败：{e.Message}");
        }

        string unlocks = "unknown";
        try {
            UnlockState state = runState.Players.Count > 0 ? runState.Players[0].UnlockState : UnlockState.none;
            unlocks = $"cards={state.Cards.Count()} relics={state.Relics.Count()} potions={state.Potions.Count()} epochs={state.EpochUnlockCount()}";
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 读取解锁状态失败：{e.Message}");
        }

        return new RaceEnvironment {
            gameBuild = GameBuild,
            modVersion = ModVersion,
            mods = mods,
            ascensionLevel = runState.AscensionLevel,
            customGame = runState.IsCustomGame,
            gameMode = runState.GameMode.ToString(),
            playerCount = runState.Players.Count,
            unlocks = unlocks,
            normalizeFpsTiming = CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).normalizeFpsTiming
        };
    }

    /// <summary>把开局环境写进存档。失败不影响开局。</summary>
    public static void Store(RunState runState) {
        try {
            RaceEnvironment environment = Capture(runState);
            CFCRacingMod.RunSave.Modify(runState, save => save.environment = environment);
            Log.Info($"[CFCRacingMod] 环境快照：build={environment.gameBuild[..Math.Min(12, environment.gameBuild.Length)]} " +
                     $"mod={environment.modVersion} mods=[{string.Join(",", environment.mods)}] " +
                     $"asc={environment.ascensionLevel} {environment.unlocks}");
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 环境快照写入失败：{e.Message}");
        }
    }

    /// <summary>读档时比对当前环境与开局记录，不一致就告警。</summary>
    public static void VerifyOnLoad(RunState runState) {
        try {
            RaceEnvironment? recorded = CFCRacingMod.RunSave.Get(runState).environment;
            if (recorded == null || string.IsNullOrEmpty(recorded.gameBuild)) {
                return;
            }
            RaceEnvironment current = Capture(runState);
            List<string> diffs = [];
            if (recorded.gameBuild != current.gameBuild) {
                diffs.Add($"gameBuild {Short(recorded.gameBuild)} -> {Short(current.gameBuild)}");
            }
            if (recorded.modVersion != current.modVersion) {
                diffs.Add($"modVersion {recorded.modVersion} -> {current.modVersion}");
            }
            if (!recorded.mods.SequenceEqual(current.mods)) {
                diffs.Add($"mods [{string.Join(",", recorded.mods)}] -> [{string.Join(",", current.mods)}]");
            }
            if (recorded.ascensionLevel != current.ascensionLevel) {
                diffs.Add($"ascension {recorded.ascensionLevel} -> {current.ascensionLevel}");
            }
            if (recorded.customGame != current.customGame || recorded.gameMode != current.gameMode) {
                diffs.Add($"mode {recorded.gameMode}/custom={recorded.customGame} -> {current.gameMode}/custom={current.customGame}");
            }
            if (recorded.unlocks != current.unlocks) {
                diffs.Add($"unlocks {recorded.unlocks} -> {current.unlocks}");
            }
            if (recorded.normalizeFpsTiming.HasValue && recorded.normalizeFpsTiming != current.normalizeFpsTiming) {
                diffs.Add($"normalizeFpsTiming {recorded.normalizeFpsTiming} -> {current.normalizeFpsTiming}");
            }
            if (diffs.Count > 0) {
                Log.Error("[CFCRacingMod] 运行环境与开局时不一致，本局随机结果不能直接与对手比较：" + string.Join("; ", diffs));
            } else {
                Log.Info("[CFCRacingMod] 运行环境与开局时一致。");
            }
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 环境校验失败：{e.Message}");
        }
    }

    private static string Short(string value) => value.Length <= 12 ? value : value[..12];
}
