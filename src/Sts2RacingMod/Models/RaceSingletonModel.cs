using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Nodes;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace Sts2RacingMod.Sts2RacingMod.Models;

[RegisterSingleton]
public class RaceSingletonModel : HookedSingletonModel {
    public RaceSingletonModel() : base(HookType.Run) {
    }

    public override async Task AfterActEntered() { //这个只有在首次进入新大层时会触发一次，sl后不再触发
        
    }

    public override async Task AfterCombatVictory(CombatRoom room) {
        IRunState runState = room.CombatState.RunState;
        if (runState.CurrentMapPoint.PointType == MegaCrit.Sts2.Core.Map.MapPointType.Boss) {
            if (runState.CurrentActIndex == 2) {
                if (runState.AscensionLevel != 10) {
                    TimerPatch.isRunning = false;
                } else if (Sts2RacingMod.RunSave.Get((RunState) runState).act3BossSlain) {
                    TimerPatch.isRunning = false;
                } else {
                    Sts2RacingMod.RunSave.Modify((RunState) runState, save => {
                        save.act3BossSlain = true;
                    });
                }
            } else {
                Sts2RacingMod.SLSave.Modify<RaceSLSave>(Sts2RacingMod.SLSaveKey, save => {
                    save.restCombatSL = 1;
                    save.restEventSL = 1;
                });
                Sts2RacingMod.SLSave.Save(Sts2RacingMod.SLSaveKey);
                NRun.Instance.GetNode<NSLIcon>("GlobalUi/SlIconsContainer/CombatSLIcon").model.InvokeCounterChanged();
                NRun.Instance.GetNode<NSLIcon>("GlobalUi/SlIconsContainer/NonCombatSLIcon").model.InvokeCounterChanged();
            }
        }
        
        Sts2RacingMod.SLSave.Modify<RaceSLSave>(Sts2RacingMod.SLSaveKey, save => {
            save.lastSavedDeltaTick += Time.GetTicksUsec() - TimerPatch.lastSavedUTicks;
        });
        TimerPatch.lastSavedUTicks = Time.GetTicksUsec();
        Sts2RacingMod.SLSave.Save(Sts2RacingMod.SLSaveKey);
    }
}
