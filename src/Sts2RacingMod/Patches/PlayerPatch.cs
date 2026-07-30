using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Models;
using Sts2RacingMod.Sts2RacingMod.Nodes;
using Sts2RacingMod.Sts2RacingMod.Saves;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class PlayerPatch {
    [HarmonyPatch(typeof(NRun), "Create")]
    public static class PatchCreate {
        public static void Postfix(RunState state, NRun __result) {
            if (!__result.HasNode("GlobalUi/SlIconsContainer")) {
                HFlowContainer container = new HFlowContainer();
                container.Name = "SlIconsContainer";
                container.Size = new Vector2(128, 64);
                container.Position = new Vector2(12, 156);
                container.AddThemeConstantOverride("h_separation", 0);
                container.AddThemeConstantOverride("v_separation", 0);
                __result.GetNode("GlobalUi").AddChildSafely(container);

                PackedScene slIconsScene = PreloadManager.Cache.GetScene("res://Sts2RacingMod/scenes/sl_icons.tscn");
                NSLIcon combatSlIcon = getIcon(slIconsScene, "res://Sts2RacingMod/images/combatSLChecker.png", "CombatSLIcon");
                combatSlIcon.isCombatSl = true;
                NSLIcon nonCombatIcon = getIcon(slIconsScene, "res://Sts2RacingMod/images/nonCombatSLChecker.png", "NonCombatSLIcon");
                
                container.AddChildSafely(combatSlIcon);
                container.AddChildSafely(nonCombatIcon);
                
                combatSlIcon.ReassignModel(new SLIconModel(), () => {
                    combatSlIcon.GetNode<Label>("Icon/Label").Text = Math.Max(Sts2RacingMod.SLSave.Get<RaceSLSave>(Sts2RacingMod.SLSaveKey).restCombatSL, 0).ToString();
                });
                nonCombatIcon.ReassignModel(new SLIconModel(), () => {
                    nonCombatIcon.GetNode<Label>("Icon/Label").Text = Math.Max(Sts2RacingMod.SLSave.Get<RaceSLSave>(Sts2RacingMod.SLSaveKey).restEventSL, 0).ToString();
                });
                combatSlIcon.model.InvokeCounterChanged();
                nonCombatIcon.model.InvokeCounterChanged();
            }
        }

        private static NSLIcon getIcon(PackedScene slIconsScene, string iconPath, string iconName) {
            NSLIcon ret = slIconsScene.Instantiate<NSLIcon>();
            ret.Name = iconName;
            TextureRect icon = ret.GetNode<TextureRect>("Icon");
            icon.Texture = PreloadManager.Cache.GetTexture2D(iconPath);

            return ret;
        }
    }
}
