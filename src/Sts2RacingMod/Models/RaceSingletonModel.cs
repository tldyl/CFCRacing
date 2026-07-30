using Godot;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Maps;
using Sts2RacingMod.Sts2RacingMod.Nodes;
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
        if (!CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).MassAuditionMode) {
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

    public override async Task AfterCombatVictory(CombatRoom room) {
        IRunState runState = room.CombatState.RunState;
        if (runState.CurrentMapPoint.PointType == MapPointType.Boss) {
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
            } else {
                CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
                    save.restCombatSL = 1;
                    save.restEventSL = 1;
                });
                CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
                NRun.Instance.GetNode<NSLIcon>("GlobalUi/SlIconsContainer/CombatSLIcon").model.InvokeCounterChanged();
                NRun.Instance.GetNode<NSLIcon>("GlobalUi/SlIconsContainer/NonCombatSLIcon").model.InvokeCounterChanged();
            }
        }
        
        CFCRacingMod.SLSave.Modify<RaceSLSave>(CFCRacingMod.SLSaveKey, save => {
            save.lastSavedDeltaTick += Time.GetTicksUsec() - TimerPatch.lastSavedUTicks;
        });
        TimerPatch.lastSavedUTicks = Time.GetTicksUsec();
        CFCRacingMod.SLSave.Save(CFCRacingMod.SLSaveKey);
    }
}
