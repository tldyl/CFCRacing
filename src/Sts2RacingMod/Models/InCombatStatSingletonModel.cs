using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace Sts2RacingMod.Sts2RacingMod.Models;

[RegisterSingleton]
public class InCombatStatSingletonModel : HookedSingletonModel {
    public InCombatStatSingletonModel() : base(HookType.Combat) {
        
    }

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState) {
        if (side != CombatSide.Player) {
            return;
        }
        NGamePatch.PatchStartRun.inCombatTimestamp = Time.GetTicksUsec();
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay) {
        if (cardPlay.Player != LocalContext.GetMe(cardPlay.Player.RunState)) {
            return;
        }
        CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
            save.cardsPlayed++;
        });
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants) {
        if (side != CombatSide.Player) {
            return;
        }
        CFCRacingMod.ConfigSave.Modify<RaceStatSave>(CFCRacingMod.CurrentStatRunSaveKey, save => {
            save.inCombatTime += Time.GetTicksUsec() - NGamePatch.PatchStartRun.inCombatTimestamp;
        });
    }
}
