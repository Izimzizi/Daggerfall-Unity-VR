using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Feeds the VR pointer into DFU's own input layer (no OS mouse involved).

    [HarmonyPatch(typeof(DaggerfallUI), "Awake")]
    public class VRUITrackInstancePatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallUI __instance)
        {
            VRUIInput.TrackedUI = __instance;
        }
    }

    // DFU copies DaggerfallUI.CustomMousePosition into the top window's panel each Update,
    // and every BaseScreenComponent then uses it instead of the real mouse.
    [HarmonyPatch(typeof(DaggerfallUI), "Update")]
    public class VRUICursorPatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallUI __instance)
        {
            VRUIInput.Poll();
            // While a touch drag scrolls (or coasts), the cursor stays where it started so the wheel ticks reach that list
            __instance.CustomMousePosition = VRUIInput.Active || VRUIInput.Scrolling ? VRUIInput.Cursor :
                VRUIInput.IsUIOpen() && !VRUIInput.MouseUsed ? VRUIInput.Nowhere : (Vector2?)null;
        }
    }

    // All DFU UI clicks and drags go through these three InputManager methods.
    // Postfixes OR the VR state in, so a real mouse keeps working for desktop debugging.
    [HarmonyPatch(typeof(InputManager), nameof(InputManager.GetMouseButtonDown))]
    public class VRUIMouseDownPatch
    {
        [HarmonyPostfix]
        static void Postfix(int button, ref bool __result)
        {
            if (__result) return;
            VRUIInput.Poll();
            __result = button == 0 ? VRUIInput.ButtonDown : button == 1 && VRUIInput.Button1Down;
        }
    }

    // DFU's videos (the intro, a new game's start, death) end on any key or Back
    // (DaggerfallVidPlayerWindow.Update reads AnyKeyDownIgnoreAxisBinds). A trigger pull on either hand, aimed
    // anywhere, or a fingertip press on the panel counts as that key while a video is the top window.
    [HarmonyPatch(typeof(InputManager), nameof(InputManager.AnyKeyDownIgnoreAxisBinds), MethodType.Getter)]
    public class VRSkipVideoPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref bool __result)
        {
            if (__result) return;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || !(ui.UserInterfaceManager.TopWindow is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallVidPlayerWindow))
                return;
            VRUIInput.Poll();
            bool left = VRControls.TriggerDown(VRHand.Left), right = VRControls.TriggerDown(VRHand.Right);
            __result = VRUIInput.ButtonDown || left || right;
            // The same tick a press on the panel gives, once a frame (DFU may read this more than once)
            if (__result && Time.frameCount != lastTick)
            {
                lastTick = Time.frameCount;
                VRHand hand = left ? VRHand.Left : right ? VRHand.Right : VRUIInput.PokeActive ? VRUIInput.PokeHand : VRUIInput.ActiveHand;
                VRControls.Haptic(hand, 0.02f, 0.5f);
            }
        }

        static int lastTick = -1;
    }

    [HarmonyPatch(typeof(InputManager), nameof(InputManager.GetMouseButton))]
    public class VRUIMouseHeldPatch
    {
        [HarmonyPostfix]
        static void Postfix(int button, ref bool __result)
        {
            if (__result) return;
            VRUIInput.Poll();
            __result = button == 0 ? VRUIInput.Button : button == 1 && VRUIInput.Button1;
        }
    }

    [HarmonyPatch(typeof(InputManager), nameof(InputManager.GetMouseButtonUp))]
    public class VRUIMouseUpPatch
    {
        [HarmonyPostfix]
        static void Postfix(int button, ref bool __result)
        {
            if (__result) return;
            VRUIInput.Poll();
            __result = button == 0 ? VRUIInput.ButtonUp : button == 1 && VRUIInput.Button1Up;
        }
    }

    // A few windows (automap, exterior automap) read InputManager.MousePosition directly.
    // That is in Unity screen space (bottom-left origin), so flip Y back.
    [HarmonyPatch(typeof(InputManager), nameof(InputManager.MousePosition), MethodType.Getter)]
    public class VRUIMousePositionPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref Vector3 __result)
        {
            VRUIInput.Poll();
            if (VRUIInput.Active)
                __result = new Vector3(VRUIInput.Cursor.x, Screen.height - VRUIInput.Cursor.y, 0);
            else if (VRUIInput.IsUIOpen() && !VRUIInput.MouseUsed)
                __result = new Vector3(VRUIInput.Nowhere.x, Screen.height - VRUIInput.Nowhere.y, 0);
        }
    }

    // DFU double clicks when two clicks on a component come within its private doubleClickDelay (0.3 s), checked
    // in BaseScreenComponent.Update. A fingertip has to come back out of the panel between taps, which rarely fits,
    // so on the frame of a poke click VRUIInput decides instead (two taps close in time and place) and the delay is
    // swapped for that frame's updates: huge for a double tap, zero for any other poke click.
    [HarmonyPatch(typeof(BaseScreenComponent), nameof(BaseScreenComponent.Update))]
    public class VRUIDoubleClickPatch
    {
        static readonly AccessTools.FieldRef<BaseScreenComponent, float> delay = Find();

        static AccessTools.FieldRef<BaseScreenComponent, float> Find()
        {
            if (AccessTools.Field(typeof(BaseScreenComponent), "doubleClickDelay") == null)
            {
                Debug.LogWarning("VRUIDoubleClickPatch: BaseScreenComponent.doubleClickDelay not found; fingertip double taps use DFU's timing");
                return null;
            }
            return AccessTools.FieldRefAccess<BaseScreenComponent, float>("doubleClickDelay");
        }

        [HarmonyPrefix]
        static void Prefix(BaseScreenComponent __instance, out float __state)
        {
            __state = -1f;
            float value = VRUIInput.DoubleClickOverride;
            if (value < 0f || delay == null) return;
            __state = delay(__instance);
            delay(__instance) = value;
        }

        [HarmonyPostfix]
        static void Postfix(BaseScreenComponent __instance, float __state)
        {
            if (__state >= 0f)
                delay(__instance) = __state;
        }
    }

    // BaseScreenComponent.Update reads the mouse wheel with Input.GetAxis directly,
    // so swap that call for a shim that also returns thumbstick scroll ticks.
    [HarmonyPatch(typeof(BaseScreenComponent), nameof(BaseScreenComponent.Update))]
    public class VRUIScrollWheelPatch
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getAxis = AccessTools.Method(typeof(Input), nameof(Input.GetAxis), new[] { typeof(string) });
            MethodInfo shim = AccessTools.Method(typeof(VRUIInput), nameof(VRUIInput.GetAxisShim));
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && instruction.operand as MethodInfo == getAxis)
                {
                    instruction.operand = shim;
                    replaced++;
                }
                yield return instruction;
            }
            // Plugin.LoggerInstance is not assigned yet while PatchAll runs
            if (replaced == 0)
                Debug.LogWarning("VRUIScrollWheelPatch: Input.GetAxis not found in BaseScreenComponent.Update; thumbstick UI scrolling disabled");
        }
    }
}
