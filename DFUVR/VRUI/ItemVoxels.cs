using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Part of the 3D menus (Panel3D): item slots aren't buttons to press, so they stay flat, and the
    // item in each one stands out of it as voxels instead, like the held pixel-art weapons. Each opaque
    // pixel of the item's picture becomes a column toward the viewer: the front is the picture itself,
    // the sides take each edge pixel's colour, shaded as if lit from above. DFU's own flat drawing of
    // the picture is skipped while its voxels show (HideVoxelIconsPatch), so it isn't seen doubled.
    //
    // Item slots are the buttons of every ItemListScroller (inventory, shops, loot, the wagon) and the
    // inventory window's accessory slots (amulets, rings...).
    //
    // How items show is chosen on the VR settings window's 3D Items page (Settings.txt line 12): a drop
    // shadow on the slot, sides shaded darker toward their base, and the item pointed at swaying.
    class ItemVoxels
    {
        // Panels DFU shouldn't draw this frame: their voxels stand in for them
        internal static readonly HashSet<Panel> Hidden = new HashSet<Panel>();

        public static bool Shadow = true, Sway = true;
        static bool shading = true;
        public static bool Shading
        {
            get { return shading; }
            set
            {
                if (shading == value) return;
                shading = value;
                ClearMeshes();
            }
        }

        // Settings.txt line 12: the options that are on, comma separated
        public static string Options
        {
            get
            {
                var on = new List<string>();
                if (Shadow) on.Add("shadow");
                if (Sway) on.Add("sway");
                if (Shading) on.Add("shading");
                return on.Count > 0 ? string.Join(",", on.ToArray()) : "none";
            }
            set
            {
                var on = new HashSet<string>();
                foreach (string part in (value ?? "").Split(','))
                    on.Add(part.Trim().ToLowerInvariant());
                Shadow = on.Contains("shadow");
                Sway = on.Contains("sway");
                Shading = on.Contains("shading");
            }
        }

        // Effects, in metres, degrees and seconds
        // How quickly the sway starts and stops
        const float SwayFade = 4f;
        const float SwayAngle = 8f, SwaySpeed = 2f;
        const float ShadowAlpha = 0.45f;
        // How dark a side is at its base with Shading (1 at the front)
        const float BaseShade = 0.4f;

        static readonly FieldInfo scrollerButtons = AccessTools.Field(typeof(ItemListScroller), "itemButtons");
        static readonly FieldInfo scrollerIcons = AccessTools.Field(typeof(ItemListScroller), "itemIconPanels");
        static readonly Dictionary<System.Type, FieldInfo[]> windowFields = new Dictionary<System.Type, FieldInfo[]>();

        // Columns stand out this many of the picture's pixels, within these limits (metres)
        const float DepthPixels = 4f;
        const float MinDepth = 0.005f, MaxDepth = 0.012f;
        // Pictures larger than this (replacement art) aren't extruded
        const int MaxPixels = 256 * 256;

        static readonly Color TopSide = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color LeftSide = new Color(0.72f, 0.72f, 0.72f, 1f);
        static readonly Color RightSide = new Color(0.5f, 0.5f, 0.5f, 1f);
        static readonly Color BottomSide = new Color(0.38f, 0.38f, 0.38f, 1f);

        // One voxel mesh and material per item picture (DFU caches the pictures, so they're shared)
        static readonly Dictionary<Texture2D, Mesh> meshes = new Dictionary<Texture2D, Mesh>();
        static readonly Dictionary<Texture2D, Material> materials = new Dictionary<Texture2D, Material>();
        static readonly Dictionary<Texture2D, Material> shadowMaterials = new Dictionary<Texture2D, Material>();
        static Shader shader;
        static Mesh shadowQuad;

        // An item: a pivot at the picture's centre on the panel's face (it sways), the voxels
        // under it, and the shadow on the slot
        class Icon
        {
            public GameObject pivot, voxels, shadow;
            public MeshFilter filter;
            public MeshRenderer renderer, shadowRenderer;
            public float sway;
            public bool used;
        }

        readonly Transform root;
        readonly Dictionary<Panel, Icon> icons = new Dictionary<Panel, Icon>();
        readonly List<Panel> found = new List<Panel>();
        readonly List<Panel> stale = new List<Panel>();
        public readonly HashSet<Button> FlatButtons = new HashSet<Button>();
        // The ItemListScrollers' slots: their buttons cover their whole cell, the slot picture's bevelled
        // frame included (the accessory slots' buttons sit inside theirs)
        public readonly HashSet<Button> ListButtons = new HashSet<Button>();
        // How far an item picture stands out from the panel's face (metres): its slot's surface
        public System.Func<Panel, float> Lift;

        public ItemVoxels(Transform root)
        {
            this.root = root;
        }

        // Finds the window's item slots (they're then left flat) and their pictures
        public void Begin(UserInterfaceWindow window)
        {
            FlatButtons.Clear();
            ListButtons.Clear();
            found.Clear();
            FieldInfo[] fields;
            System.Type type = window.GetType();
            if (!windowFields.TryGetValue(type, out fields))
            {
                fields = new[] { FindField(type, "accessoryButtons"), FindField(type, "accessoryIconPanels") };
                windowFields[type] = fields;
            }
            if (fields[0] != null && fields[1] != null)
                AddSlots(fields[0].GetValue(window) as Button[], fields[1].GetValue(window) as Panel[]);
            FindScrollers(window.ParentPanel);
        }

        static FieldInfo FindField(System.Type type, string name)
        {
            for (System.Type t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                FieldInfo field = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        void FindScrollers(Panel panel)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                ItemListScroller scroller = child as ItemListScroller;
                if (scroller != null && scrollerButtons != null && scrollerIcons != null)
                {
                    Button[] buttons = scrollerButtons.GetValue(scroller) as Button[];
                    AddSlots(buttons, scrollerIcons.GetValue(scroller) as Panel[]);
                    if (buttons != null)
                        foreach (Button button in buttons)
                            if (button != null) ListButtons.Add(button);
                }
                Panel inner = child as Panel;
                if (inner != null && !(child is Button)) FindScrollers(inner);
            }
        }

        void AddSlots(Button[] buttons, Panel[] pictures)
        {
            if (buttons != null)
                foreach (Button button in buttons)
                    if (button != null) FlatButtons.Add(button);
            if (pictures != null)
                foreach (Panel picture in pictures)
                    if (picture != null) found.Add(picture);
        }

        public delegate bool ToRootFunc(float x, float y, out Vector3 point, out Vector2 uv);

        // Places the voxels of every shown item picture
        public void Update(ToRootFunc toRoot)
        {
            foreach (Icon icon in icons.Values) icon.used = false;
            foreach (Panel picture in found)
                UpdatePicture(picture, toRoot);
            stale.Clear();
            foreach (KeyValuePair<Panel, Icon> pair in icons)
            {
                if (pair.Value.used) continue;
                DestroyIcon(pair.Value);
                stale.Add(pair.Key);
            }
            foreach (Panel picture in stale) icons.Remove(picture);
        }

        public void Clear()
        {
            foreach (Icon icon in icons.Values)
                DestroyIcon(icon);
            icons.Clear();
        }

        void UpdatePicture(Panel picture, ToRootFunc toRoot)
        {
            Texture2D texture = picture.BackgroundTexture;
            if (texture == null || !picture.Enabled || (picture.Parent != null && !picture.Parent.Enabled)) return;
            Mesh mesh = VoxelMesh(texture);
            if (mesh == null) return;

            // The picture's drawn area: scaled to fit the panel, keeping its shape
            Rect r = picture.Rectangle;
            if (r.width <= 0f || r.height <= 0f) return;
            float aspect = (float)texture.width / texture.height;
            Rect fit = r.width / r.height > aspect
                ? new Rect(r.x + (r.width - r.height * aspect) / 2f, r.y, r.height * aspect, r.height)
                : new Rect(r.x, r.y + (r.height - r.width / aspect) / 2f, r.width, r.width / aspect);

            Vector3 topLeft, bottomRight;
            Vector2 uv;
            if (!toRoot(fit.xMin, fit.yMin, out topLeft, out uv) | !toRoot(fit.xMax, fit.yMax, out bottomRight, out uv))
                return;

            Icon icon;
            if (!icons.TryGetValue(picture, out icon) || icon.pivot == null)
            {
                icon = NewIcon(picture);
                icons[picture] = icon;
            }
            icon.used = true;
            icon.filter.sharedMesh = mesh;
            icon.renderer.sharedMaterial = VoxelMaterial(texture);

            float width = bottomRight.x - topLeft.x, height = topLeft.y - bottomRight.y;
            float size = Mathf.Max(Mathf.Abs(width), Mathf.Abs(height));
            float pixel = Mathf.Abs(width) / texture.width;
            float depth = Mathf.Clamp(pixel * DepthPixels, MinDepth, MaxDepth);
            Vector3 centre = new Vector3((topLeft.x + bottomRight.x) / 2f, (topLeft.y + bottomRight.y) / 2f, topLeft.z - (Lift != null ? Lift(picture) : 0f));

            // Pointed at: the laser's or fingertip's cursor is on its slot
            Rect slot = picture.Parent is Button ? picture.Parent.Rectangle : r;
            bool hovered = VRUIInput.Active && slot.Contains(VRUIInput.Cursor);
            float dt = Time.unscaledDeltaTime;

            icon.sway = Mathf.MoveTowards(icon.sway, Sway && hovered ? 1f : 0f, SwayFade * dt);
            Quaternion rotation = Quaternion.Euler(0f, icon.sway * SwayAngle * Mathf.Sin(Time.unscaledTime * SwaySpeed), 0f);

            // Turned, it's lifted enough that no corner goes behind the panel's face
            float angle = Quaternion.Angle(Quaternion.identity, rotation);
            float raised = 0.5f * size * Mathf.Sin(Mathf.Min(angle, 89f) * Mathf.Deg2Rad);

            Transform pivot = icon.pivot.transform;
            pivot.localPosition = centre - new Vector3(0f, 0f, raised);
            pivot.localRotation = rotation;
            // The mesh is a unit square (x right, y up, from its bottom-left corner) whose columns reach
            // from z 0 to -1
            Transform voxels = icon.voxels.transform;
            voxels.localPosition = new Vector3(-width / 2f, -height / 2f, 0f);
            voxels.localRotation = Quaternion.identity;
            voxels.localScale = new Vector3(width, height, depth);

            // The shadow lies on the slot, down and to the right, further the higher the item is
            icon.shadow.SetActive(Shadow);
            if (Shadow)
            {
                icon.shadowRenderer.sharedMaterial = ShadowMaterial(texture);
                float offset = 0.001f + 0.25f * depth + 0.6f * raised;
                Transform shadow = icon.shadow.transform;
                shadow.localPosition = new Vector3(centre.x + offset, centre.y - offset, centre.z - 0.0003f);
                shadow.localRotation = Quaternion.identity;
                shadow.localScale = new Vector3(width, height, 1f);
            }
            Hidden.Add(picture);
        }

        Icon NewIcon(Panel picture)
        {
            Icon icon = new Icon();
            icon.pivot = new GameObject("Item");
            icon.pivot.transform.SetParent(root, false);
            icon.voxels = new GameObject("Voxels");
            icon.voxels.transform.SetParent(icon.pivot.transform, false);
            icon.filter = icon.voxels.AddComponent<MeshFilter>();
            icon.renderer = icon.voxels.AddComponent<MeshRenderer>();
            icon.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            icon.renderer.receiveShadows = false;

            icon.shadow = new GameObject("Item Shadow");
            icon.shadow.transform.SetParent(root, false);
            icon.shadow.AddComponent<MeshFilter>().sharedMesh = ShadowQuad();
            icon.shadowRenderer = icon.shadow.AddComponent<MeshRenderer>();
            icon.shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            icon.shadowRenderer.receiveShadows = false;

            return icon;
        }

        static void DestroyIcon(Icon icon)
        {
            if (icon.pivot != null) Object.Destroy(icon.pivot);
            if (icon.shadow != null) Object.Destroy(icon.shadow);
        }

        static Mesh ShadowQuad()
        {
            if (shadowQuad != null) return shadowQuad;
            shadowQuad = new Mesh { name = "Item Shadow" };
            shadowQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) };
            shadowQuad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            shadowQuad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            shadowQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            shadowQuad.RecalculateBounds();
            return shadowQuad;
        }

        static Shader UIShader()
        {
            if (shader == null)
            {
                shader = Shader.Find("UI/Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
            }
            return shader;
        }

        // The item's outline in translucent black, on the slot (before the voxels)
        static Material ShadowMaterial(Texture2D texture)
        {
            Material material;
            if (shadowMaterials.TryGetValue(texture, out material) && material != null) return material;
            material = new Material(UIShader()) { name = "DFUVR Item Shadow", renderQueue = 3001, mainTexture = Smooth(texture) };
            material.color = new Color(0f, 0f, 0f, ShadowAlpha);
            shadowMaterials[texture] = material;
            return material;
        }

        // The picture's smooth copy (DFArt.SmoothCopy), so the cut-out outline and the steps between its
        // pixels don't crawl; the picture itself if it can't be read
        static readonly Dictionary<Texture2D, Texture2D> smoothPictures = new Dictionary<Texture2D, Texture2D>();

        static Texture2D Smooth(Texture2D texture)
        {
            Texture2D smooth;
            if (smoothPictures.TryGetValue(texture, out smooth) && smooth != null) return smooth;
            Color32[] pixels = texture.width * texture.height <= MaxPixels ? ReadPixels(texture) : null;
            smooth = DFArt.SmoothCopy(pixels, texture.width, texture.height, texture.name, TextureWrapMode.Clamp);
            if (smooth == null) return texture;
            smoothPictures[texture] = smooth;
            return smooth;
        }

        static Material VoxelMaterial(Texture2D texture)
        {
            Material material;
            if (materials.TryGetValue(texture, out material) && material != null) return material;
            // After the panel, the keys and the shadows
            material = new Material(UIShader()) { name = "DFUVR Item Voxels", renderQueue = 3002, mainTexture = Smooth(texture) };
            materials[texture] = material;
            return material;
        }

        static Mesh VoxelMesh(Texture2D texture)
        {
            Mesh mesh;
            if (meshes.TryGetValue(texture, out mesh)) return mesh;
            mesh = null;
            int w = texture.width, h = texture.height;
            if (w > 0 && h > 0 && w * h <= MaxPixels)
            {
                Color32[] pixels = ReadPixels(texture);
                if (pixels != null) mesh = BuildMesh(pixels, w, h);
            }
            if (meshes.Count > 300)
            {
                ClearMeshes();
                foreach (Material old in materials.Values) if (old != null) Object.Destroy(old);
                materials.Clear();
                foreach (Material old in shadowMaterials.Values) if (old != null) Object.Destroy(old);
                shadowMaterials.Clear();
                foreach (Texture2D old in smoothPictures.Values) if (old != null) Object.Destroy(old);
                smoothPictures.Clear();
            }
            meshes[texture] = mesh;
            return mesh;
        }

        // Built again when next needed (Shading changes how they're coloured)
        static void ClearMeshes()
        {
            foreach (Mesh old in meshes.Values) if (old != null) Object.Destroy(old);
            meshes.Clear();
        }

        // The picture's pixels, through the GPU when the texture isn't readable (DFU's usually aren't).
        // Only the alpha (the shape) is used, so colour space doesn't matter.
        static Color32[] ReadPixels(Texture2D texture)
        {
            try
            {
                if (texture.isReadable) return texture.GetPixels32();
                RenderTexture rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                RenderTexture previous = RenderTexture.active;
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.ARGB32, false);
                copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                copy.Apply(false);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Color32[] pixels = copy.GetPixels32();
                Object.Destroy(copy);
                return pixels;
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Item voxels: could not read " + texture.name + ": " + e.Message);
                return null;
            }
        }

        static Mesh BuildMesh(Color32[] pixels, int w, int h)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            System.Func<int, int, bool> solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && pixels[y * w + x].a > 127;

            // The sides first, the front last so it's drawn over them (the material doesn't write depth)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!solid(x, y)) continue;
                    Vector2 uv = new Vector2((x + 0.5f) / w, (y + 0.5f) / h);
                    float x0 = (float)x / w, x1 = (float)(x + 1) / w, y0 = (float)y / h, y1 = (float)(y + 1) / h;
                    if (!solid(x - 1, y)) Side(vertices, uvs, colors, triangles, new Vector2(x0, y0), new Vector2(x0, y1), uv, LeftSide);
                    if (!solid(x + 1, y)) Side(vertices, uvs, colors, triangles, new Vector2(x1, y1), new Vector2(x1, y0), uv, RightSide);
                    if (!solid(x, y + 1)) Side(vertices, uvs, colors, triangles, new Vector2(x0, y1), new Vector2(x1, y1), uv, TopSide);
                    if (!solid(x, y - 1)) Side(vertices, uvs, colors, triangles, new Vector2(x1, y0), new Vector2(x0, y0), uv, BottomSide);
                }
            if (vertices.Count == 0) return null;

            int v = vertices.Count;
            vertices.Add(new Vector3(0, 0, -1)); uvs.Add(new Vector2(0, 0)); colors.Add(Color.white);
            vertices.Add(new Vector3(0, 1, -1)); uvs.Add(new Vector2(0, 1)); colors.Add(Color.white);
            vertices.Add(new Vector3(1, 1, -1)); uvs.Add(new Vector2(1, 1)); colors.Add(Color.white);
            vertices.Add(new Vector3(1, 0, -1)); uvs.Add(new Vector2(1, 0)); colors.Add(Color.white);
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);

            Mesh mesh = new Mesh { name = "Item Voxels" };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // One pixel edge's wall, from the picture's plane (z 0) to the front (z -1), in that pixel's colour
        static void Side(List<Vector3> vertices, List<Vector2> uvs, List<Color> colors, List<int> triangles, Vector2 a, Vector2 b, Vector2 uv, Color shade)
        {
            int v = vertices.Count;
            vertices.Add(new Vector3(a.x, a.y, 0)); vertices.Add(new Vector3(b.x, b.y, 0));
            vertices.Add(new Vector3(b.x, b.y, -1)); vertices.Add(new Vector3(a.x, a.y, -1));
            // With Shading the base is darker, like the shadow where it meets the slot
            Color baseShade = shading ? new Color(shade.r * BaseShade, shade.g * BaseShade, shade.b * BaseShade, 1f) : shade;
            uvs.Add(uv); colors.Add(baseShade);
            uvs.Add(uv); colors.Add(baseShade);
            uvs.Add(uv); colors.Add(shade);
            uvs.Add(uv); colors.Add(shade);
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);
        }
    }

    // DFU doesn't draw an item picture while its voxels stand in for it
    [HarmonyPatch(typeof(Panel), "Draw")]
    static class HideVoxelIconsPatch
    {
        static bool Prefix(Panel __instance)
        {
            return ItemVoxels.Hidden.Count == 0 || !ItemVoxels.Hidden.Contains(__instance);
        }
    }
}
