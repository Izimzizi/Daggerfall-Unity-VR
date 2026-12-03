using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace DFUVR
{
    // Alpha-to-coverage for Daggerfall's world sprites (trees, plants, people and other billboards). DFU's
    // sprite shaders cut their outline out by alpha test, which MSAA can't smooth; the mod's versions
    // (shaders/ in the repo, built into AssetBundles/dfuvrshaders) let MSAA smooth it like geometry. They only
    // work forward with MSAA, so while the headset renders that way (and SpriteAA is on) every material on one
    // of DFU's sprite shaders is switched to the mod's, and back to DFU's otherwise. Checked from
    // Antialiasing.Apply, once a second; materials are looked for every few seconds, since DFU makes them as
    // the world streams in.
    public static class VRShaders
    {
        const string BundleName = "dfuvrshaders";
        const float ScanInterval = 3f;
        static readonly string[] Names = { "Billboard", "BillboardBatch", "BillboardBatchNoShadows" };

        // The settings window's Graphics section (Settings.txt line 16, Antialiasing.Options)
        public static bool SpriteAA = true;

        static bool loaded;
        static readonly Dictionary<Shader, Shader> toVR = new Dictionary<Shader, Shader>();
        static readonly Dictionary<Shader, Shader> toGame = new Dictionary<Shader, Shader>();
        static bool active;
        static readonly HashSet<string> Described = new HashSet<string>();
        static float nextScan;

        public static bool Available { get { Load(); return toVR.Count > 0; } }

        public static string Name
        {
            get
            {
                if (!Available) return "Missing";
                return !SpriteAA ? "Off" : active ? "On" : "On (n/a)";
            }
        }

        public static void Toggle()
        {
            SpriteAA = !SpriteAA;
            nextScan = 0f;
            Update(Antialiasing.ForwardWithMsaa);
            Var.SaveOptions();
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            string path = Path.Combine(Path.Combine(Paths.PluginPath, "AssetBundles"), BundleName);
            if (!File.Exists(path)) { Plugin.LoggerInstance.LogInfo("No " + BundleName + " bundle: sprites keep DFU's shaders"); return; }
            try
            {
                AssetBundle bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null) return;
                foreach (string name in Names)
                {
                    Shader game = Shader.Find("Daggerfall/" + name);
                    Shader vr = bundle.LoadAsset<Shader>("DFUVR_" + name);
                    if (vr == null)
                        foreach (Shader s in bundle.LoadAllAssets<Shader>())
                            if (s.name == "DFUVR/" + name) vr = s;
                    if (game == null || vr == null || !vr.isSupported)
                    {
                        Plugin.LoggerInstance.LogWarning("Sprite shader " + name + ": " + (game == null ? "DFU's not found" : vr == null ? "not in the bundle" : "not supported"));
                        continue;
                    }
                    toVR[game] = vr;
                    toGame[vr] = game;
                }
                Plugin.LoggerInstance.LogInfo("Sprite shaders loaded: " + toVR.Count + " of " + Names.Length);
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Sprite shaders: " + e.Message);
            }
        }

        // From Antialiasing.Apply: on while the VR camera renders forward with MSAA
        public static void Update(bool forwardWithMsaa)
        {
            Load();
            if (toVR.Count == 0) return;
            bool want = SpriteAA && forwardWithMsaa;
            if (want == active && Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + ScanInterval;
            if (want != active) Plugin.LoggerInstance.LogInfo("Sprite alpha-to-coverage " + (want ? "on" : "off"));
            active = want;
            Dictionary<Shader, Shader> map = want ? toVR : toGame;
            int switched = 0, described = 0;
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                Shader to;
                if (material != null && material.shader != null && map.TryGetValue(material.shader, out to))
                {
                    int queue = material.renderQueue;
                    bool ownQueue = queue != material.shader.renderQueue;
                    material.shader = to;
                    // A queue DFU set itself stays; otherwise the shader's own
                    if (ownQueue) material.renderQueue = queue;
                    switched++;
                    // What the sprites' pictures are like (mipmaps matter for distant shimmer)
                    Texture texture = material.mainTexture;
                    if (want && texture != null && described < 6 && Described.Add(texture.name))
                    {
                        described++;
                        Plugin.LoggerInstance.LogInfo("Sprite texture " + texture.name + " (" + to.name + "): " + texture.width + "x" + texture.height +
                            ", " + texture.filterMode + ", aniso " + texture.anisoLevel +
                            (texture is Texture2D ? ", " + ((Texture2D)texture).mipmapCount + " mips" : ""));
                    }
                }
            }
            if (switched > 0) Plugin.LoggerInstance.LogDebug("Sprite shaders switched on " + switched + " materials");
        }
    }
}
