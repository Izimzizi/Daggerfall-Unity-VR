using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace DFUVR
{
    // Reads input through SteamVR Input (IVRInput). Unity 2019.4's built-in OpenVR support has
    // already initialised OpenVR, so this only registers our action manifest and polls it.
    // Action sets:
    //   /actions/hands  always active, per hand: trigger, grab, index and thumb touch, VR settings chord, pointer (tip pose), raw pose, haptic
    //   /actions/game   active while no DFU window is open
    //   /actions/menu   active while a DFU window is open
    internal static class SteamVRInputBackend
    {
        const string ManifestFolder = "DFUVR_Input";
        const string ManifestFile = "actions.json";

        static readonly string[] actionPaths = new string[(int)VRAction.Count];

        static bool initAttempted;
        static bool ready;
        static CVRInput input;

        static ulong setHands, setGame, setMenu;
        static readonly ulong[] actionHandles = new ulong[(int)VRAction.Count];
        static ulong moveHandle, turnHandle, scrollHandle;
        static ulong triggerHandle, grabHandle, pointerPoseHandle, rawPoseHandle, hapticHandle;
        // Optional: fingers resting on the controller, for the hand's pose (0 when the manifest lacks them)
        static ulong indexTouchHandle, thumbTouchHandle;
        // Optional: the VR settings chord button on each hand (0 when the manifest lacks it)
        static ulong settingsChordHandle;
        // Each hand's own thumbstick (optional: a binding of the player's own may not have it)
        static ulong stickHandle;
        static readonly ulong[] handSource = new ulong[2];
        // Optional per-hand skeletal actions (finger tracking / hand pose around the controller)
        static readonly ulong[] skeletonHandles = new ulong[2];
        const int BoneCount = 31, WristBone = 1;
        static readonly VRBoneTransform_t[] boneBuffer = new VRBoneTransform_t[BoneCount];

        static readonly VRActiveActionSet_t[] activeSets = new VRActiveActionSet_t[2];
        static readonly uint activeSetSize = (uint)Marshal.SizeOf(typeof(VRActiveActionSet_t));
        static readonly uint digitalSize = (uint)Marshal.SizeOf(typeof(InputDigitalActionData_t));
        static readonly uint analogSize = (uint)Marshal.SizeOf(typeof(InputAnalogActionData_t));
        static readonly uint poseSize = (uint)Marshal.SizeOf(typeof(InputPoseActionData_t));

        static int loggedControllersFrame = -1;
        static int readErrors;

        public static bool Ready { get { return ready; } }

        static SteamVRInputBackend()
        {
            actionPaths[(int)VRAction.Run] = "/actions/game/in/run";
            actionPaths[(int)VRAction.Crouch] = "/actions/game/in/crouch";
            actionPaths[(int)VRAction.Jump] = "/actions/game/in/jump";
            actionPaths[(int)VRAction.Inventory] = "/actions/game/in/inventory";
            actionPaths[(int)VRAction.CastSpell] = "/actions/game/in/cast_spell";
            actionPaths[(int)VRAction.RecastSpell] = "/actions/game/in/recast_spell";
            actionPaths[(int)VRAction.UseMagicItem] = "/actions/game/in/use_magic_item";
            actionPaths[(int)VRAction.Pause] = "/actions/game/in/pause";
            actionPaths[(int)VRAction.QuickMenu] = "/actions/game/in/quick_menu";
            actionPaths[(int)VRAction.PauseOrQuickMenu] = "/actions/game/in/pause_or_quick_menu";
            actionPaths[(int)VRAction.TravelMap] = "/actions/game/in/travel_map";
            actionPaths[(int)VRAction.AutoMap] = "/actions/game/in/automap";
            actionPaths[(int)VRAction.Journal] = "/actions/game/in/journal";
            actionPaths[(int)VRAction.CharacterSheet] = "/actions/game/in/character_sheet";
            actionPaths[(int)VRAction.Rest] = "/actions/game/in/rest";
            actionPaths[(int)VRAction.Transport] = "/actions/game/in/transport";
            actionPaths[(int)VRAction.CycleInteractionMode] = "/actions/game/in/cycle_interaction_mode";
            actionPaths[(int)VRAction.StealMode] = "/actions/game/in/steal_mode";
            actionPaths[(int)VRAction.GrabMode] = "/actions/game/in/grab_mode";
            actionPaths[(int)VRAction.InfoMode] = "/actions/game/in/info_mode";
            actionPaths[(int)VRAction.TalkMode] = "/actions/game/in/talk_mode";
            actionPaths[(int)VRAction.QuickSave] = "/actions/game/in/quick_save";
            actionPaths[(int)VRAction.QuickLoad] = "/actions/game/in/quick_load";
            actionPaths[(int)VRAction.MenuSelect] = "/actions/menu/in/select";
            actionPaths[(int)VRAction.MenuBack] = "/actions/menu/in/back";
            actionPaths[(int)VRAction.MenuInfo] = "/actions/menu/in/info";
        }

        // Retries until Unity has loaded a VR device; gives up for good on non-OpenVR runtimes or errors
        public static bool TryInit()
        {
            if (ready) return true;
            if (initAttempted) return false;

            string device = XRSettings.loadedDeviceName;
            if (string.IsNullOrEmpty(device))
                return false;
            initAttempted = true;
            if (device != "OpenVR")
            {
                Plugin.LoggerInstance.LogInfo("VR device is '" + device + "', not OpenVR; using Unity XR input");
                return false;
            }

            try
            {
                input = OpenVR.Input;
                if (input == null)
                {
                    Plugin.LoggerInstance.LogError("SteamVR Input unavailable (IVRInput interface not found)");
                    return false;
                }

                string manifest = Path.Combine(Path.Combine(Paths.PluginPath, ManifestFolder), ManifestFile);
                if (!File.Exists(manifest))
                {
                    Plugin.LoggerInstance.LogError("SteamVR action manifest missing: " + manifest);
                    return false;
                }

                EVRInputError error = input.SetActionManifestPath(manifest);
                if (error != EVRInputError.None)
                {
                    Plugin.LoggerInstance.LogError("SetActionManifestPath failed: " + error);
                    return false;
                }

                bool ok = GetSet("/actions/hands", out setHands) & GetSet("/actions/game", out setGame) & GetSet("/actions/menu", out setMenu);
                // Actions without a path (VRSettings) are worked out by VRControls
                for (int i = 0; i < actionPaths.Length; i++)
                    if (actionPaths[i] != null) ok &= GetAction(actionPaths[i], out actionHandles[i]);
                ok &= GetAction("/actions/game/in/move", out moveHandle);
                ok &= GetAction("/actions/game/in/turn", out turnHandle);
                ok &= GetAction("/actions/menu/in/scroll", out scrollHandle);
                ok &= GetAction("/actions/hands/in/trigger", out triggerHandle);
                ok &= GetAction("/actions/hands/in/grab", out grabHandle);
                ok &= GetAction("/actions/hands/in/pointer", out pointerPoseHandle);
                ok &= GetAction("/actions/hands/in/raw_pose", out rawPoseHandle);
                ok &= GetAction("/actions/hands/out/haptic", out hapticHandle);
                if (!GetAction("/actions/hands/in/index_touch", out indexTouchHandle)) indexTouchHandle = 0;
                if (!GetAction("/actions/hands/in/thumb_touch", out thumbTouchHandle)) thumbTouchHandle = 0;
                if (!GetAction("/actions/hands/in/vr_settings", out settingsChordHandle)) settingsChordHandle = 0;
                if (!GetAction("/actions/hands/in/stick", out stickHandle)) stickHandle = 0;
                // Skeletons are optional: older manifests or runtimes without them still get full input
                if (!GetAction("/actions/hands/in/skeleton_left", out skeletonHandles[(int)VRHand.Left]) |
                    !GetAction("/actions/hands/in/skeleton_right", out skeletonHandles[(int)VRHand.Right]))
                    skeletonHandles[0] = skeletonHandles[1] = 0;
                ok &= input.GetInputSourceHandle("/user/hand/left", ref handSource[(int)VRHand.Left]) == EVRInputError.None;
                ok &= input.GetInputSourceHandle("/user/hand/right", ref handSource[(int)VRHand.Right]) == EVRInputError.None;
                if (!ok)
                {
                    Plugin.LoggerInstance.LogError("SteamVR Input: some action handles could not be resolved; using Unity XR input");
                    return false;
                }

                ready = true;
                Plugin.LoggerInstance.LogInfo("SteamVR Input ready, manifest: " + manifest);
                return true;
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("SteamVR Input init failed: " + e);
                return false;
            }
        }

        public static bool Read(bool uiOpen)
        {
            if (!ready) return false;
            try
            {
                activeSets[0] = new VRActiveActionSet_t { ulActionSet = setHands };
                activeSets[1] = new VRActiveActionSet_t { ulActionSet = uiOpen ? setMenu : setGame };
                EVRInputError error = input.UpdateActionState(activeSets, activeSetSize);
                if (error != EVRInputError.None)
                {
                    if (readErrors++ < 5) Plugin.LoggerInstance.LogWarning("UpdateActionState: " + error);
                    return true;
                }

                for (int i = 0; i < actionHandles.Length; i++)
                    VRControls.rawActions[i] = actionHandles[i] != 0 && Digital(actionHandles[i], 0);

                VRControls.rawMove = Analog2(moveHandle);
                VRControls.rawTurn = Analog2(turnHandle);
                VRControls.rawMenuScroll = Analog2(scrollHandle);

                for (int h = 0; h < 2; h++)
                {
                    InputAnalogActionData_t trigger = new InputAnalogActionData_t();
                    if (input.GetAnalogActionData(triggerHandle, ref trigger, analogSize, handSource[h]) == EVRInputError.None && trigger.bActive)
                        VRControls.rawTrigger[h] = trigger.x;
                    VRControls.rawGrip[h] = Digital(grabHandle, handSource[h]);
                    // A touch action that isn't bound for this controller is inactive: the hand then guesses
                    VRControls.rawIndexTouchKnown[h] = Touch(indexTouchHandle, handSource[h], out VRControls.rawIndexTouch[h]);
                    VRControls.rawThumbTouchKnown[h] = Touch(thumbTouchHandle, handSource[h], out VRControls.rawThumbTouch[h]);
                    VRControls.rawSettingsChord[h] = settingsChordHandle != 0 && Digital(settingsChordHandle, handSource[h]);
                    InputAnalogActionData_t stick = new InputAnalogActionData_t();
                    if (stickHandle != 0 && input.GetAnalogActionData(stickHandle, ref stick, analogSize, handSource[h]) == EVRInputError.None && stick.bActive)
                    {
                        VRControls.rawStickKnown[h] = true;
                        VRControls.rawStick[h] = new Vector2(stick.x, stick.y);
                    }
                }

                LogControllersOnce();
                return true;
            }
            catch (Exception e)
            {
                if (readErrors++ < 5) Plugin.LoggerInstance.LogError("SteamVR Input read failed: " + e.Message);
                return true;
            }
        }

        public static bool TryGetPointerOffset(VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!ready) return false;

            Vector3 tipPos, rawPos;
            Quaternion tipRot, rawRot;
            if (!GetPose(pointerPoseHandle, hand, out tipPos, out tipRot) || !GetPose(rawPoseHandle, hand, out rawPos, out rawRot))
                return false;

            Quaternion inverseRaw = Quaternion.Inverse(rawRot);
            rotation = inverseRaw * tipRot;
            position = inverseRaw * (tipPos - rawPos);
            return true;
        }

        // SteamVR's wrist bone for this controller, relative to its raw pose (the space Var.leftHand/rightHand
        // track): where the hand model goes. Only the wrist is used, not the fingers. Bones are converted the
        // same way as poses (Z mirrored, see ToUnity).
        public static bool TryGetWrist(VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!ready) return false;
            ulong action = skeletonHandles[(int)hand];
            if (action == 0) return false;

            Vector3 rootPos, rawPos;
            Quaternion rootRot, rawRot;
            if (!GetPose(action, hand, out rootPos, out rootRot) || !GetPose(rawPoseHandle, hand, out rawPos, out rawRot))
                return false;
            if (input.GetSkeletalBoneData(action, EVRSkeletalTransformSpace.Model, EVRSkeletalMotionRange.WithoutController, boneBuffer) != EVRInputError.None)
                return false;

            Quaternion inverseRaw = Quaternion.Inverse(rawRot);
            Quaternion rootRotation = inverseRaw * rootRot;
            Vector3 rootPosition = inverseRaw * (rootPos - rawPos);
            VRBoneTransform_t wrist = boneBuffer[WristBone];
            position = rootPosition + rootRotation * new Vector3(wrist.position.v0, wrist.position.v1, -wrist.position.v2);
            rotation = rootRotation * new Quaternion(-wrist.orientation.x, -wrist.orientation.y, wrist.orientation.z, wrist.orientation.w);
            return true;
        }

        public static void Haptic(VRHand hand, float duration, float amplitude)
        {
            if (!ready) return;
            input.TriggerHapticVibrationAction(hapticHandle, 0, duration, 160f, Mathf.Clamp01(amplitude), handSource[(int)hand]);
        }

        static bool GetPose(ulong action, VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            InputPoseActionData_t data = new InputPoseActionData_t();
            if (input.GetPoseActionDataRelativeToNow(action, ETrackingUniverseOrigin.TrackingUniverseStanding, 0, ref data, poseSize, handSource[(int)hand]) != EVRInputError.None)
                return false;
            if (!data.bActive || !data.pose.bPoseIsValid)
                return false;

            ToUnity(data.pose.mDeviceToAbsoluteTracking, out position, out rotation);
            return true;
        }

        // OpenVR is right-handed; convert to Unity's left-handed space (same as SteamVR_Utils.RigidTransform)
        internal static void ToUnity(HmdMatrix34_t m, out Vector3 position, out Quaternion rotation)
        {
            Matrix4x4 u = Matrix4x4.identity;
            u[0, 0] = m.m0; u[0, 1] = m.m1; u[0, 2] = -m.m2; u[0, 3] = m.m3;
            u[1, 0] = m.m4; u[1, 1] = m.m5; u[1, 2] = -m.m6; u[1, 3] = m.m7;
            u[2, 0] = -m.m8; u[2, 1] = -m.m9; u[2, 2] = m.m10; u[2, 3] = -m.m11;
            position = u.GetColumn(3);
            rotation = Quaternion.LookRotation(u.GetColumn(2), u.GetColumn(1));
        }

        // A touch action's state; false when it isn't there or isn't bound for this controller
        static bool Touch(ulong action, ulong restrict, out bool touched)
        {
            touched = false;
            if (action == 0) return false;
            InputDigitalActionData_t data = new InputDigitalActionData_t();
            if (input.GetDigitalActionData(action, ref data, digitalSize, restrict) != EVRInputError.None || !data.bActive)
                return false;
            touched = data.bState;
            return true;
        }

        static bool Digital(ulong action, ulong restrict)
        {
            InputDigitalActionData_t data = new InputDigitalActionData_t();
            return input.GetDigitalActionData(action, ref data, digitalSize, restrict) == EVRInputError.None && data.bActive && data.bState;
        }

        static Vector2 Analog2(ulong action)
        {
            InputAnalogActionData_t data = new InputAnalogActionData_t();
            if (input.GetAnalogActionData(action, ref data, analogSize, 0) == EVRInputError.None && data.bActive)
                return new Vector2(data.x, data.y);
            return Vector2.zero;
        }

        static bool GetSet(string path, out ulong handle)
        {
            handle = 0;
            EVRInputError error = input.GetActionSetHandle(path, ref handle);
            if (error != EVRInputError.None) Plugin.LoggerInstance.LogError("Action set " + path + ": " + error);
            return error == EVRInputError.None;
        }

        static bool GetAction(string path, out ulong handle)
        {
            handle = 0;
            EVRInputError error = input.GetActionHandle(path, ref handle);
            if (error != EVRInputError.None) Plugin.LoggerInstance.LogError("Action " + path + ": " + error);
            return error == EVRInputError.None;
        }

        // Logs the SteamVR controller type of each hand once both are connected, so a default
        // binding file can be added for controllers we don't ship one for yet.
        static void LogControllersOnce()
        {
            if (loggedControllersFrame >= 0 || Time.frameCount % 90 != 0) return;
            CVRSystem system = OpenVR.System;
            if (system == null) return;
            uint left = system.GetTrackedDeviceIndexForControllerRole(ETrackedControllerRole.LeftHand);
            uint right = system.GetTrackedDeviceIndexForControllerRole(ETrackedControllerRole.RightHand);
            if (left == OpenVR.k_unTrackedDeviceIndexInvalid || right == OpenVR.k_unTrackedDeviceIndexInvalid) return;
            loggedControllersFrame = Time.frameCount;
            Plugin.LoggerInstance.LogInfo("Left controller: type '" + DeviceString(system, left, ETrackedDeviceProperty.Prop_ControllerType_String) +
                "', model '" + DeviceString(system, left, ETrackedDeviceProperty.Prop_RenderModelName_String) + "'");
            Plugin.LoggerInstance.LogInfo("Right controller: type '" + DeviceString(system, right, ETrackedDeviceProperty.Prop_ControllerType_String) +
                "', model '" + DeviceString(system, right, ETrackedDeviceProperty.Prop_RenderModelName_String) + "'");
        }

        internal static string DeviceString(CVRSystem system, uint device, ETrackedDeviceProperty property)
        {
            ETrackedPropertyError error = ETrackedPropertyError.TrackedProp_Success;
            StringBuilder buffer = new StringBuilder(256);
            system.GetStringTrackedDeviceProperty(device, property, buffer, (uint)buffer.Capacity, ref error);
            return error == ETrackedPropertyError.TrackedProp_Success ? buffer.ToString() : "?";
        }
    }
}
