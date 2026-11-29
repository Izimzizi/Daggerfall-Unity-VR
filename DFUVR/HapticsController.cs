using UnityEngine.XR;

namespace DFUVR
{
    public class Haptics
    {
        // Kept for existing callers; routes through VRControls (SteamVR haptic action or Unity XR)
        public static void TriggerHapticFeedback(XRNode hand, float length)
        {
            VRControls.Haptic(hand == XRNode.LeftHand ? VRHand.Left : VRHand.Right, length);
        }
    }
}
