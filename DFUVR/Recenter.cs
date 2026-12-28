using System.Collections;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Serialization;
using UnityEngine;

namespace DFUVR
{
    // Puts the player's head over the character and facing where it faces, whatever SteamVR's tracking origin
    // is (it drifts between sessions as the player moves about the room, and SteamVR's own reset doesn't
    // reach the mod's rig). VRParent (the tracking space, under DFU's SmoothFollower) is turned about the
    // vertical and shifted so the tracked head is straight above its parent's origin and looking along its
    // forward. The character doesn't move; the height (VRParent's y) is kept.
    //
    // It runs by itself once the head is tracked when the game scene's rig is built (before the cellar and
    // the title menu's panel are placed), after a save loads, and when both VR settings chord buttons are clicked together (VRAction.Recenter).
    public static class Recenter
    {
        // The rig has been recentred since it was built (the cellar and first panel wait for it)
        public static bool Done { get; private set; }
        static bool hooked;

        public static bool HeadTracked
        {
            get { return Var.VRCamera != null && Var.VRCamera.transform.localPosition.sqrMagnitude > 1e-6f; }
        }

        // A new rig: recentre once the head is tracked
        public static void RigBuilt()
        {
            Done = false;
            if (!hooked)
            {
                hooked = true;
                SaveLoadManager.OnLoad += Loaded;
            }
            CoroutineRunner.Instance.StartRoutine(WhenTracked());
        }

        static IEnumerator WhenTracked()
        {
            float giveUp = Time.realtimeSinceStartup + 10f;
            while (!HeadTracked && Time.realtimeSinceStartup < giveUp)
                yield return null;
            // One more frame, so the pose is a settled one
            yield return null;
            Apply("start");
        }

        // The head's facing in the tracking space, in degrees (from the top of the head when looking down)
        static float HeadYaw(Transform head)
        {
            Vector3 forward = head.localRotation * Vector3.forward;
            Vector3 up = head.localRotation * Vector3.up;
            Vector3 flat = forward - up * forward.y;
            flat.y = 0f;
            return flat.sqrMagnitude < 1e-6f ? 0f : Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        }

        public static void Apply(string why)
        {
            Camera camera = Var.VRCamera;
            Transform rig = camera != null ? camera.transform.parent : null;
            if (rig == null || !HeadTracked)
            {
                Plugin.LoggerInstance.LogInfo("Recenter (" + why + ") skipped: the head isn't tracked yet");
                return;
            }
            Transform head = camera.transform;
            float yaw = HeadYaw(head);
            Quaternion turn = Quaternion.Euler(0f, -yaw, 0f);
            rig.localRotation = turn;
            // The head's place in the rig's parent, without the shift: rotated and scaled tracking position
            Vector3 local = head.localPosition;
            Vector3 offset = turn * Vector3.Scale(new Vector3(local.x, 0f, local.z), rig.localScale);
            rig.localPosition = new Vector3(-offset.x, (float)Var.heightOffset, -offset.z);
            Done = true;

            BodyRotationController body = Var.body != null ? Var.body.GetComponent<BodyRotationController>() : null;
            if (body != null) body.ResetRotation();
            if (PanelGrab.Instance != null && VRUIInput.IsUIOpen())
                PanelGrab.Instance.Recenter();
            AutomapConsole.Recenter();
            PanelStandIn.Recenter();
            if (VRSettingsWindow.Instance != null)
                VRSettingsWindow.Instance.Replace();
            Plugin.LoggerInstance.LogInfo("Recentred (" + why + "): turned " + (-yaw).ToString("0") + " degrees, shifted "
                + new Vector2(offset.x, offset.z).magnitude.ToString("0.00") + " m");
        }

        // After a save loads the player is usually standing where they mean to play
        public static void Loaded(SaveData_v1 saveData)
        {
            Apply("save loaded");
        }
    }
}
