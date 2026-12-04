using Godot;
using Godot.Bridge;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Patches.Timing;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.RunData;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils.Persistence;

namespace Sts2RacingMod.Sts2RacingMod;

[ModInitializer(nameof(initialize))]
public class CFCRacingMod {
    public static RunSavedData<RaceRunSave> RunSave;
    public static ModDataStore SLSave;
    public static ModDataStore ConfigSave;
    
    /// <summary>
    /// 未能成功挂载的 Harmony 补丁（类型全名）。非空表示本局 RNG 一致性无保障，会写入存档并在日志中告警。
    /// </summary>
    public static readonly List<string> FailedPatches = [];

    /// <summary>本 mod 的 Harmony 实例，供运行期补挂（例如 Seedline 观测）使用。</summary>
    public static Harmony Harmony { get; private set; } = null!;
    
    public const string RunSaveKey = "RunSave";
    public const string SLSaveKey = "SLSave";
    public const string ConfigSaveKey = "ConfigSave";
    public const string BoundedStatRunSaveKey = "BoundedStatRunSave";
    public const string CurrentStatRunSaveKey = "CurrentStatRunSave";
    public const string RaceRunHistoryPrefix = "RaceRunHistory";
    /// <summary>随机轨迹文件的 key / 文件名前缀（按局 StartTime 区分）。</summary>
    public const string TraceSavePrefix = "RaceTrace";

    /// <summary>遗物稀有度序列每次补充的项数。</summary>
    public const int RelicRarityBatchSize = 400;
    
