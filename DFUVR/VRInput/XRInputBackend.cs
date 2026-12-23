using UnityEngine;
using UnityEngine.XR;

namespace DFUVR
{
    // Fallback when SteamVR Input isn't available (e.g. the Oculus runtime).
    // Unity's XR usages only expose a Quest-style button set, so this hardcodes the
    // default Quest layout and isn't rebindable.
    internal static class XRInputBackend
    {
        public static void Read(bool uiOpen)
        {
            InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            bool a = Button(right, CommonUsages.primaryButton);
            bool b = Button(right, CommonUsages.secondaryButton);
            bool x = Button(left, CommonUsages.primaryButton);
            bool y = Button(left, CommonUsages.secondaryButton);
            bool menu = Button(left, CommonUsages.menuButton);
            bool leftStickClick = Button(left, CommonUsages.primary2DAxisClick);
            bool rightStickClick = Button(right, CommonUsages.primary2DAxisClick);

            // Both thumbsticks held in: the VR settings chord
            VRControls.rawSettingsChord[(int)VRHand.Left] = leftStickClick;
            VRControls.rawSettingsChord[(int)VRHand.Right] = rightStickClick;

            Vector2 leftStick, rightStick;
            VRControls.rawStickKnown[(int)VRHand.Left] = left.TryGetFeatureValue(CommonUsages.primary2DAxis, out leftStick);
            VRControls.rawStickKnown[(int)VRHand.Right] = right.TryGetFeatureValue(CommonUsages.primary2DAxis, out rightStick);
            VRControls.rawStick[(int)VRHand.Left] = leftStick;
            VRControls.rawStick[(int)VRHand.Right] = rightStick;

            bool[] actions = VRControls.rawActions;
            if (uiOpen)
            {
                actions[(int)VRAction.MenuSelect] = a;
                actions[(int)VRAction.MenuBack] = b || menu;
                actions[(int)VRAction.MenuInfo] = y;
                VRControls.rawMenuScroll = rightStick;
            }
            else
            {
                actions[(int)VRAction.Jump] = a;
                actions[(int)VRAction.Inventory] = b;
                actions[(int)VRAction.CastSpell] = x;
                actions[(int)VRAction.RecastSpell] = y;
                actions[(int)VRAction.PauseOrQuickMenu] = menu;
                actions[(int)VRAction.Run] = leftStickClick;
                actions[(int)VRAction.Crouch] = rightStickClick;
                VRControls.rawMove = leftStick;
                VRControls.rawTurn = rightStick;
            }

            float trigger;
            left.TryGetFeatureValue(CommonUsages.trigger, out trigger);
            VRControls.rawTrigger[(int)VRHand.Left] = trigger;
            right.TryGetFeatureValue(CommonUsages.trigger, out trigger);
            VRControls.rawTrigger[(int)VRHand.Right] = trigger;
            VRControls.rawGrip[(int)VRHand.Left] = Button(left, CommonUsages.gripButton);
            VRControls.rawGrip[(int)VRHand.Right] = Button(right, CommonUsages.gripButton);
        }

        public static void Haptic(VRHand hand, float duration, float amplitude)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(hand == VRHand.Left ? XRNode.LeftHand : XRNode.RightHand);
            device.SendHapticImpulse(0, Mathf.Clamp01(amplitude), duration);
        }

        static bool Button(InputDevice device, InputFeatureUsage<bool> usage)
        {
            bool value;
            return device.TryGetFeatureValue(usage, out value) && value;
        }
    }
}
