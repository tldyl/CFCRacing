using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;
using STS2RitsuLib;
using STS2RitsuLib.Utils.Persistence;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class NMainMenuPatch {
    [HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
    public static class PatchReady {
        public static void Postfix(NMainMenu __instance) {
            Log.Info("Framework initialized, loading race run history...");
            // 主菜单就绪时所有 mod 都已加载完毕，是探测 Seedline 的最佳时机。
            // 结果直接写日志：能区分「没装」「装了但加载失败/被禁用」「加载了但类型对不上」。
            Determinism.Refresh();
            SeedlineTrace.ReportStatus();
            SeedlineTrace.TryAttach(CFCRacingMod.Harmony);
            //ConfigSave.InitializeProfileScoped();
            BoundedRaceStatSave boundedRaceStatSave = CFCRacingMod.ConfigSave.Get<BoundedRaceStatSave>(CFCRacingMod.BoundedStatRunSaveKey);
            if (boundedRaceStatSave.boundedRuns != null) {
                using (RitsuLibFramework.BeginModDataRegistration("CFCRacingMod")) {
                    foreach (string runName in boundedRaceStatSave.boundedRuns) {
                        try {
                            Log.Info($"Registering {CFCRacingMod.RaceRunHistoryPrefix + runName}");
                            CFCRacingMod.ConfigSave.Register(
                                key: CFCRacingMod.RaceRunHistoryPrefix + runName,
                                fileName: $"history_stat_run_save_{runName}.json",
                                scope: SaveScope.Profile,
                                defaultFactory: () => new RaceStatSave(),
                                autoCreateIfMissing: true
                            );
                        } catch (InvalidOperationException _) {
                            
                        }
                    }
                }
            }
        }
    }
}
