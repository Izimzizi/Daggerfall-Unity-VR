using System.Collections.Generic;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using UnityEngine;

namespace DFUVR
{
    // Draws the VR menus after the VR camera's post-processing, so temporal anti-aliasing doesn't smear them.
    //
    // The menus (the game panel and its 3D keys and voxels, the world menus, the laser, the wrist HUD and the
    // toast) are transparent, don't write depth and move with the head and hands, so TAA reprojects them with
    // the depth of the world behind them and they ghost. While the VR camera's post-process anti-aliasing is
    // temporal (VRPostProcess.Temporal; DLSS/DLAA would be too), they're moved to a layer of their own
    // (DFU's ModReservedLayer), which the VR camera stops drawing, and a second camera drawing only that layer
    // (this one, beside the VR camera under the same parent, so XR tracks it the same way) renders after it:
    // same eyes, higher depth, clears depth only, forward with the same MSAA, no post-processing.
    //
    // It starts from a cleared depth buffer (the VR camera's post-processing renders through its own target,
    // so its depth isn't there), so the menus draw over the world. The hands are drawn by the VR camera as
    // always, and while a menu is open (HandContact.SolvePanels' condition) they're also put on a second
    // layer this camera draws too, so a hand in front of a panel stays in front of it and one behind it goes
    // behind. Both layers' collisions are copied from the Default layer, and the hands are only moved while a
    // menu is open, so physics (weapon hits, climbing) doesn't change.
    //
    // With any other post-process choice this camera is off and every object is back on its own layer.
    // Anything new drawn as part of a menu: UICamera.AddUI on its root; drawn on a hand: under HandContact.Holder.
    public class UICamera : MonoBehaviour
    {
        public static int UILayer = -1, HandsLayer = -1;
        static bool layersTried;

        static readonly List<GameObject> uiRoots = new List<GameObject>();
        static readonly List<GameObject> handRoots = new List<GameObject>();

        // Clip planes in the player's own metres (times the world scale)
        const float NearPlane = 0.05f, FarPlane = 20f;

        static UICamera instance;
        static bool wanted;
        Camera cam;

        // Everything under root (now and later) is part of the menus
        public static void AddUI(GameObject root)
        {
            if (root != null && !uiRoots.Contains(root)) uiRoots.Add(root);
        }

        // Everything under root is drawn on a hand
        public static void AddHand(GameObject root)
        {
            if (root != null && !handRoots.Contains(root)) handRoots.Add(root);
        }

        // The menus are drawn after post-processing now
        public static bool Active { get { return instance != null && instance.cam != null && instance.cam.enabled; } }

        // From Antialiasing.Apply (once a second) and when the post-process choice changes
        public static void Sync(Camera main, bool on)
        {
            wanted = on;
            if (instance == null)
            {
                if (!on || main == null || !ReserveLayers()) return;
                GameObject go = new GameObject("VRUICamera");
                go.transform.SetParent(main.transform.parent, false);
                Camera camera = go.AddComponent<Camera>();
                camera.enabled = false;
                instance = go.AddComponent<UICamera>();
                instance.cam = camera;
                Plugin.LoggerInstance.LogInfo("Menus get their own camera after post-processing (layers " +
                    UILayer + " and " + HandsLayer + " for the hands)");
            }
            instance.Tick();
        }

        static bool ReserveLayers()
        {
            if (layersTried) return UILayer >= 0 && HandsLayer >= 0;
            layersTried = true;
            UILayer = Reserve();
            HandsLayer = Reserve();
            if (UILayer < 0 || HandsLayer < 0 || UILayer == HandsLayer)
            {
                Plugin.LoggerInstance.LogWarning("No free layers for the menus' camera; menus stay in the VR camera");
                UILayer = HandsLayer = -1;
                return false;
            }
            // Collide like the Default layer, where these objects come from
            for (int i = 0; i < 32; i++)
            {
                Physics.IgnoreLayerCollision(UILayer, i, Physics.GetIgnoreLayerCollision(0, i));
                Physics.IgnoreLayerCollision(HandsLayer, i, Physics.GetIgnoreLayerCollision(0, i));
            }
            return true;
        }

