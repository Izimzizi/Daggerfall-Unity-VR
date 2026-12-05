using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace DFUVR
{
    // Keeps the headset set up the way the mod needs it, checked once a second:
    // - Standing (room-scale) tracking, so the tracking origin is the floor. Unity can come up in seated
    //   (stationary) tracking, with the origin at the eyes, which puts the head at the floor of the VR rig
    //   (seen with DFU's startup window on).
    // - Physics once per headset frame: the fixed timestep follows the compositor's vsync rate, measured
    //   from OpenVR's vsync counter (else OpenVR's display frequency, which not every headset reports; Unity's
    //   XRDevice.refreshRate reports 0 under OpenVR), so a rate changed in SteamVR is picked up. Physics drives the body (walking, climbing) and weapon hits, so a step out of time with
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
            float measured = MeasuredRate();
            float reported = ReportedRate();
            // The display frequency property when the headset reports it (the Steam Frame gives 0 for the first
            // second or so), else the compositor's own vsyncs, measured (a first measurement can be a little off)
            float rate = Valid(reported) ? reported : measured;
            if (!Valid(rate)) rate = Fallback;
            if (float.IsNaN(rate) || rate <= 0f) rate = 90f;
            if (Mathf.Abs(rate - applied) < 1f) return;
            applied = rate;
            Time.fixedDeltaTime = 1f / rate;
            Plugin.LoggerInstance.LogInfo("Physics step set for " + rate.ToString("F1") + " Hz (vsync measured " +
                (Valid(measured) ? measured.ToString("F1") : "not yet") + ", headset reports " + reported + ")");
        }

        static bool Valid(float hz) { return !float.IsNaN(hz) && hz >= 30f && hz <= 1000f; }

        // SteamVR's display frequency, or Unity's figure when OpenVR isn't running
        static ETrackedPropertyError lastError = ETrackedPropertyError.TrackedProp_Success;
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
                    if (error != lastError)
                    {
                        lastError = error;
                        Plugin.LoggerInstance.LogInfo("Headset display frequency: " + error);
                    }
                    if (error == ETrackedPropertyError.TrackedProp_Success && hz > 0f) return hz;
                }
            }
            catch (System.Exception) { }
            return XRDevice.refreshRate;
        }

        // The compositor's vsync rate: its vsync counter over the time between two checks (about a second)
        static ulong lastCounter;
        static double lastVsync = -1;
        static float measuredRate = float.NaN;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        static float MeasuredRate()
        {
            try
            {
                CVRSystem system = OpenVR.System;
                if (system == null) return measuredRate;
                float sinceVsync = 0f;
                ulong counter = 0;
                if (!system.GetTimeSinceLastVsync(ref sinceVsync, ref counter) || counter == 0) return measuredRate;
                double vsync = clock.Elapsed.TotalSeconds - sinceVsync;
                if (lastVsync >= 0 && counter > lastCounter)
                {
                    double span = vsync - lastVsync;
                    if (span > 0.25) measuredRate = (float)((counter - lastCounter) / span);
                }
                if (lastVsync < 0 || vsync - lastVsync > 0.25)
                {
                    lastVsync = vsync;
                    lastCounter = counter;
                }
            }
            catch (System.Exception) { }
            return measuredRate;
        }
    }
}
