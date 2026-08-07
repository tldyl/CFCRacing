using Godot;
using Godot.Bridge;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Saves;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;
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
    
    public const string RunSaveKey = "RunSave";
    public const string SLSaveKey = "SLSave";
    public const string ConfigSaveKey = "ConfigSave";
    public const string BoundedStatRunSaveKey = "BoundedStatRunSave";
    public const string CurrentStatRunSaveKey = "CurrentStatRunSave";
    public const string RaceRunHistoryPrefix = "RaceRunHistory";
    
    public static void initialize() {
        Harmony harmony = new Harmony("CFCRacingMod");
        harmony.PatchAll();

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
        RitsuLibFramework.RegisterModSettings("CFCRacingMod", page => {
            page
                .WithTitle(ModSettingsText.Literal("猫粮杯竞速比赛专用mod"))
                .WithModDisplayName(ModSettingsText.Literal("猫粮杯竞速比赛专用mod"))
                .AddSection("general", section => {
                    section
                        .WithTitle(ModSettingsText.Literal("通用"))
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
        RitsuLibFramework.SubscribeLifecycle<ActEnteredEvent>(evt => {
            ConfigSave.Modify<RaceStatSave>(CurrentStatRunSaveKey, save => {
                save.outCombatTime += Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
                RaceSLSave slSave = SLSave.Get<RaceSLSave>(SLSaveKey);
                switch (evt.CurrentActIndex) {
                    case 1:
                        save.act1To2Time = slSave.lastSavedDeltaTick + Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
                        break;
                    case 2:
                        save.act2To3Time = slSave.lastSavedDeltaTick + Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
                        break;
                }
            });
            ConfigSave.Save(CurrentStatRunSaveKey);
            NGamePatch.PatchStartRun.outCombatTimestamp = Time.GetTicksUsec();
        });
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(evt => {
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
}
