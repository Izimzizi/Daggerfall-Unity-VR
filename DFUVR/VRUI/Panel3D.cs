using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // Prototype: DFU's windows as solid objects. Every button of the open window is raised off the
    // panel as a block whose top shows the button's own pixels from the UI texture (so it looks the
    // same) and whose sides are stretched from its edge pixels and shaded as if lit from above. The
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

        static readonly Color TopSide = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color LeftSide = new Color(0.72f, 0.72f, 0.72f, 1f);
        static readonly Color RightSide = new Color(0.5f, 0.5f, 0.5f, 1f);
        static readonly Color BottomSide = new Color(0.38f, 0.38f, 0.38f, 1f);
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
        Mesh stoneMesh;
        Material backMaterial, sideMaterial;
        readonly Vector3[] stoneVertices = new Vector3[20];
        readonly Vector2[] stoneUVs = new Vector2[20];
        readonly int[] backTriangles = new int[6];
        readonly int[] sideTriangles = new int[24];

        readonly Vector3[] keyVertices = new Vector3[20];
        readonly Vector2[] keyUVs = new Vector2[20];
        readonly Color[] keyColors = new Color[20];
        static readonly int[] KeyTriangles = BuildTriangles(5);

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
            backMaterial = new Material(stoneShader) { name = "DFUVR Panel Back" };
            sideMaterial = new Material(stoneShader) { name = "DFUVR Panel Sides" };
            GameObject stone = NewMeshObject("Stone", backMaterial, out stoneMesh);
            stone.GetComponent<MeshRenderer>().sharedMaterials = new[] { backMaterial, sideMaterial };
            root.gameObject.SetActive(false);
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

        // Each quad: 4 vertices, two triangles. The panel's top face is the last quad of a key, so it's
        // drawn over the sides (the material doesn't write depth, and a box seen from the front only shows
        // sides outside its top).
        static int[] BuildTriangles(int quads)
        {
            int[] triangles = new int[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                int v = q * 4, t = q * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            return triangles;
        }

        void LateUpdate()
        {
            Texture texture = panelRenderer != null && panelRenderer.sharedMaterial != null ? panelRenderer.sharedMaterial.mainTexture : null;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            UserInterfaceWindow window = ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow as UserInterfaceWindow : null;
            bool active = On && texture != null && panelRenderer.enabled && VRUIInput.IsUIOpen() && window != null && window.ParentPanel != null &&
                Screen.width > 0 && Screen.height > 0;
            if (root.gameObject.activeSelf != active)
                root.gameObject.SetActive(active);
            if (!active) return;

            root.SetPositionAndRotation(transform.position, transform.rotation);
            keyMaterial.mainTexture = texture;

            UpdateSlab();

            found.Clear();
            Collect(window.ParentPanel);
            foreach (Key key in keys.Values) key.used = false;
            foreach (Button button in found)
                UpdateKey(button, texture);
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

        void UpdateKey(Button button, Texture texture)
        {
            Rect r = button.Rectangle;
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
                keys[button] = key;
            }
            key.used = true;

            float size = Mathf.Min(Mathf.Abs(bottomRight.x - topLeft.x), Mathf.Abs(topLeft.y - bottomRight.y));
            float full = size < SmallKeySize ? SmallKeyHeight : KeyHeight;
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

        // A box from the panel's face out toward the viewer (the panel's -Z); top face shows the button
        void BuildKey(Key key, Vector3 topLeft, Vector3 bottomRight, Vector2 uvTopLeft, Vector2 uvBottomRight, Texture texture)
        {
            float x0 = topLeft.x, x1 = bottomRight.x, y0 = bottomRight.y, y1 = topLeft.y;
            float back = topLeft.z, front = back - key.height;
            float u0 = uvTopLeft.x, u1 = uvBottomRight.x, v0 = uvBottomRight.y, v1 = uvTopLeft.y;
            // Half a texel inside the edges, so the sides take the button's own edge pixels
            float eu = 0.5f / texture.width, ev = 0.5f / texture.height;

            int i = 0;
            // Top side (y1), left (x0), right (x1), bottom (y0): back edge to front edge
            Side(ref i, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front),
                new Vector2(u0, v1 - ev), new Vector2(u1, v1 - ev), TopSide, keyVertices, keyUVs, keyColors);
            Side(ref i, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front),
                new Vector2(u0 + eu, v0), new Vector2(u0 + eu, v1), LeftSide, keyVertices, keyUVs, keyColors);
            Side(ref i, new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x1, y1, front),
                new Vector2(u1 - eu, v1), new Vector2(u1 - eu, v0), RightSide, keyVertices, keyUVs, keyColors);
            Side(ref i, new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, front), new Vector3(x1, y0, front),
                new Vector2(u1, v0 + ev), new Vector2(u0, v0 + ev), BottomSide, keyVertices, keyUVs, keyColors);
            // Top face last
            keyVertices[i] = new Vector3(x0, y0, front); keyUVs[i] = new Vector2(u0, v0); keyColors[i++] = Color.white;
            keyVertices[i] = new Vector3(x0, y1, front); keyUVs[i] = new Vector2(u0, v1); keyColors[i++] = Color.white;
            keyVertices[i] = new Vector3(x1, y1, front); keyUVs[i] = new Vector2(u1, v1); keyColors[i++] = Color.white;
            keyVertices[i] = new Vector3(x1, y0, front); keyUVs[i] = new Vector2(u1, v0); keyColors[i++] = Color.white;

            Mesh mesh = key.mesh;
            mesh.vertices = keyVertices;
            mesh.uv = keyUVs;
            mesh.colors = keyColors;
            if (mesh.triangles.Length != KeyTriangles.Length) mesh.triangles = KeyTriangles;
            mesh.RecalculateBounds();
        }

        // One side quad: its back edge (a, b) on the panel and its front edge (c, d); UVs run along the edge
        static void Side(ref int i, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Color shade,
            Vector3[] vertices, Vector2[] uvs, Color[] colors)
        {
            vertices[i] = a; uvs[i] = uvA; colors[i++] = shade;
            vertices[i] = b; uvs[i] = uvB; colors[i++] = shade;
            vertices[i] = c; uvs[i] = uvB; colors[i++] = shade;
            vertices[i] = d; uvs[i] = uvA; colors[i++] = shade;
        }

        // The window as a block of plain stone behind the panel's face: one continuous slab of stone on
        // the back (DFArt.StoneSlab, centred on the panel) and the same stone, darker, round the sides.
        // Opaque and depth-writing, every face facing outwards only, so from behind it hides the panel
        // and the keys (transparent, drawn after it) and from the front it's only seen round the edges.
        void UpdateSlab()
        {
            if (backMaterial.mainTexture == null)
            {
                backMaterial.mainTexture = DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 1f);
                sideMaterial.mainTexture = DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 0.7f);
            }

            Rect crop = PanelGrab.Crop, content = PanelGrab.Content;
            float xMin = (crop.x + content.xMin * crop.width) * Screen.width, xMax = (crop.x + content.xMax * crop.width) * Screen.width;
            float yMin = (1f - (crop.y + content.yMax * crop.height)) * Screen.height, yMax = (1f - (crop.y + content.yMin * crop.height)) * Screen.height;
            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight;
            ToRoot(xMin, yMin, out topLeft, out uvTopLeft);
            ToRoot(xMax, yMax, out bottomRight, out uvBottomRight);

            float x0 = Mathf.Min(topLeft.x, bottomRight.x), x1 = Mathf.Max(topLeft.x, bottomRight.x);
            float y0 = Mathf.Min(topLeft.y, bottomRight.y), y1 = Mathf.Max(topLeft.y, bottomRight.y);
            // A hair behind the face, so the stone never covers the panel's edge pixels
            float front = topLeft.z + 0.0005f, back = topLeft.z + SlabDepth;
            float slabWidth = StonePixelsWide * StonePixel, slabHeight = StonePixelsHigh * StonePixel;
            float d = (back - front);

            int n = 0;
            // The back, then top, bottom, left and right sides; each side's stone continues from the
            // back's edge, as if cut from the same block
            Quad(ref n, new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x0, y1, back), Vector3.forward,
                StoneUV(x0, y0, slabWidth, slabHeight), StoneUV(x1, y0, slabWidth, slabHeight), StoneUV(x1, y1, slabWidth, slabHeight), StoneUV(x0, y1, slabWidth, slabHeight));
            Quad(ref n, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front), Vector3.up,
                StoneUV(x0, y1, slabWidth, slabHeight), StoneUV(x1, y1, slabWidth, slabHeight), StoneUV(x1, y1 - d, slabWidth, slabHeight), StoneUV(x0, y1 - d, slabWidth, slabHeight));
            Quad(ref n, new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x0, y0, front), Vector3.down,
                StoneUV(x0, y0, slabWidth, slabHeight), StoneUV(x1, y0, slabWidth, slabHeight), StoneUV(x1, y0 + d, slabWidth, slabHeight), StoneUV(x0, y0 + d, slabWidth, slabHeight));
            Quad(ref n, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front), Vector3.left,
                StoneUV(x0, y0, slabWidth, slabHeight), StoneUV(x0, y1, slabWidth, slabHeight), StoneUV(x0 + d, y1, slabWidth, slabHeight), StoneUV(x0 + d, y0, slabWidth, slabHeight));
            Quad(ref n, new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x1, y0, front), Vector3.right,
                StoneUV(x1, y0, slabWidth, slabHeight), StoneUV(x1, y1, slabWidth, slabHeight), StoneUV(x1 - d, y1, slabWidth, slabHeight), StoneUV(x1 - d, y0, slabWidth, slabHeight));

            stoneMesh.vertices = stoneVertices;
            stoneMesh.uv = stoneUVs;
            stoneMesh.subMeshCount = 2;
            stoneMesh.SetTriangles(backTriangles, 0, false);
            stoneMesh.SetTriangles(sideTriangles, 1, false);
            stoneMesh.RecalculateBounds();
        }

        static Vector2 StoneUV(float x, float y, float slabWidth, float slabHeight)
        {
            return new Vector2(0.5f + x / slabWidth, 0.5f + y / slabHeight);
        }

        // One quad facing outward (Unity's front face is the side cross(b - a, c - a) points to); the
        // first goes to the back's triangles, the rest to the sides'
        void Quad(ref int n, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int v = n * 4;
            stoneVertices[v] = a; stoneVertices[v + 1] = b; stoneVertices[v + 2] = c; stoneVertices[v + 3] = d;
            stoneUVs[v] = uvA; stoneUVs[v + 1] = uvB; stoneUVs[v + 2] = uvC; stoneUVs[v + 3] = uvD;
            bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) > 0f;
            int[] triangles = n == 0 ? backTriangles : sideTriangles;
            int t = n == 0 ? 0 : (n - 1) * 6;
            triangles[t] = v; triangles[t + 1] = facing ? v + 1 : v + 2; triangles[t + 2] = facing ? v + 2 : v + 1;
            triangles[t + 3] = v; triangles[t + 4] = facing ? v + 2 : v + 3; triangles[t + 5] = facing ? v + 3 : v + 2;
            n++;
        }

        void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
        }
    }
}
