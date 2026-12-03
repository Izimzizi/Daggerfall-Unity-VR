using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace DFUVR
{
    // The VR camera is the mod's own, so it had none of DFU's post-processing: no ambient occlusion, colour
    // effects, deferred fog or DFU's anti-aliasing (FXAA, SMAA). This gives it a PostProcessLayer copied from
    // DFU's camera, kept in step once a second (Antialiasing.Apply, from HeadsetRate.Tick), so the volumes and
    // DFU's own graphics options apply in the headset too. DFU's temporal anti-aliasing smears with every head
    // movement in VR, so it becomes SMAA here. SMAA and FXAA also smooth the cut-out edges of the world's flat
    // sprites (trees and the like), which MSAA can't. The settings window's Graphics section picks the
    // post-process anti-aliasing, or switches post-processing off (Settings.txt line 16, Antialiasing.Options).
    public static class VRPostProcess
    {
        static readonly AccessTools.FieldRef<PostProcessLayer, PostProcessResources> resourcesRef =
            AccessTools.FieldRefAccess<PostProcessLayer, PostProcessResources>("m_Resources");

        public static bool On = true;

        // -1 = DFU's choice, else the PostProcessLayer.Antialiasing to use
        static int forcedMode = -1;

        // The choices in order: DFU's, None, FXAA, SMAA, TAA (it smears with head movement), post-processing off
        static readonly string[] Tokens = { "game", "none", "fxaa", "smaa", "taa", "off" };
        static readonly int[] Modes = { -1, (int)PostProcessLayer.Antialiasing.None,
            (int)PostProcessLayer.Antialiasing.FastApproximateAntialiasing,
            (int)PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing,
            (int)PostProcessLayer.Antialiasing.TemporalAntialiasing, -1 };

        static int Index
        {
            get { return !On ? Tokens.Length - 1 : System.Array.IndexOf(Modes, forcedMode); }
            set
            {
                On = value != Tokens.Length - 1;
                forcedMode = Modes[value];
            }
        }

        // Settings.txt line 16's "post=" value
        public static string Token
        {
            get { int i = Index; return i >= 0 ? Tokens[i] : Tokens[0]; }
            set { int i = System.Array.IndexOf(Tokens, value); if (i >= 0) Index = i; }
        }

        static PostProcessLayer layer;
        static bool failed;

        // The VR camera's anti-aliasing reuses earlier frames (TAA), which smears anything that moves with
        // the head over the world behind it, so the menus are drawn after it (UICamera). DLSS/DLAA would
        // count too.
        public static bool Temporal
        {
            get
            {
                return !failed && layer != null && layer.enabled && Var.VRCamera != null &&
                    layer.gameObject == Var.VRCamera.gameObject &&
                    layer.antialiasingMode == PostProcessLayer.Antialiasing.TemporalAntialiasing;
            }
        }

        // The Graphics section's value
        public static string Name
        {
            get
            {
                if (!On) return "No Post FX";
                if (forcedMode >= 0) return ShortName((PostProcessLayer.Antialiasing)forcedMode);
                return "Game: " + (layer != null ? ShortName(layer.antialiasingMode) : "-");
            }
        }

        static string ShortName(PostProcessLayer.Antialiasing mode)
        {
            switch (mode)
            {
                case PostProcessLayer.Antialiasing.FastApproximateAntialiasing: return "FXAA";
                case PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing: return "SMAA";
                case PostProcessLayer.Antialiasing.TemporalAntialiasing: return "TAA";
                default: return "None";
            }
        }

        public static void Step(int step)
        {
            int index = Index;
            if (index < 0) index = 0;
            Index = (index + step + Tokens.Length) % Tokens.Length;
            Sync(Var.VRCamera, Camera.main != Var.VRCamera ? Camera.main : null);
            UICamera.Sync(Var.VRCamera, Temporal);
            VRShaders.Update(Antialiasing.ForwardWithMsaa);
            Plugin.LoggerInstance.LogInfo("VR post-processing: " + Name);
            Var.SaveOptions();
        }

        public static void Sync(Camera camera, Camera game)
        {
            if (camera == null || failed) return;
            PostProcessLayer source = game != null ? game.GetComponent<PostProcessLayer>() : null;
            try
            {
                if (layer == null || layer.gameObject != camera.gameObject)
                {
                    if (source == null) return;
                    PostProcessResources resources = resourcesRef(source);
                    if (resources == null) return;
                    layer = camera.GetComponent<PostProcessLayer>();
                    if (layer == null)
                    {
                        layer = camera.gameObject.AddComponent<PostProcessLayer>();
                        layer.Init(resources);
                    }
                    layer.volumeTrigger = camera.transform;
                    Plugin.LoggerInstance.LogInfo("VR camera given DFU's post-processing (volume layers " + source.volumeLayer.value + ")");
                }

                if (source != null)
                {
                    layer.volumeLayer = source.volumeLayer;
                    layer.stopNaNPropagation = source.stopNaNPropagation;
                    if (source.fog != null && layer.fog != null)
                    {
                        layer.fog.enabled = source.fog.enabled;
                        layer.fog.excludeSkybox = source.fog.excludeSkybox;
                    }
                    if (source.fastApproximateAntialiasing != null && layer.fastApproximateAntialiasing != null)
                    {
                        layer.fastApproximateAntialiasing.fastMode = source.fastApproximateAntialiasing.fastMode;
                        layer.fastApproximateAntialiasing.keepAlpha = source.fastApproximateAntialiasing.keepAlpha;
                    }
                    if (source.subpixelMorphologicalAntialiasing != null && layer.subpixelMorphologicalAntialiasing != null)
                        layer.subpixelMorphologicalAntialiasing.quality = source.subpixelMorphologicalAntialiasing.quality;
                }

                PostProcessLayer.Antialiasing mode;
                if (forcedMode >= 0) mode = (PostProcessLayer.Antialiasing)forcedMode;
                else
                {
                    mode = source != null ? source.antialiasingMode : PostProcessLayer.Antialiasing.None;
                    if (mode == PostProcessLayer.Antialiasing.TemporalAntialiasing)
                        mode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
                }
                if (layer.antialiasingMode != mode)
                {
                    layer.antialiasingMode = mode;
                    if (mode == PostProcessLayer.Antialiasing.TemporalAntialiasing) layer.ResetHistory();
                }
                if (source != null && source.temporalAntialiasing != null && layer.temporalAntialiasing != null && forcedMode < 0)
                    layer.temporalAntialiasing.sharpness = source.temporalAntialiasing.sharpness;

                bool enabled = On && (source == null || source.enabled);
                if (layer.enabled != enabled) layer.enabled = enabled;
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.LoggerInstance.LogWarning("VR post-processing failed, left off: " + e);
                if (layer != null) layer.enabled = false;
            }
        }
    }
}
