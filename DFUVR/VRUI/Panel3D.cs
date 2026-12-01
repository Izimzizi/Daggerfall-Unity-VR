using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // Prototype: DFU's windows as solid objects. Every button of the open window is raised off the
    // panel as a block whose top shows the button's own pixels from the UI texture (so it looks the
    // same) and whose sides are solid stone, cut from the same stone as the window's block. The
    // window is a block of plain stone behind it. A fingertip physically pushes a block down: the click happens
    // when it bottoms out on the panel (VRUIInput's poke press is at the panel's face). With the laser
    // a held trigger sinks it.
    //
    // Buttons are found by walking the top window's component tree; their Rectangle (layout pixels) is
    // mapped onto the panel through PanelGrab's crop, like VRUIInput does the other way. Very large
    // buttons (click-anywhere areas) and tiny ones are left flat. Lives on the VRUI object.
    public class Panel3D : MonoBehaviour
    {
        // The settings window's 3D Menus switch (Settings.txt line 11)
        public static bool On = true;

        // Metres
        const float KeyHeight = 0.006f;
        const float SmallKeyHeight = 0.004f;
        const float SmallKeySize = 0.015f;
        const float KeyMinHeight = 0.0012f;
        const float SlabDepth = 0.012f;
        // Seconds for a laser press or release to travel
        const float KeySpeed = 0.05f;
        // Buttons covering more of the window than this are click areas, not buttons
        const float MaxAreaFraction = 0.3f;
        // Buttons smaller than this, in Daggerfall pixels, stay flat
        const float MinNativePixels = 4f;
        const float NativeHeight = 200f;

        // The stone block's texture: about 2 mm per pixel, large enough for any window (80 x 51 cm)
        const int StonePixelsWide = 400, StonePixelsHigh = 256;
        const float StonePixel = 0.002f;

        class Key
        {
            public GameObject go;
            public Mesh mesh;
            public float height = KeyHeight;
            public bool touched;
            public bool used;
        }

        MeshRenderer panelRenderer;
        Bounds board;
        Transform root;
        Material keyMaterial;
        readonly Dictionary<Button, Key> keys = new Dictionary<Button, Key>();
        readonly List<Button> found = new List<Button>();
        readonly List<Button> stale = new List<Button>();
        ItemVoxels items;
        StoneBlock block;
        Material faceMaterial;
        readonly List<Rect> wells = new List<Rect>();
        // How far in front of the panel's face its surface is (metres): the laser's dot and aim use it
        public static float SurfaceLift { get; private set; }

        // Key vertices: the four stone sides, the four chamfers, the top face
        readonly Vector3[] keyVertices = new Vector3[36];
        readonly Vector2[] keyUVs = new Vector2[36];
        readonly Color[] keyColors = new Color[36];
        // Key submeshes: lit stone sides, shaded stone sides, the chamfers and top face
        readonly int[] keyLightTriangles = new int[12];
        readonly int[] keyDarkTriangles = new int[12];
        static readonly int[] KeyTopTriangles =
        {
            16, 17, 18, 16, 18, 19, 20, 21, 22, 20, 22, 23, 24, 25, 26, 24, 26, 27, 28, 29, 30, 28, 30, 31, 32, 33, 34, 32, 34, 35,
        };
        // Chamfers face half toward the viewer: shaded between the top and the side below
        static readonly Color TopChamfer = Color.white;
        static readonly Color LeftChamfer = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color RightChamfer = new Color(0.68f, 0.68f, 0.68f, 1f);
        static readonly Color BottomChamfer = new Color(0.58f, 0.58f, 0.58f, 1f);
        Material keyLightSides, keyDarkSides;

        void Start()
        {
            panelRenderer = GetComponent<MeshRenderer>();
            MeshCollider collider = GetComponent<MeshCollider>();
            board = collider != null && collider.sharedMesh != null ? collider.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);

            root = new GameObject("DFUVR 3D Panel").transform;
            Shader shader = Shader.Find("UI/Default");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            // After the panel (3000) for the keys
            keyMaterial = new Material(shader) { name = "DFUVR Panel Keys", renderQueue = 3001 };

            // The stone block behind the panel (UpdateSlab): opaque, so it's drawn before the panel
            Shader stoneShader = Shader.Find("Unlit/Texture");
            if (stoneShader == null) stoneShader = Shader.Find("Standard");
            faceMaterial = new Material(stoneShader) { name = "DFUVR Panel Plate" };
            keyLightSides = new Material(stoneShader) { name = "DFUVR Key Sides Lit" };
            keyDarkSides = new Material(stoneShader) { name = "DFUVR Key Sides Shaded" };
            block = StoneBlock.Create(root, StonePixel, Surface3D.Land);
            root.gameObject.SetActive(false);
            items = new ItemVoxels(root);
        }

        GameObject NewMeshObject(string name, Material material, out Mesh mesh)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        void LateUpdate()
        {
            ItemVoxels.Hidden.Clear();
            Texture texture = panelRenderer != null && panelRenderer.sharedMaterial != null ? panelRenderer.sharedMaterial.mainTexture : null;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            UserInterfaceWindow window = ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow as UserInterfaceWindow : null;
            bool active = On && texture != null && panelRenderer.enabled && VRUIInput.IsUIOpen() && window != null && window.ParentPanel != null &&
                Screen.width > 0 && Screen.height > 0;
            if (root.gameObject.activeSelf != active)
                root.gameObject.SetActive(active);
            SurfaceLift = active ? Surface3D.PlateHeight : 0f;
            if (!active) return;

            root.SetPositionAndRotation(transform.position, transform.rotation);
            keyMaterial.mainTexture = texture;

            // Item slots stay flat, in wells; their items stand out as voxels instead
            // The dungeon/interior automap and the exterior one share the same art and Exit button
            automap = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallAutomapWindow ||
                window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallExteriorAutomapWindow;
            items.Begin(window);
            found.Clear();
            wells.Clear();
            Collect(window.ParentPanel);
            foreach (Key key in keys.Values) key.used = false;
            foreach (Button button in found)
            {
                if (items.FlatButtons.Contains(button))
                    SlotWell(button);
                else
                    UpdateKey(button, texture);
            }
            UpdateSlab(texture);
            items.Update(ToRoot);
            stale.Clear();
            foreach (KeyValuePair<Button, Key> pair in keys)
            {
                if (pair.Value.used) continue;
                if (pair.Value.go != null) Destroy(pair.Value.go);
                stale.Add(pair.Key);
            }
            foreach (Button button in stale) keys.Remove(button);
        }

        void Collect(Panel panel)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                Button button = child as Button;
                if (button != null) { found.Add(button); continue; }
                Panel inner = child as Panel;
                if (inner != null) Collect(inner);
            }
        }

        // Layout pixels (top-left origin) to the root's space, on the panel's face; false off the shown part
        bool ToRoot(float x, float y, out Vector3 point, out Vector2 uv)
        {
            uv = new Vector2(x / Screen.width, 1f - y / Screen.height);
            Rect crop = PanelGrab.Crop;
            float a = (uv.x - crop.x) / crop.width, b = (uv.y - crop.y) / crop.height;
            Vector3 local = new Vector3(Mathf.LerpUnclamped(board.min.x, board.max.x, a), Mathf.LerpUnclamped(board.min.y, board.max.y, b), board.min.z);
            point = root.InverseTransformPoint(transform.TransformPoint(local));
            Rect content = PanelGrab.Content;
            const float Slack = 0.002f;
            return a >= content.xMin - Slack && a <= content.xMax + Slack && b >= content.yMin - Slack && b <= content.yMax + Slack;
        }

        // A button's rect for its key (layout pixels). DFU's automap gives its Exit button a narrower rect
        // (281,171 28x19) than its picture in AMAP00I0.IMG, which reaches the window's right edge (x 320),
        // so its key would cut the picture off.
        Rect KeyRect(Button button)
        {
            Rect r = button.Rectangle;
            if (automap && button.Position == new Vector2(281f, 171f) && button.Size == new Vector2(28f, 19f))
                r.xMax += r.width * (39f / 28f - 1f);
            return r;
        }

        bool automap;

        // An item list's slot picture is cut from the inventory art (23x22 pixels, a one-pixel bevelled
        // frame round it) and stretched over its whole button; its well stops inside that frame, so the
        // frame stays on the plate like round the accessory slots, whose buttons sit inside their frame
        const float FrameWidth = 1f / 23f, FrameHeight = 1f / 22f;

        void SlotWell(Button button)
        {
            Rect r = button.Rectangle;
            if (items.ListButtons.Contains(button))
            {
                float dx = r.width * FrameWidth, dy = r.height * FrameHeight;
                r = Rect.MinMaxRect(r.xMin + dx, r.yMin + dy, r.xMax - dx, r.yMax - dy);
            }
            Vector3 topLeft, bottomRight;
            Vector2 uv;
            if (ToRoot(r.xMin, r.yMin, out topLeft, out uv) & ToRoot(r.xMax, r.yMax, out bottomRight, out uv))
                AddWell(topLeft, bottomRight, -Surface3D.SlotInset);
        }

        void UpdateKey(Button button, Texture texture)
        {
            Rect r = KeyRect(button);
            Rect crop = PanelGrab.Crop;
            float nativePixel = crop.height * Screen.height / NativeHeight;
            if (nativePixel <= 0f || r.width < MinNativePixels * nativePixel || r.height < MinNativePixels * nativePixel) return;
            float windowArea = crop.width * Screen.width * crop.height * Screen.height;
            if (r.width * r.height > MaxAreaFraction * windowArea) return;

            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight;
            if (!ToRoot(r.xMin, r.yMin, out topLeft, out uvTopLeft) | !ToRoot(r.xMax, r.yMax, out bottomRight, out uvBottomRight))
                return;

            Key key;
            if (!keys.TryGetValue(button, out key))
            {
                key = new Key();
                key.go = NewMeshObject("Key", keyMaterial, out key.mesh);
                key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                keys[button] = key;
            }
            key.used = true;

            float full = Surface3D.ButtonHeight;
            AddWell(topLeft, bottomRight);
            key.height = Mathf.Clamp(key.height, KeyMinHeight, full);

            // Pressing: a fingertip on it pushes its top down to where the tip is; a held laser trigger sinks it
            bool over = VRUIInput.Active && r.Contains(VRUIInput.Cursor);
            if (over && VRUIInput.PokeActive)
            {
                float target = Mathf.Clamp(VRUIInput.PokeDepth, KeyMinHeight, full);
                if (target < full && !key.touched)
                {
                    key.touched = true;
                    VRControls.Haptic(VRUIInput.PokeHand, 0.01f, 0.25f);
                }
                if (target >= full) key.touched = false;
                key.height = target;
            }
            else
            {
                key.touched = false;
                bool held = over && VRUIInput.Button;
                float target = held || ButtonPressEffect.RecentlyClicked(button) ? KeyMinHeight : full;
                key.height = Mathf.MoveTowards(key.height, target, (full - KeyMinHeight) / KeySpeed * Time.unscaledDeltaTime);
            }

            BuildKey(key, topLeft, bottomRight, uvTopLeft, uvBottomRight, texture);
        }

        // A box from the panel's face out toward the viewer (the panel's -Z): its top face shows the
        // button, its sides are solid stone like the window's block (lighter on the top and left sides)
        void BuildKey(Key key, Vector3 topLeft, Vector3 bottomRight, Vector2 uvTopLeft, Vector2 uvBottomRight, Texture texture)
        {
            float x0 = topLeft.x, x1 = bottomRight.x, y0 = bottomRight.y, y1 = topLeft.y;
            float back = topLeft.z, front = back - key.height;
            float u0 = uvTopLeft.x, u1 = uvBottomRight.x, v0 = uvBottomRight.y, v1 = uvTopLeft.y;
            Vector3 centre = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, back);
            // The front edges are chamfered; the sides stop at the chamfer
            float c = Mathf.Clamp(Surface3D.ButtonChamfer, 0f, Mathf.Min(key.height * 0.8f, Mathf.Abs(x1 - x0) / 2f, Mathf.Abs(y1 - y0) / 2f));
            float sideFront = front + c;

            int light = 0, dark = 0;
            KeySide(0, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, sideFront), new Vector3(x0, y1, sideFront), centre, back, ref light, ref dark);
            KeySide(1, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, sideFront), new Vector3(x0, y0, sideFront), centre, back, ref light, ref dark);
            KeySide(2, new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, sideFront), new Vector3(x1, y1, sideFront), centre, back, ref light, ref dark);
            KeySide(3, new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, sideFront), new Vector3(x1, y0, sideFront), centre, back, ref light, ref dark);

            // The chamfers show the button's own edge pixels running on over them, then the top face
            float sx = x1 > x0 ? 1f : -1f, sy = y1 > y0 ? 1f : -1f;
            float xi0 = x0 + c * sx, xi1 = x1 - c * sx, yi0 = y0 + c * sy, yi1 = y1 - c * sy;
            int i = 16;
            KeyQuad(ref i, new Vector3(x0, y1, sideFront), new Vector3(x1, y1, sideFront), new Vector3(xi1, yi1, front), new Vector3(xi0, yi1, front), TopChamfer, x0, x1, y0, y1, u0, u1, v0, v1);
            KeyQuad(ref i, new Vector3(x0, y0, sideFront), new Vector3(x0, y1, sideFront), new Vector3(xi0, yi1, front), new Vector3(xi0, yi0, front), LeftChamfer, x0, x1, y0, y1, u0, u1, v0, v1);
            KeyQuad(ref i, new Vector3(x1, y1, sideFront), new Vector3(x1, y0, sideFront), new Vector3(xi1, yi0, front), new Vector3(xi1, yi1, front), RightChamfer, x0, x1, y0, y1, u0, u1, v0, v1);
            KeyQuad(ref i, new Vector3(x1, y0, sideFront), new Vector3(x0, y0, sideFront), new Vector3(xi0, yi0, front), new Vector3(xi1, yi0, front), BottomChamfer, x0, x1, y0, y1, u0, u1, v0, v1);
            KeyQuad(ref i, new Vector3(xi0, yi0, front), new Vector3(xi0, yi1, front), new Vector3(xi1, yi1, front), new Vector3(xi1, yi0, front), Color.white, x0, x1, y0, y1, u0, u1, v0, v1);

            Mesh mesh = key.mesh;
            mesh.vertices = keyVertices;
            mesh.uv = keyUVs;
            mesh.colors = keyColors;
            mesh.subMeshCount = 3;
            mesh.SetTriangles(keyLightTriangles, 0, false);
            mesh.SetTriangles(keyDarkTriangles, 1, false);
            mesh.SetTriangles(KeyTopTriangles, 2, false);
            mesh.RecalculateBounds();
        }

        // A quad of the key's top or chamfers, its UVs where its corners fall on the button's picture
        void KeyQuad(ref int i, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color shade, float x0, float x1, float y0, float y1, float u0, float u1, float v0, float v1)
        {
            foreach (Vector3 p in new[] { a, b, c, d })
            {
                keyVertices[i] = p;
                keyUVs[i] = new Vector2(Mathf.LerpUnclamped(u0, u1, Mathf.InverseLerp(x0, x1, p.x)), Mathf.LerpUnclamped(v0, v1, Mathf.InverseLerp(y0, y1, p.y)));
                keyColors[i] = shade;
                i++;
            }
        }

        // One stone side of a key, facing outward (the shader culls its back); the stone continues the
        // window block's, as if the key were cut from it
        void KeySide(int q, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 centre, float back, ref int light, ref int dark)
        {
            Vector3 middle = (a + b) / 2f;
            Vector3 outward = new Vector3(middle.x - centre.x, middle.y - centre.y, 0f).normalized;
            float slabWidth = StonePixelsWide * StonePixel, slabHeight = StonePixelsHigh * StonePixel;
            int v = q * 4;
            Vector3[] corners = { a, b, c, d };
            for (int k = 0; k < 4; k++)
            {
                Vector3 p = corners[k];
                float out_ = back - p.z;
                keyVertices[v + k] = p;
                keyUVs[v + k] = StoneUV(p.x + outward.x * out_, p.y + outward.y * out_, slabWidth, slabHeight);
                keyColors[v + k] = Color.white;
            }
            bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) > 0f;
            bool lit = outward.y > 0.5f || outward.x < -0.5f;
            int[] triangles = lit ? keyLightTriangles : keyDarkTriangles;
            int t = (lit ? light++ : dark++) * 6;
            if (t + 6 > triangles.Length) return;
            triangles[t] = v; triangles[t + 1] = facing ? v + 1 : v + 2; triangles[t + 2] = facing ? v + 2 : v + 1;
            triangles[t + 3] = v; triangles[t + 4] = facing ? v + 2 : v + 3; triangles[t + 5] = facing ? v + 3 : v + 2;
        }

        // The window as a block of plain stone behind the panel's face (StoneBlock), and with the 3D
        // surface (Surface3D) a raised plate in front of it showing the window itself (the UI texture,
        // opaque and depth-writing, so it hides the panel under it), with a well round each raised key
        // and item slot. Opaque, so from behind it hides the panel and the keys.
        void UpdateSlab(Texture texture)
        {
            if (keyLightSides.mainTexture == null)
            {
                keyLightSides.mainTexture = DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 0.85f);
                keyDarkSides.mainTexture = DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 0.55f);
            }

            Rect crop = PanelGrab.Crop, content = PanelGrab.Content;
            float xMin = (crop.x + content.xMin * crop.width) * Screen.width, xMax = (crop.x + content.xMax * crop.width) * Screen.width;
            float yMin = (1f - (crop.y + content.yMax * crop.height)) * Screen.height, yMax = (1f - (crop.y + content.yMin * crop.height)) * Screen.height;
            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight;
            ToRoot(xMin, yMin, out topLeft, out uvTopLeft);
            ToRoot(xMax, yMax, out bottomRight, out uvBottomRight);

            // The face's rect, and its UVs at the rect's corners (x0, y0) and (x1, y1)
            float x0 = Mathf.Min(topLeft.x, bottomRight.x), x1 = Mathf.Max(topLeft.x, bottomRight.x);
            float y0 = Mathf.Min(topLeft.y, bottomRight.y), y1 = Mathf.Max(topLeft.y, bottomRight.y);
            float u0 = topLeft.x <= bottomRight.x ? uvTopLeft.x : uvBottomRight.x, u1 = topLeft.x <= bottomRight.x ? uvBottomRight.x : uvTopLeft.x;
            float v0 = topLeft.y <= bottomRight.y ? uvTopLeft.y : uvBottomRight.y, v1 = topLeft.y <= bottomRight.y ? uvBottomRight.y : uvTopLeft.y;
            faceMaterial.mainTexture = texture;
            block.FaceMaterial = faceMaterial;
            Vector3 position = block.transform.localPosition;
            if (position.z != topLeft.z) block.transform.localPosition = new Vector3(0f, 0f, topLeft.z);
            block.SetSurface(new Rect(x0, y0, x1 - x0, y1 - y0), true, SlabDepth, SlabDepth, 1f, wells, new Rect(u0, v0, u1 - u0, v1 - v0));
        }

        // A key's or item slot's well, a little wider than it (by margin on each side), in the root's space
        void AddWell(Vector3 topLeft, Vector3 bottomRight) { AddWell(topLeft, bottomRight, Surface3D.WellMargin); }

        void AddWell(Vector3 topLeft, Vector3 bottomRight, float margin)
        {
            wells.Add(Rect.MinMaxRect(Mathf.Min(topLeft.x, bottomRight.x) - margin, Mathf.Min(topLeft.y, bottomRight.y) - margin,
                Mathf.Max(topLeft.x, bottomRight.x) + margin, Mathf.Max(topLeft.y, bottomRight.y) + margin));
        }

        static Vector2 StoneUV(float x, float y, float slabWidth, float slabHeight)
        {
            return new Vector2(0.5f + x / slabWidth, 0.5f + y / slabHeight);
        }

        void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
        }
    }
}
