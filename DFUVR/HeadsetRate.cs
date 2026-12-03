using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace DFUVR
{
    // Keeps the headset set up the way the mod needs it, checked once a second:
    // - Standing (room-scale) tracking, so the tracking origin is the floor. Unity can come up in seated
    //   (stationary) tracking, with the origin at the eyes, which puts the head at the floor of the VR rig
    //   (seen with DFU's startup window on).
    // - Physics once per headset frame: the fixed timestep follows the refresh rate SteamVR reports (OpenVR's
    //   display frequency; Unity's XRDevice.refreshRate reports 0 under OpenVR), so a rate changed in SteamVR
    //   is picked up. Physics drives the body (walking, climbing) and weapon hits, so a step out of time with
    //   the headset's frames would judder against the head and hands. Settings.txt line 1 is only the
    //   fallback for when no rate is reported.
    public static class HeadsetRate
    {
        // Used when the headset reports no rate (Settings.txt line 1, or 90)
        public static float Fallback = 90f;

        static float applied;
        static float nextCheck;
        static bool roomScaleFailed;

        // Called every frame (VRControlsDriver)
        public static void Tick()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            EnsureRoomScale();
            Apply();
            Antialiasing.Apply();
        }

        static void EnsureRoomScale()
        {
            if (!roomScaleFailed && XRSettings.enabled && XRDevice.isPresent)
            {
                TrackingSpaceType current = XRDevice.GetTrackingSpaceType();
                if (current != TrackingSpaceType.RoomScale)
                {
                    bool ok = XRDevice.SetTrackingSpaceType(TrackingSpaceType.RoomScale);
                    roomScaleFailed = !ok;
                    Plugin.LoggerInstance.LogInfo("Tracking space was " + current + (ok ? ", set to RoomScale" : ", RoomScale not accepted"));
                }
            }
            // SteamVR's own universe can stay seated even when Unity says room scale
            try
            {
                CVRCompositor compositor = OpenVR.Compositor;
                if (compositor != null)
                {
                    ETrackingUniverseOrigin origin = compositor.GetTrackingSpace();
                    if (origin != ETrackingUniverseOrigin.TrackingUniverseStanding)
                    {
                        compositor.SetTrackingSpace(ETrackingUniverseOrigin.TrackingUniverseStanding);
                        Plugin.LoggerInstance.LogInfo("SteamVR tracking universe was " + origin + ", set to Standing");
                    }
                }
            }
            catch (System.Exception e) { Plugin.LoggerInstance.LogWarning("SteamVR tracking universe: " + e.Message); }
        }

        public static void Apply()
        {
            float reported = ReportedRate();
            float rate = reported;
            if (float.IsNaN(rate) || rate < 30f || rate > 1000f) rate = Fallback;
            if (float.IsNaN(rate) || rate <= 0f) rate = 90f;
            if (Mathf.Abs(rate - applied) < 0.5f) return;
            applied = rate;
            Time.fixedDeltaTime = 1f / rate;
            Plugin.LoggerInstance.LogInfo("Physics step set for " + rate + " Hz (headset reports " + reported + ")");
        }

        // SteamVR's display frequency, or Unity's figure when OpenVR isn't running
        static float ReportedRate()
        {
            try
            {
                CVRSystem system = OpenVR.System;
                if (system != null)
                {
                    ETrackedPropertyError error = ETrackedPropertyError.TrackedProp_Success;
                    float hz = system.GetFloatTrackedDeviceProperty(OpenVR.k_unTrackedDeviceIndex_Hmd,
                        ETrackedDeviceProperty.Prop_DisplayFrequency_Float, ref error);
                    if (error == ETrackedPropertyError.TrackedProp_Success && hz > 0f) return hz;
                }
            }
            catch (System.Exception) { }
            return XRDevice.refreshRate;
        }
    }
}
