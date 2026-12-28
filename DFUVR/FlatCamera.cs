using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.Serialization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace DFUVR
{
    // DFU's own camera isn't seen in the headset, but it drew the whole world once more each frame for the PC's
    // window, at the window's size. It has to stay on: Camera.main only finds cameras that are, and DFU and the
    // mod use its place, direction, rendering path and post-processing settings. So it draws nothing, into a
    // small texture of its own: into the window it would still clear it, over the headset's picture that Unity
    // shows there, and run its post-processing at the window's size.
    // The picture of a save and DFU's screenshots are read back from the window, so it draws for those.
    public class FlatCamera : MonoBehaviour
    {
        const int Width = 128, Height = 72;

        // Drawn after the headset's cameras (0, and UICamera's 1), whose picture Unity puts in the window as they finish.
        // Not higher: DaggerfallSky puts its camera 3 below this one, and that one has to stay before the headset's
        const float OnTop = 2f;

        static int drawsUntil = -1;

        Camera cam;
        RenderTexture nowhere;
        RenderTexture target;   // DFU's (null for the window, or the retro mode's texture)
        int mask;
        int hidden;
        bool drawing;
        float depth;
        CameraClearFlags clearFlags;
        Color background;

        // hiddenLayers: what's only for the map's and the bank's own cameras
        public static void Rest(Camera camera, int hiddenLayers)
        {
            if (camera == null || camera.GetComponent<FlatCamera>() != null) return;
            FlatCamera flat = camera.gameObject.AddComponent<FlatCamera>();
            flat.cam = camera;
            flat.hidden = hiddenLayers;
            flat.nowhere = new RenderTexture(Width, Height, 24) { name = "DFUVR flat camera" };
            flat.Set(false);
            Plugin.LoggerInstance.LogInfo("DFU's flat camera rests: it only draws for save pictures and screenshots");
        }

        // The window is read at the end of this frame (a screenshot) or the next (a save)
        public static void DrawForPicture()
        {
            drawsUntil = Time.frameCount + 2;
        }

        // Each frame: DFU sets the target again when its video settings change
        void LateUpdate()
        {
            Set(Time.frameCount <= drawsUntil);
        }

        void Set(bool draws)
        {
            if (cam == null) return;
            if (draws)
            {
                if (!drawing) StartDrawing();
                return;
            }
            if (drawing)
            {
                drawing = false;
                cam.depth = depth;
                cam.clearFlags = clearFlags;
                cam.backgroundColor = background;
            }
            if (cam.targetTexture != nowhere)
            {
                target = cam.targetTexture;
                cam.targetTexture = nowhere;
            }
            if (cam.cullingMask != 0)
            {
                mask = cam.cullingMask & ~hidden;
                cam.cullingMask = 0;
            }
        }

        void StartDrawing()
        {
            drawing = true;
            cam.targetTexture = target;
            cam.cullingMask = mask;
            depth = cam.depth;
            clearFlags = cam.clearFlags;
            background = cam.backgroundColor;
            if (target == null)
            {
                cam.depth = OnTop;
                // Outside, DFU's camera only clears depth and leaves the background to the sky's camera, which draws
                // for the headset alone: without this the headset's picture showed where the sky should be
                if (clearFlags != CameraClearFlags.SolidColor)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = SkyColour();
                }
            }
            // Or DFU's temporal anti-aliasing mixes in the empty picture from before
            PostProcessLayer layer = GetComponent<PostProcessLayer>();
            if (layer != null && layer.isActiveAndEnabled) layer.ResetHistory();
        }

        static Color SkyColour()
        {
            DaggerfallSky sky = FindObjectOfType<DaggerfallSky>();   // (GameManager.SkyRig throws while it is off)
            return sky != null && sky.SkyCamera != null ? sky.SkyCamera.backgroundColor : RenderSettings.fogColor;
        }

        void OnDestroy()
        {
            if (cam != null && cam.targetTexture == nowhere) cam.targetTexture = target;
            if (nowhere != null)
            {
                nowhere.Release();
                Destroy(nowhere);
            }
        }
    }

    [HarmonyPatch(typeof(SaveLoadManager), "SaveGame")]
    public class SavePicturePatch
    {
        [HarmonyPrefix]
        static void Prefix()
        {
            FlatCamera.DrawForPicture();
        }
    }

    [HarmonyPatch(typeof(PrintScreenManager), "TakeScreenshot")]
    public class ScreenshotPatch
    {
        [HarmonyPrefix]
        static void Prefix()
        {
            FlatCamera.DrawForPicture();
        }
    }
}
