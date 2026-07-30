using Godot.Bridge;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.RunData;
using STS2RitsuLib.Utils.Persistence;

namespace Sts2RacingMod.Sts2RacingMod;

[ModInitializer(nameof(initialize))]
public class Sts2RacingMod {
    public static RunSavedData<RaceRunSave> RunSave;
    public static ModDataStore SLSave;
    
    public const string RunSaveKey = "RunSave";
    public const string SLSaveKey = "SLSave";
    
    public static void initialize() {
        Harmony harmony = new Harmony("Sts2RacingMod");
        harmony.PatchAll();

        ScriptManagerBridge.LookupScriptsInAssembly(typeof(Sts2RacingMod).Assembly);

        using (RitsuLibFramework.BeginModDataRegistration("Sts2RacingMod")) {
            RunSavedDataStore store = RitsuLibFramework.GetRunSavedDataStore("Sts2RacingMod");

            RunSave = store.Register(
                key: RunSaveKey,
                defaultFactory: () => new RaceRunSave(),
                options: new RunSavedDataOptions {
                    WritePolicy = RunSavedDataWritePolicy.WhenSet,
                    SyncLobbyOnChange = true // 允许在大厅修改时同步给队友
                }
            );
            SLSave = RitsuLibFramework.GetDataStore("Sts2RacingMod");
            SLSave.Register(
                key: SLSaveKey,
                fileName: "race_mod_sl_save.json",
                scope: SaveScope.Profile,
                defaultFactory: () => new RaceSLSave(),
                autoCreateIfMissing: true
            );
        }
    }
}
