using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using HarmonyLib;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // Turns VR actions into DFU actions by adding them to InputManager's per-frame action list,
    // the same list keyboard bindings feed. Nothing is ever written to the DFU key bindings.
    // InputManager skips this while a window is open, which is when the menu action set is active.
    [HarmonyPatch(typeof(InputManager), "FindKeyboardActions")]
    public class VRGameplayActionsPatch
    {
        static readonly AccessTools.FieldRef<InputManager, List<Actions>> currentActionsRef =
            AccessTools.FieldRefAccess<InputManager, List<Actions>>("currentActions");

        // VR action -> DFU action, added every frame the VR action is held
        static readonly KeyValuePair<VRAction, Actions>[] heldActions =
        {
            new KeyValuePair<VRAction, Actions>(VRAction.Run, Actions.Run),
            new KeyValuePair<VRAction, Actions>(VRAction.Jump, Actions.Jump),
            new KeyValuePair<VRAction, Actions>(VRAction.Inventory, Actions.Inventory),
            new KeyValuePair<VRAction, Actions>(VRAction.CastSpell, Actions.CastSpell),
            new KeyValuePair<VRAction, Actions>(VRAction.RecastSpell, Actions.RecastSpell),
            new KeyValuePair<VRAction, Actions>(VRAction.UseMagicItem, Actions.UseMagicItem),
            new KeyValuePair<VRAction, Actions>(VRAction.Pause, Actions.Escape),
            new KeyValuePair<VRAction, Actions>(VRAction.TravelMap, Actions.TravelMap),
            new KeyValuePair<VRAction, Actions>(VRAction.AutoMap, Actions.AutoMap),
            new KeyValuePair<VRAction, Actions>(VRAction.Journal, Actions.LogBook),
            new KeyValuePair<VRAction, Actions>(VRAction.CharacterSheet, Actions.CharacterSheet),
            new KeyValuePair<VRAction, Actions>(VRAction.Rest, Actions.Rest),
            new KeyValuePair<VRAction, Actions>(VRAction.Transport, Actions.Transport),
            new KeyValuePair<VRAction, Actions>(VRAction.StealMode, Actions.StealMode),
            new KeyValuePair<VRAction, Actions>(VRAction.GrabMode, Actions.GrabMode),
            new KeyValuePair<VRAction, Actions>(VRAction.InfoMode, Actions.InfoMode),
            new KeyValuePair<VRAction, Actions>(VRAction.TalkMode, Actions.TalkMode),
            new KeyValuePair<VRAction, Actions>(VRAction.QuickSave, Actions.QuickSave),
            new KeyValuePair<VRAction, Actions>(VRAction.QuickLoad, Actions.QuickLoad),
        };

        [HarmonyPrefix]
        static void Prefix(InputManager __instance)
        {
            if (Var.climbingMotor == null)
                return;

            List<Actions> currentActions = currentActionsRef(__instance);

            bool noInventory = WeaponFit.BlocksInventory || SheathPlacer.BlocksInventory;   // B cancels adjusting the weapon fit
            foreach (KeyValuePair<VRAction, Actions> pair in heldActions)
                if (VRControls.Get(pair.Key) && !(noInventory && pair.Key == VRAction.Inventory))
                    currentActions.Add(pair.Value);

            // DFU toggles crouch on every frame the action is present, so only send the press
            if (VRControls.Down(VRAction.Crouch))
                currentActions.Add(Actions.Crouch);
            // Down through water or the air for as long as it's held, like Jump is up
            PlayerMotor motor = GameManager.Instance.PlayerMotor;
            if (motor != null && (motor.IsSwimming || motor.IsLevitating) && VRControls.Get(VRAction.Crouch))
                currentActions.Add(Actions.FloatDown);

            // The stick moves the player by itself (GroundedMovementPatch), but dungeons' traps, plates and switches that
            // go off as they're walked on or into want to see one of DFU's walking actions. Only its name is needed:
            // DFU's own push comes from its keys, not from this list. (Not MoveBackwards, which ends DFU's autorun.)
            if (VRControls.Move.sqrMagnitude > 0.01f)
                currentActions.Add(Actions.MoveForwards);

            if (VRControls.Down(VRAction.CycleInteractionMode) && GameManager.Instance.PlayerActivate != null)
                GameManager.Instance.PlayerActivate.NextInteractionMode();

            // Touching things with the hands activates them; a main-hand grip on nothing activates the view
            // centre on release (HandTouch)
            HandTouch.Tick(currentActions);

            // Body slots queue actions when grabbed (Slots.cs)
            if (Var.actionList.Count > 0)
            {
                currentActions.AddRange(Var.actionList);
                Var.actionList.Clear();
            }
        }
    }

    // DFU windows close on GetBackButtonUp (Escape). Feed the VR "Menu Back" action into it.
    [HarmonyPatch(typeof(InputManager), nameof(InputManager.GetBackButtonDown))]
    public class VRBackButtonDownPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref bool __result)
        {
            // B mustn't close the title menu's window hidden under the first-start welcome
            if (VRSettingsWindow.Welcoming) { __result = false; return; }
            if (SpellName.On) { __result = false; return; }
            __result |= VRControls.Down(VRAction.MenuBack);
        }
    }

    [HarmonyPatch(typeof(InputManager), nameof(InputManager.GetBackButtonUp))]
    public class VRBackButtonUpPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref bool __result)
        {
            __result |= VRControls.Up(VRAction.MenuBack);
            // While a spell is being named it ends that, and the window stays
            if (__result && SpellName.TakesBack()) __result = false;
        }
    }
}
