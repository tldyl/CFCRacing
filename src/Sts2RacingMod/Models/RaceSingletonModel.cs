using Godot;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Maps;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;
using System.Runtime.CompilerServices;

namespace Sts2RacingMod.Sts2RacingMod.Models;

[RegisterSingleton]
public class RaceSingletonModel : HookedSingletonModel {
    public RaceSingletonModel() : base(HookType.Run) {
    }

    public override ActMap ModifyGeneratedMap(IRunState runState, ActMap map, int actIndex) {
        if (!CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).MassAuditionMode || runState.Players.Any(player => player.Relics.Any(r => r is GoldenCompass)) && actIndex == 1) {
            return map;
        }
        int seed = (int) runState.Rng.Seed;
        DefaultInterpolatedStringHandler interpolatedStringHandler = new DefaultInterpolatedStringHandler(8, 1);
        interpolatedStringHandler.AppendLiteral("act_");
        interpolatedStringHandler.AppendFormatted(runState.CurrentActIndex + 1);
        interpolatedStringHandler.AppendLiteral("_map");
        string stringAndClear = interpolatedStringHandler.ToStringAndClear();
        return new UncertainFutureActMap(new Rng((uint) seed, stringAndClear));
    }
    
    public override async Task AfterActEntered() { //这个只有在首次进入新大层时会触发一次，sl后不再触发
        
    }

    public override async Task BeforeCombatStart() {
        CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
            save.outCombatTime += Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
        });
        NGamePatch.PatchStartRun.outCombatTimestamp = Time.GetTicksUsec();
    }
    
    public override async Task AfterCombatVictory(CombatRoom room) {
        IRunState runState = room.CombatState.RunState;
        if (runState.CurrentMapPoint.PointType == MapPointType.Boss) {
            RaceSLSave slSave = CFCRacingMod.SLSave.Get<RaceSLSave>(CFCRacingMod.SLSaveKey);
            if (runState.CurrentActIndex == 0) {
                CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
                    save.act1To2Time = slSave.lastSavedDeltaTick + Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
                });
            } else if (runState.CurrentActIndex == 1) {
                CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
                    save.act2To3Time = slSave.lastSavedDeltaTick + Time.GetTicksUsec() - NGamePatch.PatchStartRun.outCombatTimestamp;
                });
            }
            if (runState.CurrentActIndex == 2) {
                if (runState.AscensionLevel != 10) {
                    TimerPatch.isRunning = false;
                } else if (CFCRacingMod.RunSave.Get((RunState) runState).act3BossSlain) {
                    TimerPatch.isRunning = false;
                } else {
                    CFCRacingMod.RunSave.Modify((RunState) runState, save => {
                        save.act3BossSlain = true;
                    });
                }
            }
        }
        
        CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
            save.lastSavedDeltaTick += Time.GetTicksUsec() - TimerPatch.lastSavedUTicks;
        });
        TimerPatch.lastSavedUTicks = Time.GetTicksUsec();
        CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
        
        CFCRacingMod.ConfigSave.Save(CFCRacingMod.CurrentStatRunSaveKey);
        NGamePatch.PatchStartRun.outCombatTimestamp = Time.GetTicksUsec();
    }
}
