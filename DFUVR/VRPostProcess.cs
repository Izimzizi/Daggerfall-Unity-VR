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
    // sprites (trees and the like), which MSAA can't. The Debug page can switch it off and pick the
    // post-process anti-aliasing for comparing (not saved).
    public static class VRPostProcess
    {
        static readonly AccessTools.FieldRef<PostProcessLayer, PostProcessResources> resourcesRef =
            AccessTools.FieldRefAccess<PostProcessLayer, PostProcessResources>("m_Resources");

        public static bool On = true;

        // Debug page: -1 = DFU's choice, else the PostProcessLayer.Antialiasing to use
        static int forcedMode = -1;

        static PostProcessLayer layer;
        static bool failed;

        public static string Name
        {
            get
            {
                if (!On) return "Post FX: Off";
                string mode = layer != null ? ShortName(layer.antialiasingMode) : "-";
                return "Post AA: " + (forcedMode < 0 ? "DFU's (" + mode + ")" : mode);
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

        // DFU's, None, FXAA, SMAA, TAA (to try it: it smears with head movement), then off altogether, then back to DFU's
        public static void Next()
        {
            if (!On) { On = true; forcedMode = -1; }
            else if (forcedMode < 0) forcedMode = (int)PostProcessLayer.Antialiasing.None;
            else if (forcedMode == (int)PostProcessLayer.Antialiasing.None) forcedMode = (int)PostProcessLayer.Antialiasing.FastApproximateAntialiasing;
            else if (forcedMode == (int)PostProcessLayer.Antialiasing.FastApproximateAntialiasing) forcedMode = (int)PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
            else if (forcedMode == (int)PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing) forcedMode = (int)PostProcessLayer.Antialiasing.TemporalAntialiasing;
            else On = false;
            Sync(Var.VRCamera, Camera.main != Var.VRCamera ? Camera.main : null);
            Plugin.LoggerInstance.LogInfo("VR post-processing: " + Name);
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
