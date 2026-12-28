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
    //
    // DFU's single-sprite shader (Billboard: enemies, people, loose flats) also gets a motion-vector pass cut
    // out like the sprite: without one Unity writes the whole quad, so temporal anti-aliasing moved the wall
    // seen through a moving enemy's transparent corners with it, and it seemed to bend. So that shader is
    // switched while the post-process anti-aliasing is temporal too (VRPostProcess.Temporal; DLSS would need
    // the same), with _DFUVRCoverage off when alpha-to-coverage isn't wanted.
    //
    // The batch shaders (trees, plants, rocks: BillboardBatch, BillboardBatchNoShadows) are switched whenever any
    // of that applies, or the trees face the player (TreesFaceYou), or the anti-aliasing is temporal: DFU's turn
    // every sprite with the head's turning, which in VR rocks every tree with each small turn; the mod's turn
    // them towards the head's position (_DFUVRHeadPos, set before the VR camera culls). They also have a
    // ShadowCaster pass that turns and cuts out the sprite, which draws the camera's depth texture: DFU's
    // no-shadows one has none (its fallback's doesn't turn the sprites), so with DFU's nature shadows off the
    // trees were missing from the depth TAA and DLAA reproject by, and swayed toward and away with each step.
    // That pass draws only depth, never a light's shadow map, so they still cast no shadows.
    public static class VRShaders
    {
        const string BundleName = "dfuvrshaders";
        const float ScanInterval = 3f;
        static readonly string[] Names = { "Billboard", "BillboardBatch", "BillboardBatchNoShadows" };

        // The settings window's Graphics section (Settings.txt line 16, Antialiasing.Options)
        public static bool SpriteAA = true;

        // Sprites turn towards the head's position, not with its turning (Settings.txt line 17, the settings window's
        // Display section, Sprites Face You): the batched ones (trees, plants, rocks) in the mod's shaders, the single
        // ones (flats, enemies, townspeople) in SpritesFaceYou's postfixes
        public static bool TreesFaceYou = true;

        public static void SetTreesFaceYou(bool on)
        {
            TreesFaceYou = on;
            nextScan = 0f;
            Update(Antialiasing.ForwardWithMsaa);
        }

        static readonly int HeadPosId = Shader.PropertyToID("_DFUVRHeadPos");
        static readonly int FrameId = Shader.PropertyToID("_DFUVRFrame");
        static bool hooked;

        // The head's position for the batch shaders, set as the VR camera culls (the centre between the eyes, so
        // both eyes and its shadows share it; other cameras don't touch it, since multi-pass may draw the right
        // eye after them)
        static void OnPreCull(Camera camera)
        {
            if (camera == null || camera != Var.VRCamera) return;
            Vector3 head = camera.transform.position;
            Shader.SetGlobalVector(HeadPosId, new Vector4(head.x, head.y, head.z, TreesFaceYou ? 1f : 0f));
            // The dithered coverage's threshold changes every frame (Coverage.cginc)
            Shader.SetGlobalFloat(FrameId, Time.frameCount % 64);
        }
        // TEMPORARY (the settings window's Debug page): logs every shader drawn into the opaque queues (up to
        // 2500, what the depth texture and motion vectors hold) by an active renderer, with how many renderers use it,
        // their layers, and whether the shader's own subshader has a ShadowCaster pass (the pass Unity draws the
        // forward depth texture with; without one it comes from the fallback, or the object is missing from depth)
        public static void LogShaders()
        {
            var seen = new Dictionary<string, int>();
            var layers = new Dictionary<string, HashSet<string>>();
            foreach (Renderer renderer in Object.FindObjectsOfType<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader == null || material.renderQueue > 2500) continue;
                    string key = material.shader.name + " (queue " + material.renderQueue + ", "
                        + (material.FindPass("SHADOWCASTER") >= 0 ? "own ShadowCaster" : "no ShadowCaster of its own") + ")";
                    int count;
                    seen.TryGetValue(key, out count);
                    seen[key] = count + 1;
                    HashSet<string> names;
                    if (!layers.TryGetValue(key, out names)) layers[key] = names = new HashSet<string>();
                    names.Add(LayerMask.LayerToName(renderer.gameObject.layer));
                }
            }
            Plugin.LoggerInstance.LogInfo("Shaders in the opaque queues: " + seen.Count);
            foreach (var pair in seen)
                Plugin.LoggerInstance.LogInfo("  " + pair.Key + ": " + pair.Value + " renderers, layers "
                    + string.Join(", ", new List<string>(layers[pair.Key]).ToArray()));
        }

        static bool loaded;
        static readonly Dictionary<Shader, Shader> toVR = new Dictionary<Shader, Shader>();
        static readonly Dictionary<Shader, Shader> toGame = new Dictionary<Shader, Shader>();
        static bool active, motionActive, batchesActive;
        // _DFUVRCoverage: 0 alpha test, 1 alpha-to-coverage with MSAA, 2 dithered coverage for TAA/DLAA without MSAA
        static int mode;
        static Shader billboard;
        static Shader uiDepth;

        // DFUVR/UIDepth: drawn like UI/Default, then writes depth where the picture isn't see-through, so the menu
        // laser is hidden behind the VR menus; null without the bundle
        public static Shader UIDepth { get { Load(); return uiDepth; } }

        // A material for a VR menu picture: UIDepth, or UI/Default (no depth) without the bundle
        public static Material MenuMaterial(string name, int queue)
        {
            Shader shader = UIDepth ?? Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
            if (shader == null) return null;
            return new Material(shader) { name = name, renderQueue = queue };
        }

        static Shader solidUI;

        // DFUVR/SolidUI: opaque, depth-writing, the texture tinted by vertex colour, alpha below _Cutoff cut out.
        // The 3D menus' raised parts use it so nothing behind them shows through; null without the bundle.
        public static Shader SolidUI { get { Load(); return solidUI; } }

        // The automaps' hologram (AutomapHologram): its models and markers, the town's ground, its beams of light; the
        // light it stands in, its globe's glass and the stone of the console that makes it (AutomapConsole). Null without the bundle, and the
        // maps stay flat then
        static Shader hologram, hologramGround, hologramGlow, hologramBeam, hologramShell, consoleStone, chalk;
        public static Shader Hologram { get { Load(); return hologram; } }
        public static Shader HologramGround { get { Load(); return hologramGround; } }
        public static Shader HologramGlow { get { Load(); return hologramGlow; } }
        public static Shader HologramBeam { get { Load(); return hologramBeam; } }
        public static Shader HologramShell { get { Load(); return hologramShell; } }
        public static Shader ConsoleStone { get { Load(); return consoleStone; } }
        // What's written in chalk (ChalkSheet)
        public static Shader Chalk { get { Load(); return chalk; } }

        // A material with it (renderQueue as given), or with fallback when it's missing
        public static Material SolidMaterial(string name, int queue, float cutoff, string fallback)
        {
            Shader shader = SolidUI;
            if (shader == null) shader = Shader.Find(fallback) ?? Shader.Find("Sprites/Default");
            Material m = new Material(shader) { name = name, renderQueue = queue };
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
            return m;
        }
        static readonly HashSet<string> Described = new HashSet<string>();
        static float nextScan;

        public static bool Available { get { Load(); return toVR.Count > 0; } }

        public static string Name
        {
            get
            {
                if (!Available) return "Missing";
                return !SpriteAA ? "Off" : mode == 1 ? "On" : mode == 2 ? "On (dither)" : "On (n/a)";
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
                    if (name == "Billboard") billboard = game;
                }
                foreach (Shader s in bundle.LoadAllAssets<Shader>())
                {
                    if (s.name == "DFUVR/UIDepth" && s.isSupported) uiDepth = s;
                    if (s.name == "DFUVR/SolidUI" && s.isSupported) solidUI = s;
                    if (s.name == "DFUVR/Hologram" && s.isSupported) hologram = s;
                    if (s.name == "DFUVR/HologramGround" && s.isSupported) hologramGround = s;
                    if (s.name == "DFUVR/HologramBeam" && s.isSupported) hologramBeam = s;
                    if (s.name == "DFUVR/HologramShell" && s.isSupported) hologramShell = s;
                    if (s.name == "DFUVR/ConsoleStone" && s.isSupported) consoleStone = s;
                    if (s.name == "DFUVR/Chalk" && s.isSupported) chalk = s;
                    if (s.name == "DFUVR/HologramGlow" && s.isSupported) hologramGlow = s;
                }
                Plugin.LoggerInstance.LogInfo("Sprite shaders loaded: " + toVR.Count + " of " + Names.Length
                    + (uiDepth != null ? ", menu depth shader too" : ", no menu depth shader (the laser shows through menus)")
                    + (solidUI != null ? ", solid menu shader too" : ", no solid menu shader (menus' raised parts may show through)")
                    + (hologram != null ? ", hologram shaders too" : ", no hologram shaders (the automaps stay flat)"));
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
            if (!hooked)
            {
                Camera.onPreCull += OnPreCull;
                hooked = true;
            }
            bool temporal = VRPostProcess.Temporal;
            // Without MSAA (DLAA turns it off on the world) the coverage is dithered, which only TAA/DLAA averages
            int wantMode = !SpriteAA ? 0 : forwardWithMsaa ? 1 : temporal ? 2 : 0;
            bool coverage = wantMode != 0;
            // Single sprites' own motion-vector pass (cut out and depth-tested) in place of Unity's whole-quad one
            bool motion = temporal;
            bool batches = coverage || temporal || TreesFaceYou;
            if (wantMode == mode && motion == motionActive && batches == batchesActive && Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + ScanInterval;
            if (wantMode != mode) Plugin.LoggerInstance.LogInfo("Sprite alpha-to-coverage " + (wantMode == 1 ? "on" : wantMode == 2 ? "on, dithered for temporal AA" : "off"));
            mode = wantMode;
            if (motion != motionActive) Plugin.LoggerInstance.LogInfo("Sprite motion vectors " + (motion ? "on" : "off"));
            if (batches != batchesActive) Plugin.LoggerInstance.LogInfo("Tree shaders: " + (batches ? "the mod's" + (TreesFaceYou ? ", facing the player" : "") : "DFU's"));
            active = coverage;
            motionActive = motion;
            batchesActive = batches;
            bool want = coverage;
            int switched = 0, described = 0;
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material == null || material.shader == null) continue;
                Shader game;
                if (!toGame.TryGetValue(material.shader, out game))
                {
                    if (!toVR.ContainsKey(material.shader)) continue;
                    game = material.shader;
                }
                bool useVR = coverage || (game == billboard ? motion : batches);
                if (useVR && material.HasProperty("_DFUVRCoverage")) material.SetFloat("_DFUVRCoverage", wantMode);
                Shader to = useVR ? toVR[game] : game;
                if (material.shader != to)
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
