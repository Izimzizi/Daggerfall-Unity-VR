using System.Globalization;
using UnityEngine;

namespace DFUVR
{
    // Multisample anti-aliasing for the headset's eye textures (Settings.txt line 15, the settings window's
    // Display section): smooths the edges of geometry, such as the 3D menus' keys, wells and voxels. The steps
    // between pixels inside pixel art are DFArt's smooth copies' job. DFU sets its quality level at startup,
    // which resets QualitySettings.antiAliasing, so it is checked once a second (HeadsetRate.Tick) and put back.
    //
    // MSAA only works on a camera rendering forward. The VR camera is the mod's own (UI.Spawn), so it doesn't
    // take DFU's camera's settings and came up deferred (the player settings' default), which also can't draw
    // Unity's fog, so DFU's weather fog was missing. With MSAA on it renders forward; with it off it renders
    // like DFU's own camera. The Debug page can force either path, for comparing (not saved).
    public static class Antialiasing
    {
        static readonly int[] Steps = { 1, 2, 4, 8 };

        // 1 = off, else 2, 4 or 8 samples
        public static int Samples = 4;

        // Debug page: 0 = automatic (above), 1 = forward, 2 = deferred
        static int forcedPath;
        static Camera checkedCamera;
        static RenderingPath applied = (RenderingPath)(-2);

        public static bool Valid(int samples)
        {
            return System.Array.IndexOf(Steps, samples) >= 0;
        }

        public static string Name
        {
            get
            {
                string name = Samples <= 1 ? "Off" : Samples.ToString(CultureInfo.InvariantCulture) + "x MSAA";
                if (Samples > 1 && Var.VRCamera != null && Var.VRCamera.actualRenderingPath == RenderingPath.DeferredShading)
                    name += " (deferred, no effect)";
                return name;
            }
        }

        public static string PathName
        {
            get
            {
                string actual = Var.VRCamera != null ? Var.VRCamera.actualRenderingPath.ToString() : "?";
                return (forcedPath == 0 ? "Auto" : forcedPath == 1 ? "Forward" : "Deferred") + " (" + actual + ")";
            }
        }

        public static void NextPath()
        {
            forcedPath = (forcedPath + 1) % 3;
            Apply();
        }

        public static void Step(int step)
        {
            int index = System.Array.IndexOf(Steps, Samples);
            if (index < 0) index = 2;
            Samples = Steps[(index + step + Steps.Length) % Steps.Length];
            Apply();
            Var.SaveOptions();
        }

        // DFU's own camera (tagged MainCamera; the VR camera isn't)
        static Camera GameCamera
        {
            get
            {
                Camera main = Camera.main;
                return main != null && main != Var.VRCamera ? main : null;
            }
        }

        static bool hooked;
        static float nextCheck;

        // Checked before the VR camera culls, at most once a second: HeadsetRate.Tick turned out not to
        // reach it reliably, and the path has to be right before the camera renders
        static void OnPreCull(Camera camera)
        {
            if (camera == null || camera != Var.VRCamera) return;
            if (camera.renderingPath == applied && Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            Apply();
        }

        // Called at startup (Var.Initialize), once a second (OnPreCull, HeadsetRate.Tick) and when the setting changes
        public static void Apply()
        {
            if (!hooked)
            {
                Camera.onPreCull += OnPreCull;
                hooked = true;
            }
            int wanted = Samples <= 1 ? 0 : Samples;
            if (QualitySettings.antiAliasing != wanted)
            {
                Plugin.LoggerInstance.LogInfo("Anti-aliasing: " + (wanted == 0 ? "off" : wanted + "x MSAA") +
                    " (quality level had " + QualitySettings.antiAliasing + ")");
                QualitySettings.antiAliasing = wanted;
            }

            Camera camera = Var.VRCamera;
            if (camera == null) return;
            Camera game = GameCamera;
            VRPostProcess.Sync(camera, game);
            RenderingPath path;
            if (forcedPath == 1) path = RenderingPath.Forward;
            else if (forcedPath == 2) path = RenderingPath.DeferredShading;
            else if (wanted > 0) path = RenderingPath.Forward;
            else path = game != null ? game.renderingPath : RenderingPath.UsePlayerSettings;

            if (camera != checkedCamera || path != applied || camera.renderingPath != path)
            {
                if (camera == checkedCamera && path == applied)
                    Plugin.LoggerInstance.LogInfo("VR camera's rendering path was changed to " + camera.renderingPath + " elsewhere; set back");
                checkedCamera = camera;
                applied = path;
                camera.renderingPath = path;
                if (!camera.allowMSAA) camera.allowMSAA = true;
                Plugin.LoggerInstance.LogInfo("VR camera renders " + camera.actualRenderingPath + (camera.allowHDR ? ", HDR" : "") +
                    "; DFU's camera " + (game != null ? game.actualRenderingPath + (game.allowHDR ? ", HDR" : "") : "not found") +
                    (camera.actualRenderingPath == RenderingPath.DeferredShading && wanted > 0 ? ": MSAA has no effect on a deferred camera" : "") +
                    "; stereo " + UnityEngine.XR.XRSettings.stereoRenderingMode);
            }
            VRShaders.Update(ForwardWithMsaa);
        }

        // MSAA is in effect on the VR camera (what alpha-to-coverage needs, VRShaders)
        public static bool ForwardWithMsaa
        {
            get
            {
                return QualitySettings.antiAliasing > 1 && Var.VRCamera != null &&
                    Var.VRCamera.actualRenderingPath == RenderingPath.Forward;
            }
        }
    }
}
