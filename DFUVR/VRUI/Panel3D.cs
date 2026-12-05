using System;
using System.Collections.Generic;
using System.Reflection;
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
    public partial class Panel3D : MonoBehaviour
    {
        // The settings window's 3D Menus switch (Settings.txt line 11)
        public static bool On = true;

        // Metres
        const float KeyHeight = 0.006f;
        const float SmallKeyHeight = 0.004f;
        const float SmallKeySize = 0.015f;
        const float KeyMinHeight = 0.0012f;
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
            // A shrunk key's stone floor, hiding the button's picture round it in its well
            public Mesh floor;
        }

        MeshRenderer panelRenderer;
        Bounds board;
        Transform root;
        Material keyMaterial;
        readonly Dictionary<Button, Key> keys = new Dictionary<Button, Key>();
        readonly List<Button> found = new List<Button>();
        // DFU's scroll bars: each track sunk in a well, its thumb a key standing out of it
        readonly Dictionary<VerticalScrollBar, Key> thumbs = new Dictionary<VerticalScrollBar, Key>();
        readonly List<VerticalScrollBar> scrollBars = new List<VerticalScrollBar>();
        readonly List<VerticalScrollBar> staleBars = new List<VerticalScrollBar>();
        // The top window, and where to find its Exit button (ExitButton)
        UserInterfaceWindow currentWindow;
        static readonly Dictionary<Type, FieldInfo> exitFields = new Dictionary<Type, FieldInfo>(), exitRectFields = new Dictionary<Type, FieldInfo>();
        // How far in an Exit button's key is from its rect on each side, Daggerfall pixels
        const float ExitInset = 2f;
        readonly List<Button> stale = new List<Button>();
        ItemVoxels items;
        StoneBlock block;
        Material faceMaterial;
        readonly List<Rect> wells = new List<Rect>();
        // Wells a key fills (no chamfer at the plate)
        readonly List<Rect> tightWells = new List<Rect>();
        // Shrunk keys' whole button rects: plain stone on the plate round their wells
        readonly List<Rect> stoneAreas = new List<Rect>();
        // Scroll thumbs' rects this frame, in the root's space (SurfaceAt)
        readonly List<Rect> thumbRects = new List<Rect>();
        // Each well's button (wells without their margin), same order as wells
        readonly List<Rect> wellButtons = new List<Rect>();

        // Whether a point on the panel is on the button of the well WellAt gave (not just in the well's margin
        // round it, where DFU's press would land on nothing)
        public static bool OnWellButton(Vector3 worldPoint, int well)
        {
            Panel3D p = instance;
            if (p == null || p.root == null || well < 0 || well >= p.wellButtons.Count) return false;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            return p.wellButtons[well].Contains(new Vector2(local.x, local.y));
        }
        static Panel3D instance;

        // How far in front of the panel's face the surface a fingertip meets is at a point (world metres): the
        // plate's stone, the face inside a button's or slot's well (buttons sink to it), or a scroll thumb's top.
        // 0 with 3D menus off. The drawn hand stops there (HandContact).
        public static float SurfaceAt(Vector3 worldPoint)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.root == null || !p.root.gameObject.activeInHierarchy)
                return 0f;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            float height = Surface3D.PlateHeight;
            foreach (Rect r in p.thumbRects)
                if (r.Contains(at)) return Surface3D.ButtonHeight * Var.worldScale;
            foreach (Rect r in p.trackBars)
                if (r.Contains(at)) return (height + TrackBarTop) * Var.worldScale;
            foreach (Rect r in p.trackRecesses)
                if (r.Contains(at)) return (height + TrackFloor) * Var.worldScale;
            foreach (Rect r in p.wells)
                if (r.Contains(at)) return 0f;
            // Raised platforms (the travel and rest windows'), except in their holes, which go down to the plate
            bool inHole = false;
            foreach (Rect r in p.platformHoles)
                if (r.Contains(at)) { inHole = true; break; }
            if (!inHole)
                foreach (Rect r in p.raised)
                    if (r.Contains(at)) return (height + p.RaisedHeight) * Var.worldScale;
            foreach (Rect r in p.recesses)
                if (r.Contains(at)) { height -= BiographyRecessDepth; break; }
            return height * Var.worldScale;
        }

        // How far in front of the panel's face the surface the laser sees at a point is (world metres): like
        // SurfaceAt, but a well holds its key, whose top is the plate's height (a key on a platform, travel or rest, is lifted by KeyLift)
        public static float LaserSurfaceAt(Vector3 worldPoint)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.root == null || !p.root.gameObject.activeInHierarchy)
                return SurfaceLift * Var.worldScale;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            float height = Surface3D.PlateHeight;
            foreach (Rect r in p.thumbRects)
                if (r.Contains(at)) return Surface3D.ButtonHeight * Var.worldScale;
            // A pause menu slider's track: its bar's top, or its recess's floor
            foreach (Rect r in p.trackBars)
                if (r.Contains(at)) return (Surface3D.PlateHeight + TrackBarTop) * Var.worldScale;
            foreach (Rect r in p.trackRecesses)
                if (r.Contains(at)) return (Surface3D.PlateHeight + TrackFloor) * Var.worldScale;
            foreach (Rect r in p.wells)
                if (r.Contains(at)) return (Mathf.Max(height, Surface3D.ButtonHeight) + p.WellLift(at)) * Var.worldScale;
            bool inHole = false;
            foreach (Rect r in p.platformHoles)
                if (r.Contains(at)) { inHole = true; break; }
            if (!inHole)
                foreach (Rect r in p.raised)
                    if (r.Contains(at)) return (height + p.RaisedHeight) * Var.worldScale;
            foreach (Rect r in p.recesses)
                if (r.Contains(at)) { height -= BiographyRecessDepth; break; }
            return height * Var.worldScale;
        }

        // Which button's well a point on the panel is over (an index into this frame's wells), or -1
        public static int WellAt(Vector3 worldPoint)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.root == null) return -1;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            for (int i = 0; i < p.wells.Count; i++)
                if (p.wells[i].Contains(at)) return i;
            return -1;
        }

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
            instance = this;
            panelRenderer = GetComponent<MeshRenderer>();
            MeshCollider collider = GetComponent<MeshCollider>();
            board = collider != null && collider.sharedMesh != null ? collider.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);

            root = new GameObject("DFUVR 3D Panel").transform;
            UICamera.AddUI(root.gameObject);
            // The keys' and platforms' tops and chamfers: solid (opaque, depth-writing, the UI texture's alpha
            // ignored), so nothing behind them shows through at any angle. Without the shader bundle the UI
            // shader, after the panel (3000)
            keyMaterial = VRShaders.SolidUI != null
                ? VRShaders.SolidMaterial("DFUVR Panel Keys", StoneBlock.OpaqueQueue, 0f, "UI/Default")
                : new Material(Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default")) { name = "DFUVR Panel Keys", renderQueue = 3001 };

            // The stone block behind the panel (UpdateSlab): opaque, drawn before the panel (StoneBlock.OpaqueQueue)
            Shader stoneShader = Shader.Find("Unlit/Texture");
            if (stoneShader == null) stoneShader = Shader.Find("Standard");
            faceMaterial = new Material(stoneShader) { name = "DFUVR Panel Plate", renderQueue = StoneBlock.OpaqueQueue };
            keyLightSides = new Material(stoneShader) { name = "DFUVR Key Sides Lit", renderQueue = StoneBlock.OpaqueQueue };
            keyDarkSides = new Material(stoneShader) { name = "DFUVR Key Sides Shaded", renderQueue = StoneBlock.OpaqueQueue };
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
            raised.Clear();
            platformHoles.Clear();
            if (!active)
            {
                UpdateTravel(null);
                UpdateRest(null);
                UpdatePause(null);
                UpdateSheet(null);
                return;
            }
            fullWidthBars = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallListPickerWindow;

            root.SetPositionAndRotation(transform.position, transform.rotation);
            // Its metres are the player's own, scaled with the rig like the panel (PanelGrab.Show)
            if (Mathf.Abs(root.localScale.x - Var.worldScale) > 1e-5f)
                root.localScale = Vector3.one * Var.worldScale;
            keyMaterial.mainTexture = texture;

            // Item slots stay flat, in wells; their items stand out as voxels instead
            // The dungeon/interior automap and the exterior one share the same art and Exit button
            biography = window is DaggerfallWorkshop.Game.UserInterfaceWindows.CreateCharBiography;
            automap = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallAutomapWindow ||
                window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallExteriorAutomapWindow;
            travelPopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallTravelPopUp;
            restPopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallRestWindow && PrepareRestArt();
            pausePopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow && PreparePauseArt() && PausePanel(window) != null;
            sheetPopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallCharacterSheetWindow && PrepareSheetArt();
            if (sheetPopup) SheetButtons(window);
            items.Begin(window);
            currentWindow = window;
            found.Clear();
            scrollBars.Clear();
            wells.Clear();
            unliftedWells.Clear();
            tightWells.Clear();
            wellButtons.Clear();
            thumbRects.Clear();
            stoneAreas.Clear();
            recesses.Clear();
            trackRecesses.Clear();
            trackBars.Clear();
            Collect(window.ParentPanel);
            foreach (Key key in keys.Values) key.used = false;
            foreach (Key key in thumbs.Values) key.used = false;
            foreach (VerticalScrollBar bar in scrollBars)
                UpdateScrollBar(bar, texture);
            foreach (Button button in found)
            {
                if (items.FlatButtons.Contains(button))
                    SlotWell(button);
                else if (pausePopup && PauseTrackWell(button)) { }
                else
                    UpdateKey(button, texture);
                if (biography && BiographyAnswerPatch.IsAnswer(button))
                    BiographyRecess(button);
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
            UpdateTravel(travelPopup ? window : null);
            UpdateRest(restPopup ? window : null);
            UpdatePause(pausePopup ? window : null);
            UpdateSheet(sheetPopup ? window : null);
            staleBars.Clear();
            foreach (KeyValuePair<VerticalScrollBar, Key> pair in thumbs)
            {
                if (pair.Value.used) continue;
                if (pair.Value.go != null) Destroy(pair.Value.go);
                staleBars.Add(pair.Key);
            }
            foreach (VerticalScrollBar bar in staleBars) thumbs.Remove(bar);
        }

        void Collect(Panel panel)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                Button button = child as Button;
                if (button != null) { found.Add(button); continue; }
                VerticalScrollBar bar = child as VerticalScrollBar;
                if (bar != null) { scrollBars.Add(bar); continue; }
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
            // A biography answer's button is its square (BiographyAnswerPatch): the key is the square's face, its
            // light and dark edge pixels left round it for the well's chamfer
            if (biography && BiographyAnswerPatch.IsAnswer(button))
            {
                Rect square = BiographyArt(button, BiographyAnswerPatch.SquareLeft(button), 12f, 1f, 21f);
                r = square;
            }
            return r;
        }

        // Daggerfall pixels of BIOG00I0.IMG (x across the window, y down from the button's top) to layout pixels.
        // The window's buttons are 149 apart but its art is 150, so the art's x is taken as is, not from the button.
        static Rect BiographyArt(Button button, float x, float width, float top, float height)
        {
            Rect r = button.Rectangle;
            float px = r.height / BiographyAnswerPatch.Height;
            float left = r.xMin + (x - button.Position.x) * px;
            return new Rect(left, r.yMin + top * px, width * px, height * px);
        }

        bool automap, biography, travelPopup, restPopup, pausePopup, sheetPopup;
        // A switched-on choice's square in the fast travel window (TravelPopupPatch) rests this share of the way down
        const float ToggleOnDepth = 0.5f;
        // The biography's answer text boxes are sunk this far into the plate (metres), so the square beside
        // each stands proud of them like a button
        const float BiographyRecessDepth = 0.003f;
        readonly List<Rect> recesses = new List<Rect>();

        // A biography answer's text box (BIOG00I0.IMG): from the square's light edge to the dark edge before the
        // next square (or the window's frame), its dark top and light bottom rows included; those edge pixels are
        // its chamfer (recessChamfer, a Daggerfall pixel), so it looks carved
        float recessChamfer;

        void BiographyRecess(Button button)
        {
            float squareLeft = BiographyAnswerPatch.SquareLeft(button);
            float left = squareLeft + 13f, right = squareLeft < 100f ? 160f : 311f;
            Rect r = BiographyArt(button, left, right - left, 0f, 23f);
            Vector3 a, b;
            Vector2 uv;
            if (ToRoot(r.xMin, r.yMin, out a, out uv) & ToRoot(r.xMax, r.yMax, out b, out uv))
            {
                recesses.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
                recessChamfer = Mathf.Abs(b.y - a.y) / 23f;
            }
        }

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

            // A scroll arrow (a button just above or below a scroll bar) is raised only as wide as the bar's
            // channel, like its thumb, a pixel shorter at each end, and an Exit button ExitInset in on each
            // side, each in a well of its own: the whole picture is shrunk onto the smaller key (not cut), and
            // the well's floor round it is stone
            Rect keyRect = r;
            Rect channel;
            bool shrunk = ScrollArrowChannel(r, nativePixel, out channel);
            if (shrunk)
                keyRect = Rect.MinMaxRect(Mathf.Max(r.xMin, channel.xMin), r.yMin + nativePixel, Mathf.Min(r.xMax, channel.xMax), r.yMax - nativePixel);
            // The fast travel window's Exit is fitted to its picture exactly (TravelPopupPatch), so it isn't shrunk
            else if (!travelPopup && !pausePopup && !sheetPopup && ExitButton(button))
            {
                float inset = ExitInset * nativePixel;
                if (r.width > 4f * inset && r.height > 4f * inset)
                {
                    keyRect = Rect.MinMaxRect(r.xMin + inset, r.yMin + inset, r.xMax - inset, r.yMax - inset);
                    shrunk = true;
                }
            }

            Vector3 topLeft, bottomRight, pictureTopLeft, pictureBottomRight;
            Vector2 uvTopLeft, uvBottomRight, uv;
            if (!ToRoot(keyRect.xMin, keyRect.yMin, out topLeft, out uv) | !ToRoot(keyRect.xMax, keyRect.yMax, out bottomRight, out uv))
                return;
            ToRoot(r.xMin, r.yMin, out pictureTopLeft, out uvTopLeft);
            ToRoot(r.xMax, r.yMax, out pictureBottomRight, out uvBottomRight);

            Key key;
            if (!keys.TryGetValue(button, out key))
            {
                key = new Key();
                key.go = NewMeshObject("Key", keyMaterial, out key.mesh);
                key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                keys[button] = key;
            }
            key.used = true;

            // The biography's squares get no margin: the art's edge pixels round them are the chamfer's room
            // and neither do the fast travel window's choice squares (their light frame is)
            bool toggle = travelPopup && TravelPopupPatch.IsToggle(button);
            // Keys in a 3D window's platform stand a chamfer above it (KeyLift); the travel window's Begin and
            // Exit stand on the plate, like any button
            float lift = sheetPopup ? SheetKeyLift(button) : travelPopup && !toggle ? 0f : KeyLift;
            float full = Surface3D.ButtonHeight + lift;
            // The key fills its well exactly: no gap round it, and no chamfer at the plate (TightWells)
            AddWell(topLeft, bottomRight, 0f, true, true);
            if (lift <= 0f && KeyLift > 0f) unliftedWells.Add(wells[wells.Count - 1]);
            key.height = Mathf.Clamp(key.height, KeyMinHeight, full);
            // A choice that's on stays part way down, like a latched switch; pressing pushes it on from there
            float rest = toggle && TravelPopupPatch.IsOn(button) ? Mathf.Lerp(full, KeyMinHeight, ToggleOnDepth) : full;

            // Pressing: a fingertip on it pushes its top down to where the tip is; a held laser trigger sinks it
            bool over = VRUIInput.Active && r.Contains(VRUIInput.Cursor);
            if (over && VRUIInput.PokeActive)
            {
                float target = Mathf.Clamp(VRUIInput.PokeDepth, KeyMinHeight, rest);
                if (target < rest && !key.touched)
                {
                    key.touched = true;
                    VRControls.Haptic(VRUIInput.PokeHand, 0.01f, 0.25f);
                }
                if (target >= rest) key.touched = false;
                key.height = target;
            }
            else
            {
                key.touched = false;
                bool held = over && VRUIInput.Button;
                float target = held || ButtonPressEffect.RecentlyClicked(button) ? KeyMinHeight : rest;
                key.height = Mathf.MoveTowards(key.height, target, (full - KeyMinHeight) / KeySpeed * Time.unscaledDeltaTime);
            }

            BuildKey(key, topLeft, bottomRight, uvTopLeft, uvBottomRight, texture);
            if (shrunk)
            {
                // The stone reaches a Daggerfall pixel past the button's rect: the UI texture's edge pixels
                // round it still carry its colour (filtering, and rects that don't fall on texture pixels),
                // and showed as red specks along the well's rim
                Vector3 stoneTopLeft, stoneBottomRight;
                ToRoot(r.xMin - nativePixel, r.yMin - nativePixel, out stoneTopLeft, out uv);
                ToRoot(r.xMax + nativePixel, r.yMax + nativePixel, out stoneBottomRight, out uv);
                Floor(key, true, stoneTopLeft, stoneBottomRight);
                stoneAreas.Add(Rect.MinMaxRect(Mathf.Min(stoneTopLeft.x, stoneBottomRight.x), Mathf.Min(stoneTopLeft.y, stoneBottomRight.y),
                    Mathf.Max(stoneTopLeft.x, stoneBottomRight.x), Mathf.Max(stoneTopLeft.y, stoneBottomRight.y)));
            }
            else
                Floor(key, false, pictureTopLeft, pictureBottomRight);
        }

        // Stone over a shrunk key's whole button rect, just in front of the panel's face (under the key, in
        // its well), so none of the button's picture shows round the key
        void Floor(Key key, bool show, Vector3 topLeft, Vector3 bottomRight)
        {
            if (!show)
            {
                if (key.floor != null) key.floor.Clear();
                return;
            }
            if (key.floor == null)
            {
                GameObject go = NewMeshObject("Key Floor", StoneBlock.FaceStone, out key.floor);
                go.transform.SetParent(key.go.transform, false);
            }
            float z = topLeft.z - 0.0002f;
            float slabWidth = StonePixelsWide * StonePixel, slabHeight = StonePixelsHigh * StonePixel;
            Vector3 a = new Vector3(topLeft.x, bottomRight.y, z), b = new Vector3(bottomRight.x, bottomRight.y, z);
            Vector3 c = new Vector3(bottomRight.x, topLeft.y, z), d = new Vector3(topLeft.x, topLeft.y, z);
            key.floor.vertices = new[] { a, b, c, d };
            key.floor.uv = new[] { StoneUV(a.x, a.y, slabWidth, slabHeight), StoneUV(b.x, b.y, slabWidth, slabHeight),
                StoneUV(c.x, c.y, slabWidth, slabHeight), StoneUV(d.x, d.y, slabWidth, slabHeight) };
            // Facing the viewer (-Z)
            bool facing = Vector3.Cross(b - a, c - a).z < 0f;
            key.floor.triangles = facing ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
            key.floor.RecalculateBounds();
        }

        // The window's exitButton, or (the inventory keeps no such field) the button placed at its exitButtonRect
        bool ExitButton(Button button)
        {
            if (currentWindow == null) return false;
            FieldInfo field = WindowField(exitFields, "exitButton", typeof(Button));
            if (field != null && ReferenceEquals(field.GetValue(currentWindow), button)) return true;
            FieldInfo rectField = WindowField(exitRectFields, "exitButtonRect", typeof(Rect));
            if (rectField == null) return false;
            Rect rect = (Rect)rectField.GetValue(currentWindow);
            return rect.width > 0f && (button.Position - rect.position).sqrMagnitude < 0.01f && (button.Size - rect.size).sqrMagnitude < 0.01f;
        }

        FieldInfo WindowField(Dictionary<Type, FieldInfo> cache, string name, Type fieldType)
        {
            Type type = currentWindow.GetType();
            FieldInfo field;
            if (cache.TryGetValue(type, out field)) return field;
            for (Type t = type; t != null && field == null; t = t.BaseType)
                field = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null && !fieldType.IsAssignableFrom(field.FieldType)) field = null;
            cache[type] = field;
            return field;
        }

        // The channel of the scroll bar a button sits just above or below (about as wide as it): a scroll arrow
        bool ScrollArrowChannel(Rect r, float pixel, out Rect channel)
        {
            foreach (VerticalScrollBar bar in scrollBars)
            {
                Rect b = bar.Rectangle;
                float overlap = Mathf.Min(r.xMax, b.xMax) - Mathf.Max(r.xMin, b.xMin);
                if (overlap < 0.6f * b.width || r.width > b.width + 4f * pixel) continue;
                float gap = Mathf.Max(b.yMin - r.yMax, r.yMin - b.yMax);
                if (gap >= 3f * pixel) continue;
                channel = Channel(bar, pixel);
                return true;
            }
            channel = default(Rect);
            return false;
        }

        // The part of a scroll bar inside its track's drawn bevel. The inventory's lists (ItemListScroller)
        // already put their bar inside it; other windows' bars (the spellbook's, the lists') cover the bevel,
        // so theirs is a Daggerfall pixel narrower on each side.
        // The list pickers' (class list's) bar sits inside a wider golden track, bevel and all outside it: its
        // well is the whole bar, so DFU's thumb drawing (the bar's full width) doesn't show past it
        static bool fullWidthBars;

        static Rect Channel(VerticalScrollBar bar, float pixel)
        {
            Rect r = bar.Rectangle;
            if (!(bar.Parent is ItemListScroller) && !fullWidthBars && r.width > 3f * pixel)
                r = Rect.MinMaxRect(r.xMin + pixel, r.yMin, r.xMax - pixel, r.yMax);
            return r;
        }

        // A scroll bar's track is a well (its housing, sunk to the panel's face) and its thumb, where DFU
        // draws it (VerticalScrollBar.DrawScrollBar: as wide as the bar, displayUnits/totalUnits of its height
        // but at least 10 pixels, moved down by scrollIndex), a key as high as the buttons. Dragging it is
        // still DFU's own, through the laser.
        void UpdateScrollBar(VerticalScrollBar bar, Texture texture)
        {
            Rect r = bar.Rectangle;
            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight;
            // The well stops inside the track's drawn bevel, which stays up on the plate (Channel)
            Rect w = Channel(bar, PanelGrab.Crop.height * Screen.height / NativeHeight);
            if (!ToRoot(w.xMin, w.yMin, out topLeft, out uvTopLeft) | !ToRoot(w.xMax, w.yMax, out bottomRight, out uvBottomRight))
                return;
            AddWell(topLeft, bottomRight, 0f, false);
            r.xMin = w.xMin;
            r.xMax = w.xMax;

            int total = bar.TotalUnits, shown = bar.DisplayUnits;
            if (total <= shown) return;
            float height = Mathf.Max(10f, r.height * shown / total);
            float y = r.y + bar.ScrollIndex * (r.height - height) / (total - shown);
            Rect t = new Rect(r.x, y, r.width, height);
            if (!ToRoot(t.xMin, t.yMin, out topLeft, out uvTopLeft) | !ToRoot(t.xMax, t.yMax, out bottomRight, out uvBottomRight))
                return;

            Key key;
            if (!thumbs.TryGetValue(bar, out key))
            {
                key = new Key();
                key.go = NewMeshObject("Scroll Thumb", keyMaterial, out key.mesh);
                key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                thumbs[bar] = key;
            }
            key.used = true;
            key.height = Surface3D.ButtonHeight;
            thumbRects.Add(Rect.MinMaxRect(Mathf.Min(topLeft.x, bottomRight.x), Mathf.Min(topLeft.y, bottomRight.y),
                Mathf.Max(topLeft.x, bottomRight.x), Mathf.Max(topLeft.y, bottomRight.y)));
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
                keyLightSides.mainTexture = DFArt.Smooth(DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 0.85f));
                keyDarkSides.mainTexture = DFArt.Smooth(DFArt.StoneSlab(StonePixelsWide, StonePixelsHigh, 0.55f));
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
            block.StoneAreas = stoneAreas;
            block.Recesses = recesses;
            block.RecessDepth = BiographyRecessDepth;
            block.RecessChamfer = recessChamfer;
            Vector3 position = block.transform.localPosition;
            if (position.z != topLeft.z) block.transform.localPosition = new Vector3(0f, 0f, topLeft.z);
            block.TightWells = tightWells;
            block.SetSurface(new Rect(x0, y0, x1 - x0, y1 - y0), true, Surface3D.SlabDepth, Surface3D.SlabDepth, 1f, wells, new Rect(u0, v0, u1 - u0, v1 - v0));
        }

        // A key's or item slot's well, a little wider than it (by margin on each side), in the root's space
        void AddWell(Vector3 topLeft, Vector3 bottomRight) { AddWell(topLeft, bottomRight, Surface3D.WellMargin); }

        void AddWell(Vector3 topLeft, Vector3 bottomRight, float margin, bool pressable = true, bool tight = false)
        {
            // The button itself, inside its well's margin (none for a scroll track: sliding onto it doesn't press)
            wellButtons.Add(pressable ? Rect.MinMaxRect(Mathf.Min(topLeft.x, bottomRight.x), Mathf.Min(topLeft.y, bottomRight.y),
                Mathf.Max(topLeft.x, bottomRight.x), Mathf.Max(topLeft.y, bottomRight.y)) : new Rect());
            Rect well = Rect.MinMaxRect(Mathf.Min(topLeft.x, bottomRight.x) - margin, Mathf.Min(topLeft.y, bottomRight.y) - margin,
                Mathf.Max(topLeft.x, bottomRight.x) + margin, Mathf.Max(topLeft.y, bottomRight.y) + margin);
            wells.Add(well);
            if (tight) tightWells.Add(well);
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
