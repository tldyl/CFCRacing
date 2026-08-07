using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.sts2.Core.Nodes.TopBar;
using MegaCrit.Sts2.Core.Nodes.TopBar;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using System.Text;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class TimerPatch {
    public static float runTime = 0.0F;
    public static bool isRunning = true;
    public static ulong lastSavedUTicks;

    [HarmonyPatch(typeof(RunManager), "InitializeNewRun")]
    public static class Patch0 {
        public static void Postfix() {
            CFCRacingMod.RunSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                save.lastEnterTime = 0.0f;
                
                save.act3BossSlain = false;
            });
            CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
                save.lastSavedDeltaTick = 0;
            });
            CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
            lastSavedUTicks = Time.GetTicksUsec();
            runTime = 0;
            isRunning = true;
        }
    }

    [HarmonyPatch(typeof(RunManager), "InitializeSavedRun")]
    public static class Patch1 {
        public static void Postfix() {
            RaceSLSave slSave = CFCRacingMod.SLSave.Get<RaceSLSave>(CFCRacingMod.SLSaveKey);
            runTime = slSave.lastSavedDeltaTick / 1000000.0f;
            lastSavedUTicks = Time.GetTicksUsec();
            NGamePatch.PatchStartRun.outCombatTimestamp = lastSavedUTicks;
            Log.Info("Load saved run. lastSavedUTicks=" + lastSavedUTicks);
            isRunning = true;
        }
    }

    [HarmonyPatch(typeof(NRun), "_Process")]
    public static class Patch2 {
        public static void Postfix(NRun __instance, float delta) {
            if (isRunning) {
                RaceSLSave slSave = CFCRacingMod.SLSave.Get<RaceSLSave>(CFCRacingMod.SLSaveKey);
                runTime = (slSave.lastSavedDeltaTick + Time.GetTicksUsec() - lastSavedUTicks) / 1000000.0f;
            }
            NRunTimer timer = __instance.GlobalUi.TopBar.Timer;

            var field = AccessTools.Field(typeof(NRunTimer), "_timerLabel");
            MegaLabel label = (MegaLabel)field.GetValue(timer);
            label.SetTextAutoSize(Decode(runTime));

            timer.Show();
        }
    }

    [HarmonyPatch(typeof(RunManager), "EnterMapPointInternal")]
    public static class Patch5 {
        public static void Prefix(RunManager __instance) {
            CFCRacingMod.RunSave.Modify(RunManager.Instance.DebugOnlyGetState(), save => {
                save.lastEnterTime = runTime;
                Log.Info("EnterMapPointInternal. lastEnterTime=" + save.lastEnterTime);
            });
            CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
                save.lastSavedDeltaTick += Time.GetTicksUsec() - lastSavedUTicks;
            });
            lastSavedUTicks = Time.GetTicksUsec();
            CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
            CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
                save.outCombatTime += Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
            });
            CFCRacingMod.ConfigSave.Save(CFCRacingMod.CurrentStatRunSaveKey);
            NGamePatch.PatchStartRun.outCombatTimestamp = Time.GetTicksUsec();
        }
    }

    [HarmonyPatch(typeof(NRunTimer), "OnTimerTimeout")]
    public static class Patch9 {
        public static bool Prefix(RunManager __instance) {
            return false;
        }
    }

    [HarmonyPatch(typeof(NGameOverScreen), "InitializeBannerAndQuote")]
    public static class Patch7 {
        public static void Postfix(NGameOverScreen __instance) {
            var field = AccessTools.Field(typeof(NGameOverScreen), "_deathQuote");
            MegaRichTextLabel quote = (MegaRichTextLabel)field.GetValue(__instance);
            var field2 = AccessTools.Field(typeof(NTopBarFloorIcon), "_runState");
            IRunState state = (IRunState)field2.GetValue(NRun.Instance.GlobalUi.TopBar.FloorIcon);
            quote.Text = "进入第 " + state.TotalFloor + " 层时间：" + Decode(CFCRacingMod.RunSave.Get(RunManager.Instance.DebugOnlyGetState()).lastEnterTime);
            isRunning = false;
        }
    }

    public static string Decode(float num) {
        StringBuilder sb = new StringBuilder();
        sb.Append((int)(num / 60));
        sb.Append(':');
        num -= (int)(num / 60) * 60;
        sb.Append((int)(num / 10));
        num -= (int)(num / 10) * 10;
        sb.Append((int)num);
        sb.Append('.');
        num -= (int)num;
        num *= 10;
        sb.Append((int)num);
        num -= (int)num;
        num *= 10;
        sb.Append((int)num);
        num -= (int)num;
        num *= 10;
        sb.Append((int)num);
        return sb.ToString();
    }
}