    public static void initialize() {
        Harmony = new Harmony("CFCRacingMod");
        Harmony harmony = Harmony;
        // 逐个补丁类挂载：单个补丁因游戏版本漂移解析失败时，不让整个 mod 起不来。
        // 失败项会记录到 FailedPatches，并在开局写入存档 + 日志告警（绝不静默降级）。
        Type[] patchTypes = typeof(CFCRacingMod).Assembly.GetTypes()
            .Where(type => type.IsDefined(typeof(HarmonyPatch), false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        foreach (Type patchType in patchTypes) {
            try {
                harmony.CreateClassProcessor(patchType).Patch();
            } catch (Exception e) {
                FailedPatches.Add(patchType.FullName ?? patchType.Name);
                Log.Error($"[CFCRacingMod] 补丁挂载失败 {patchType.FullName}: {e.Message}");
            }
        }
        // 随机控制归属：装了 Seedline 时强制交给它，本 mod 的 RNG 补丁全部短路。
        // 现在先判定一次；Seedline 可能比本 mod 晚加载，开新局时会再判定一次。
        Determinism.Refresh();
        SeedlineTrace.TryAttach(harmony);

        ScriptManagerBridge.LookupScriptsInAssembly(typeof(CFCRacingMod).Assembly);

        using (RitsuLibFramework.BeginModDataRegistration("CFCRacingMod")) {
            RunSavedDataStore store = RitsuLibFramework.GetRunSavedDataStore("CFCRacingMod");

            RunSave = store.Register(
                key: RunSaveKey,
                defaultFactory: () => new RaceRunSave(),
                options: new RunSavedDataOptions {
                    WritePolicy = RunSavedDataWritePolicy.WhenSet,
                    SyncLobbyOnChange = true // 允许在大厅修改时同步给队友
                }
            );
            SLSave = RitsuLibFramework.GetDataStore("CFCRacingMod");
            SLSave.Register(
                key: SLSaveKey,
                fileName: "race_mod_sl_save.json",
                scope: SaveScope.Profile,
                defaultFactory: () => new RaceSLSave(),
                autoCreateIfMissing: true
            );
            ConfigSave = RitsuLibFramework.GetDataStore("CFCRacingMod");
            ConfigSave.Register(
                key: ConfigSaveKey,
                fileName: "race_mod_config_save.json",
                scope: SaveScope.Global,
                defaultFactory: () => new RaceConfigSave(),
                autoCreateIfMissing: true
            );
            ConfigSave.Register(
                key: BoundedStatRunSaveKey,
                fileName: "bounded_stat_run_save.json",
                scope: SaveScope.Profile,
                defaultFactory: () => new BoundedRaceStatSave(),
                autoCreateIfMissing: true
            );
            ConfigSave.Register(
                key: CurrentStatRunSaveKey,
                fileName: "current_stat_run_save.json",
                scope: SaveScope.Profile,
                defaultFactory: () => new RaceStatSave(),
                autoCreateIfMissing: true
            );
        }
        TimingPatches.InstallAll();
        if (FailedPatches.Count > 0) {
            Log.Error($"[CFCRacingMod] 有 {FailedPatches.Count} 个补丁未生效：" + string.Join(", ", FailedPatches));
        } else {
            Log.Info($"[CFCRacingMod] {patchTypes.Length} 个常规补丁类及 5 个时序功能全部挂载成功。FailedPatches=0");
        }
        RitsuLibFramework.RegisterModSettings("CFCRacingMod", page => {
            page
                .WithTitle(ModSettingsText.Literal("猫粮杯竞速比赛专用mod"))
                .WithModDisplayName(ModSettingsText.Literal("猫粮杯竞速比赛专用mod"))
                .AddSection("general", section => {
                    section
                        .WithTitle(ModSettingsText.Literal("通用"))
                        .AddToggle(
                            "normalize_fps_timing",
                            ModSettingsText.Literal("统一战斗时序"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod", ConfigSaveKey, SaveScope.Global,
                                s => s.normalizeFpsTiming,
                                (s, value) => s.normalizeFpsTiming = value),
                            ModSettingsText.Literal("默认开启，减少帧率对战斗等待和抽牌节奏的影响。关闭后新操作使用原版时序，已开始的操作正常收尾。"))
                        .AddToggle(
                            "mass_audition_mode",
                            ModSettingsText.Literal("海选模式"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod",
                                ConfigSaveKey,
                                SaveScope.Global,
                                s => s.MassAuditionMode,
                                (s, value) => s.MassAuditionMode = value),
                            ModSettingsText.Literal("如启用，地图上将只有一条道路。")
                            )
                        .AddToggle(
                            "enable_rng_trace",
                            ModSettingsText.Literal("记录随机轨迹"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod",
                                ConfigSaveKey,
                                SaveScope.Global,
                                s => s.enableRngTrace,
                                (s, value) => s.enableRngTrace = value),
                            ModSettingsText.Literal("每局把关键随机派生点写入 race_trace_<开局时间>.json，赛后可直接比对两名选手在哪一点分叉。")
                            )
                        .AddToggle(
                            "unlock_all_content",
                            ModSettingsText.Literal("本局开放全部内容"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod",
                                ConfigSaveKey,
                                SaveScope.Global,
                                s => s.unlockAllContent,
                                (s, value) => s.unlockAllContent = value),
                            ModSettingsText.Literal("比赛建议开启。解锁进度不同会让内容池不同，同一个种子在不同账号上会生成不同结果。只影响本局，不改存档解锁进度；多人/自定义模式不生效。")
                            )
                        .AddToggle(
                            "deterministic_relics",
                            ModSettingsText.Literal("遗物按来源分袋"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod",
                                ConfigSaveKey,
                                SaveScope.Global,
                                s => s.deterministicRelics,
                                (s, value) => s.deterministicRelics = value),
                            ModSettingsText.Literal("开启后遗物的稀有度与身份按「战斗奖励/宝箱/商店/事件」分别排队，不同路线的第 N 个宝箱会拿到同一件。关闭则退回原版遗物袋。")
                            )
                        .AddToggle(
                            "delegate_determinism",
                            ModSettingsText.Literal("随机控制交给 Seedline"),
                            new ModSettingsValueBinding<RaceConfigSave, bool>(
                                "CFCRacingMod",
                                ConfigSaveKey,
                                SaveScope.Global,
                                s => s.delegateDeterminismToSeedline,
                                (s, value) => s.delegateDeterminismToSeedline = value),
                            ModSettingsText.Literal("检测到 Seedline 时自动生效（两套重播种不能同时介入）。届时本 mod 只保留赛事侧与随机轨迹观测，随机数一致性由 Seedline 负责。")
                            )
                        .AddButton(
                            "sync_confirm_and_end_turn_hotkey",
                            ModSettingsText.Literal("同步快捷键"),
                            ModSettingsText.Literal("同步快捷键"),
                            host => {
                                SaveManager.Instance.SettingsSave.KeyboardMapping[MegaInput.confirm] = SaveManager.Instance.SettingsSave.KeyboardMapping[MegaInput.endTurn];
                                SaveManager.Instance.SaveSettings();
                                NInputManager.Instance.EmitSignal(NInputManager.SignalName.InputRebound);
                                Dictionary<StringName, Key> _mKbInputMap = (Dictionary<StringName, Key>) AccessTools.Field(typeof(NInputManager), "_mKbInputMap").GetValue(NInputManager.Instance);
                                _mKbInputMap[MegaInput.confirm] = _mKbInputMap[MegaInput.endTurn];
                            },
                            ModSettingsButtonTone.Normal,
                            ModSettingsText.Literal("点击后，确认选牌按钮的快捷键将设置为和结束回合按钮的快捷键相同。")
                        );
                });
        });
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(evt => {
            Log.Info("Run started, filling relic rarity list...");
            // Seedline 可能在本 mod 之后加载，开新局时再判定一次随机控制归属并补挂观测。
            Determinism.Refresh();
            SeedlineTrace.ResetCounters();
            SeedlineTrace.TryAttach(harmony);
            // RunStartedEvent 上拿不到 SerializableRun.StartTime，用当前时间做本局轨迹的唯一 key。
            string traceKey = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            using (RitsuLibFramework.BeginModDataRegistration("CFCRacingMod")) {
                ConfigSave.Register(
                    key: TraceSavePrefix + traceKey,
                    fileName: $"race_trace_{traceKey}.json",
                    scope: SaveScope.Profile,
                    defaultFactory: () => new RaceTraceSave(),
                    autoCreateIfMissing: true
                );
            }
            RaceTrace.Writer = (key, snapshot) => {
                string storeKey = TraceSavePrefix + key;
                ConfigSave.Modify<RaceTraceSave>(storeKey, save => {
                    save.seed = snapshot.seed;
                    save.startTime = snapshot.startTime;
                    save.truncated = snapshot.truncated;
                    save.build = $"{EnvironmentSnapshot.GameBuild}/{EnvironmentSnapshot.ModVersion}";
                    save.entries = snapshot.entries;
                });
                ConfigSave.Save(storeKey);
            };
            RaceTrace.Begin(traceKey, evt.RunState.Rng.StringSeed,
                ConfigSave.Get<RaceConfigSave>(ConfigSaveKey).enableRngTrace);
            // 先开放内容再拍环境快照，这样快照里的解锁摘要反映的是「本局实际可用内容」。
            UnlockContentPatch.Grant(evt.RunState);
            // 初始遗物要记成「已取走」，否则遗物袋还会把它们抽出来。
            RelicSupply.Initialize(evt.RunState);
            EnvironmentSnapshot.Store(evt.RunState);
            RunSave.Modify(evt.RunState, save => {
                save.failedPatches = [..FailedPatches];
                EnsureRelicRarityList(evt.RunState, save);
            });
            Log.Info("Filled relic rarity list.");
        });
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(evt => {
            // 收局先把随机轨迹落到 profile 文件，再做统计归档。
            RaceTrace.Flush();
            Log.Info($"[CFCRacingMod] 随机轨迹已写入 race_trace_{RaceTrace.CurrentKey}.json");
            RaceStatSave currentRunStatSave = ConfigSave.Get<RaceStatSave>(CurrentStatRunSaveKey);
            using (RitsuLibFramework.BeginModDataRegistration("CFCRacingMod")) {
                ConfigSave.Register(
                    key: RaceRunHistoryPrefix + evt.Run.StartTime,
                    fileName: $"history_stat_run_save_{evt.Run.StartTime}.json",
                    scope: SaveScope.Profile,
                    defaultFactory: () => new RaceStatSave(),
                    autoCreateIfMissing: true
                );
            }
            ConfigSave.Modify<RaceStatSave>(RaceRunHistoryPrefix + evt.Run.StartTime, save => {
                save.act1To2Time = currentRunStatSave.act1To2Time;
                save.act2To3Time = currentRunStatSave.act2To3Time;
                save.outCombatTime = currentRunStatSave.outCombatTime;
                save.inCombatTime = currentRunStatSave.inCombatTime;
                save.cardsPlayed = currentRunStatSave.cardsPlayed;
            });
            ConfigSave.Save(RaceRunHistoryPrefix + evt.Run.StartTime);
            ConfigSave.Modify<BoundedRaceStatSave>(BoundedStatRunSaveKey, save => {
                save.boundedRuns ??= [];
                save.boundedRuns = [..save.boundedRuns, evt.Run.StartTime.ToString()];
            });
            ConfigSave.Save(BoundedStatRunSaveKey);
        });
    }

    /// <summary>
    /// 保证遗物稀有度序列至少还有 <see cref="RelicRarityBatchSize"/> 项，不足时按批次确定性续生成。
    ///
    /// 序列本身只由 (run seed, batch) 决定，与计数器/操作顺序无关，所以「第 N 次 RollRarity 得到什么」
    /// 对同种子的两名选手完全一致。以前只在开局填 400 项且没有补充，第 401 次 RollRarity 会直接
    /// IndexOutOfRange 崩掉（长局 + Courier + 多宝箱的极端情况能踩到）。
    /// </summary>
    public static void EnsureRelicRarityList(IRunState runState, RaceRunSave save) {
        save.relicRarityList ??= [];
        // 只有真正耗尽才补一批。以前写的是「不足 400 就补到 400」，导致每消费 1 项就补 1 项，
        // 批次序号虚增（轨迹里会看到一连串无意义的 relic.rarity 记录）。
        if (save.relicRarityList.Count > 0) {
            return;
        }
        Rng rng = RngSeeds.New(runState.Rng.Seed, "relic.rarity", null, save.relicRarityBatch);
        while (save.relicRarityList.Count < RelicRarityBatchSize) {
            float num = rng.NextFloat();
            save.relicRarityList.Add(num < 0.5f ? RelicRarity.Common : num < 0.83f ? RelicRarity.Uncommon : RelicRarity.Rare);
        }
        save.relicRarityBatch++;
    }
}