        // A layer DFU keeps for mods, else the highest unnamed one
        static int Reserve()
        {
            try
            {
                ModReservedLayer reserved = ModReservedLayer.Request();
                if (reserved != null) return reserved.Layer;
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("ModReservedLayer: " + e.Message);
            }
            for (int i = 31; i >= 8; i--)
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i)) && i != UILayer) return i;
            return -1;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            RestoreAll();
        }

        void LateUpdate()
        {
            Tick();
        }

        void Tick()
        {
            Camera main = Var.VRCamera;
            if (!wanted || main == null || UILayer < 0)
            {
                if (cam.enabled)
                {
                    cam.enabled = false;
                    RestoreAll();
                    if (main != null) main.cullingMask |= 1 << UILayer;
                    Plugin.LoggerInstance.LogInfo("Menus drawn by the VR camera again");
                }
                return;
            }

            Configure(cam, main);

            // Hands with the menus while one is open (HandContact.SolvePanels' condition)
            bool hands = VRUIInput.IsUIOpen() || WorldMenu.AnyOpen || VRSettingsWindow.Blocking;
            Sweep(hands);

            int uiBit = 1 << UILayer, handsBit = 1 << HandsLayer;
            int mainMask = (main.cullingMask & ~uiBit) | handsBit;
            if (main.cullingMask != mainMask) main.cullingMask = mainMask;
            int mask = uiBit | (hands ? handsBit : 0);
            if (cam.cullingMask != mask) cam.cullingMask = mask;
            if (!cam.enabled)
            {
                cam.enabled = true;
                Plugin.LoggerInstance.LogInfo("Menus drawn after the VR camera's post-processing");
            }
        }

        // Each setting only when it differs: assigning them every frame (the eyes it renders, at least) made
        // Unity drop the world menus' canvases from some frames, so the settings window's buttons and track,
        // the keyboard and the panel's banner flickered and showed the world through them
        static void Configure(Camera c, Camera main)
        {
            if (c.transform.parent != main.transform.parent) c.transform.SetParent(main.transform.parent, false);
            if (c.stereoTargetEye != StereoTargetEyeMask.Both) c.stereoTargetEye = StereoTargetEyeMask.Both;
            if (c.clearFlags != CameraClearFlags.Depth) c.clearFlags = CameraClearFlags.Depth;
            float depth = main.depth + 1f;
            if (c.depth != depth) c.depth = depth;
            // Only near things: menus are within arm's reach, and the world's far plane (kilometres) would leave
            // the depth buffer too coarse at arm's length for keys a few millimetres off the plate under them
            float scale = Mathf.Max(0.1f, Var.worldScale);
            if (c.nearClipPlane != NearPlane * scale) c.nearClipPlane = NearPlane * scale;
            if (c.farClipPlane != FarPlane * scale) c.farClipPlane = FarPlane * scale;
            if (c.renderingPath != RenderingPath.Forward) c.renderingPath = RenderingPath.Forward;
            if (!c.allowMSAA) c.allowMSAA = true;
            // Straight into the eye texture
            if (c.allowHDR) c.allowHDR = false;
            if (c.forceIntoRenderTexture) c.forceIntoRenderTexture = false;
            if (c.useOcclusionCulling) c.useOcclusionCulling = false;
        }

        // Layers changed, with what they were, so they can go back
        static readonly Dictionary<GameObject, int> original = new Dictionary<GameObject, int>();
        static readonly HashSet<GameObject> seen = new HashSet<GameObject>();
        static readonly List<Transform> scratch = new List<Transform>();
        static readonly List<GameObject> back = new List<GameObject>();

        static void Sweep(bool hands)
        {
            seen.Clear();
            Apply(uiRoots, UILayer);
            if (hands) Apply(handRoots, HandsLayer);
            // Whatever left its root (a weapon put away) or isn't wanted now goes back
            back.Clear();
            foreach (KeyValuePair<GameObject, int> pair in original)
                if (!seen.Contains(pair.Key)) back.Add(pair.Key);
            foreach (GameObject go in back)
            {
                if (go != null && (go.layer == UILayer || go.layer == HandsLayer)) go.layer = original[go];
                original.Remove(go);
            }
        }

        static void Apply(List<GameObject> roots, int layer)
        {
            for (int r = roots.Count - 1; r >= 0; r--)
            {
                GameObject root = roots[r];
                if (root == null) { roots.RemoveAt(r); continue; }
                root.GetComponentsInChildren(true, scratch);
                foreach (Transform t in scratch)
                {
                    GameObject go = t.gameObject;
                    if (!seen.Add(go)) continue;
                    if (go.layer == layer) continue;
                    if (!original.ContainsKey(go)) original[go] = go.layer;
                    go.layer = layer;
                }
            }
        }

        static void RestoreAll()
        {
            foreach (KeyValuePair<GameObject, int> pair in original)
                if (pair.Key != null && (pair.Key.layer == UILayer || pair.Key.layer == HandsLayer))
                    pair.Key.layer = pair.Value;
            original.Clear();
        }
    }
}
