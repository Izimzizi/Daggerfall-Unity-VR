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
            if (ControllerPatch.isChanging || Var.climbingMotor == null)
                return;

            List<Actions> currentActions = currentActionsRef(__instance);

            bool noInventory = WeaponFit.BlocksInventory;   // B cancels adjusting the weapon fit
            foreach (KeyValuePair<VRAction, Actions> pair in heldActions)
                if (VRControls.Get(pair.Key) && !(noInventory && pair.Key == VRAction.Inventory))
                    currentActions.Add(pair.Value);

            // DFU toggles crouch on every frame the action is present, so only send the press
            if (VRControls.Down(VRAction.Crouch))
                currentActions.Add(Actions.Crouch);

            if (VRControls.Down(VRAction.CycleInteractionMode) && GameManager.Instance.PlayerActivate != null)
                GameManager.Instance.PlayerActivate.NextInteractionMode();

            bool climbing = Var.climbingMotor.IsClimbing;
            // Adjusting the weapon fit and the VR settings window use grip
            bool grip = VRControls.Grip(VRControls.Dominant) && !WeaponFit.Adjusting && !VRSettingsWindow.Blocking;
            if (climbing)
            {
                // While climbing, the turn stick moves along the wall and grip jumps off
                UnityEngine.Vector2 stick = VRControls.Turn;
                if (stick.y >= 0.5f) currentActions.Add(Actions.MoveForwards);
                else if (stick.y <= -0.5f) currentActions.Add(Actions.MoveBackwards);
                if (stick.x >= 0.5f) currentActions.Add(Actions.MoveRight);
                else if (stick.x <= -0.5f) currentActions.Add(Actions.MoveLeft);
                if (grip) currentActions.Add(Actions.Jump);
            }
            else if (grip)
            {
                currentActions.Add(Actions.ActivateCenterObject);
            }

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
        }
    }
}
