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
            // A framed button's frame round it, its well's slope and (sinking whole) the groove's floor (ExitFrame)
            public Mesh frame, slope, groove;
            // Its sides show its picture's edge pixels, not stone (PicturePiece.ownSides)
            public bool ownSides;
        }

        MeshRenderer panelRenderer;
        Bounds board;
        Transform root;
        Material keyMaterial;
        readonly Dictionary<Button, Key> keys = new Dictionary<Button, Key>();
        readonly List<Button> found = new List<Button>();
        // DFU's scroll bars: each track sunk in a well, its thumb a key standing out of it
        readonly Dictionary<VerticalScrollBar, Key> thumbs = new Dictionary<VerticalScrollBar, Key>();
        readonly Dictionary<VerticalScrollBar, Key> tracks = new Dictionary<VerticalScrollBar, Key>();
        readonly List<VerticalScrollBar> scrollBars = new List<VerticalScrollBar>();
        readonly List<VerticalScrollBar> staleBars = new List<VerticalScrollBar>();
        // The top window, and where to find its Exit button (ExitButton)
        UserInterfaceWindow currentWindow;
        static readonly Dictionary<Type, FieldInfo> exitFields = new Dictionary<Type, FieldInfo>(), exitRectFields = new Dictionary<Type, FieldInfo>();
        // DFU's gold Exit picture (the inventory's, the character sheet's, the automap's) is a button in a sunken
        // well inside a raised frame: Daggerfall pixels in from the button's rect, left, top, right, bottom
        static readonly Vector4 ExitWellInset = new Vector4(3f, 3f, 3f, 3f), ExitButtonInset = new Vector4(4f, 4f, 4f, 4f);

        static Rect Inset(Rect r, Vector4 inset, float pixel)
        {
            return Rect.MinMaxRect(r.xMin + inset.x * pixel, r.yMin + inset.y * pixel, r.xMax - inset.z * pixel, r.yMax - inset.w * pixel);
        }
        readonly List<Button> stale = new List<Button>();
        ItemVoxels items;
        StoneBlock block;
        Material faceMaterial;
        readonly List<Rect> wells = new List<Rect>();
        // Wells a key fills (no chamfer at the plate)
        readonly List<Rect> tightWells = new List<Rect>();
        // Scroll thumbs' rects this frame, in the root's space (SurfaceAt)
        readonly List<Rect> thumbRects = new List<Rect>();
        // Scroll bars' raised tracks this frame (root space), a button's height out
        readonly List<Rect> trackRects = new List<Rect>();
        // Each well's button (wells without their margin), same order as wells
        readonly List<Rect> wellButtons = new List<Rect>();
        // Each well's key, or null (an item slot's, a scroll track's), same order as wells
        readonly List<Key> wellKeys = new List<Key>();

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
        // 0 with 3D menus off. With keys a button's key counts too, as high as it stands now: the drawn hand stops
        // there (HandContact), all but the finger pushing the key down.
        public static float SurfaceAt(Vector3 worldPoint, bool keys = false)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.root == null || !p.root.gameObject.activeInHierarchy)
                return 0f;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            if (p.scrollShown) return p.ScrollSurface(at, keys, false) * Var.worldScale;
            float height = Surface3D.PlateHeight;
            foreach (Rect r in p.thumbRects)
                if (r.Contains(at)) return ThumbHeight * Var.worldScale;
            foreach (Rect r in p.trackRects)
                if (r.Contains(at)) return Surface3D.ButtonHeight * Var.worldScale;
            foreach (Rect r in p.trackBars)
                if (r.Contains(at)) return (height + TrackBarTop) * Var.worldScale;
            foreach (Rect r in p.trackRecesses)
                if (r.Contains(at)) return (height + TrackFloor) * Var.worldScale;
            for (int i = 0; i < p.wells.Count; i++)
                if (p.wells[i].Contains(at))
                    return keys && p.wellKeys[i] != null ? p.wellKeys[i].height * Var.worldScale : 0f;
            if (p.OnIsland(at)) return (height + p.RaisedHeight) * Var.worldScale;
            // Raised platforms (the travel and rest windows'), except in their holes, which go down to the plate
            bool inHole = false;
            foreach (Rect r in p.platformHoles)
                if (r.Contains(at)) { inHole = true; break; }
            if (!inHole)
                foreach (Rect r in p.raised)
                    if (r.Contains(at)) return (height + p.RaisedHeight) * Var.worldScale;
            foreach (Rect r in p.recesses)
                if (r.Contains(at)) { height -= p.RecessDepth; break; }
            return height * Var.worldScale;
        }

        // Whether a point on the panel is over something sunk into the stone that isn't a well: a pause menu slider's
        // trough (its bar or its floor), an item slot's tray or the biography's text boxes. A pointing finger goes
        // down into it, not held up by the stone round it (HandContact.Finger)
        public static bool InTrough(Vector3 worldPoint)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.root == null || !p.root.gameObject.activeInHierarchy) return false;
            Vector3 local = p.root.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            foreach (Rect r in p.trackRecesses)
                if (r.Contains(at)) return true;
            foreach (Rect r in p.recesses)
                if (r.Contains(at)) return true;
            foreach (Rect r in p.trayFloors)
                if (r.Contains(at)) return true;
            return false;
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
            if (p.scrollShown) return p.ScrollSurface(at, false, true) * Var.worldScale;
            float height = Surface3D.PlateHeight;
            foreach (Rect r in p.thumbRects)
                if (r.Contains(at)) return ThumbHeight * Var.worldScale;
            foreach (Rect r in p.trackRects)
                if (r.Contains(at)) return Surface3D.ButtonHeight * Var.worldScale;
            // A pause menu slider's track: its bar's top, or its recess's floor
            foreach (Rect r in p.trackBars)
                if (r.Contains(at)) return (Surface3D.PlateHeight + TrackBarTop) * Var.worldScale;
            foreach (Rect r in p.trackRecesses)
                if (r.Contains(at)) return (Surface3D.PlateHeight + TrackFloor) * Var.worldScale;
            foreach (Rect r in p.wells)
                if (r.Contains(at)) return (Mathf.Max(height, Surface3D.ButtonHeight) + p.WellLift(at)) * Var.worldScale;
            if (p.OnIsland(at)) return (height + p.RaisedHeight) * Var.worldScale;
            bool inHole = false;
            foreach (Rect r in p.platformHoles)
                if (r.Contains(at)) { inHole = true; break; }
            if (!inHole)
                foreach (Rect r in p.raised)
                    if (r.Contains(at)) return (height + p.RaisedHeight) * Var.worldScale;
            foreach (Rect r in p.recesses)
                if (r.Contains(at)) { height -= p.RecessDepth; break; }
            return height * Var.worldScale;
        }

        // On a platform that stands in another's hole (the spell maker's plates, inside its frame)
        bool OnIsland(Vector2 at)
        {
            foreach (Island i in islands)
            {
                if (!i.rect.Contains(at)) continue;
                bool inHole = false;
                foreach (Rect h in i.holes)
                    if (h.Contains(at)) { inHole = true; break; }
                if (!inHole) return true;
            }
            return false;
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
            items.Lift = ItemLift;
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
            SpellIconGrounds.Clear();
            Texture texture = panelRenderer != null && panelRenderer.sharedMaterial != null ? panelRenderer.sharedMaterial.mainTexture : null;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            UserInterfaceWindow window = ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow as UserInterfaceWindow : null;
            bool active = On && texture != null && panelRenderer.enabled && VRUIInput.IsUIOpen() && window != null && window.ParentPanel != null &&
                Screen.width > 0 && Screen.height > 0;
            if (root.gameObject.activeSelf != active)
                root.gameObject.SetActive(active);
            Shown = active;
            SurfaceLift = active ? Surface3D.PlateHeight : 0f;
            raised.Clear();
            islands.Clear();
            touchRects.Clear();
            platformHoles.Clear();
            scrollShown = false;
            if (!active)
            {
                UpdateTravel(null);
                UpdateRest(null);
                UpdatePause(null);
                UpdatePicture(null);
                UpdateScroll(null);
                return;
            }
            fullWidthBars = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallListPickerWindow;

            root.SetPositionAndRotation(transform.position, transform.rotation);
            // Its metres are the player's own, scaled with the rig like the panel (PanelGrab.Show)
            if (Mathf.Abs(root.localScale.x - Var.worldScale) > 1e-5f)
                root.localScale = Vector3.one * Var.worldScale;
            // The panel's size in the root's space, kept while it only differs by rounding (the panel being carried),
            // so what's built on it isn't built again every frame then
            Vector3 size = transform.lossyScale / root.localScale.x;
            if ((size - panelSize).sqrMagnitude > 1e-10f * panelSize.sqrMagnitude) panelSize = size;
            keyMaterial.mainTexture = texture;
            UpdateToolTip();

            // Item slots stay flat, in wells; their items stand out as voxels instead
            // The dungeon/interior automap and the exterior one share the same art and Exit button
            biography = window is DaggerfallWorkshop.Game.UserInterfaceWindows.CreateCharBiography;
            automap = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallAutomapWindow ||
                window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallExteriorAutomapWindow;
            travelPopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallTravelPopUp;
            restPopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallRestWindow && PrepareRestArt();
            pausePopup = window is DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow && PreparePauseArt() && PausePanel(window) != null;
            picturePopup = PictureButtons(window);
            scrollShown = picturePopup && picLayout.scroll;
            items.Begin(window);
            currentWindow = window;
            found.Clear();
            scrollBars.Clear();
            wells.Clear();
            unliftedWells.Clear();
            tightWells.Clear();
            wellButtons.Clear();
            wellKeys.Clear();
            thumbRects.Clear();
            trackRects.Clear();
            recesses.Clear();
            recessFloors.Clear();
            trackRecesses.Clear();
            trackBars.Clear();
            surfaceSlotRects.Clear();
            raisedListRects.Clear();
            trayFloors.Clear();
            Collect(window.ParentPanel);
            foreach (Key key in keys.Values) key.used = false;
            foreach (Key key in thumbs.Values) key.used = false;
            foreach (Key key in tracks.Values) key.used = false;
            foreach (VerticalScrollBar bar in scrollBars)
                UpdateScrollBar(bar, texture);
            foreach (Button button in found)
            {
                if (items.FlatButtons.Contains(button))
                {
                    if (!SurfaceSlot(button)) SlotWell(button);
                }
                else if (pausePopup && PauseTrackWell(button)) { }
                else if (PictureFlat(button)) { }
                else
                    UpdateKey(button, texture);
                if (biography && BiographyAnswerPatch.IsAnswer(button))
                    BiographyRecess(button);
            }
            PictureHoles(window);
            PictureInset(window);
            PictureTouched(window);
            UpdateSlab(texture);
            UpdateScroll(scrollShown ? texture : null);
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
            UpdatePicture(picturePopup ? window : null);
            staleBars.Clear();
            foreach (KeyValuePair<VerticalScrollBar, Key> pair in thumbs)
            {
                if (pair.Value.used) continue;
                if (pair.Value.go != null) Destroy(pair.Value.go);
                staleBars.Add(pair.Key);
            }
            foreach (VerticalScrollBar bar in staleBars) thumbs.Remove(bar);
            staleBars.Clear();
            foreach (KeyValuePair<VerticalScrollBar, Key> pair in tracks)
            {
                if (pair.Value.used) continue;
                if (pair.Value.go != null) Destroy(pair.Value.go);
                staleBars.Add(pair.Key);
            }
            foreach (VerticalScrollBar bar in staleBars) tracks.Remove(bar);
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

        // The panel's own units in the root's (which stands where the panel does, turned the same way)
        Vector3 panelSize;

        // Layout pixels (top-left origin) to the root's space, on the panel's face; false off the shown part
        bool ToRoot(float x, float y, out Vector3 point, out Vector2 uv)
        {
            uv = new Vector2(x / Screen.width, 1f - y / Screen.height);
            Rect crop = PanelGrab.Crop;
            float a = (uv.x - crop.x) / crop.width, b = (uv.y - crop.y) / crop.height;
            Vector3 local = new Vector3(Mathf.LerpUnclamped(board.min.x, board.max.x, a), Mathf.LerpUnclamped(board.min.y, board.max.y, b), board.min.z);
            point = Vector3.Scale(local, panelSize);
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
            // The travel window's Begin and Exit: their whole painted frame
            if (travelPopup)
            {
                Rect? frame = TravelKeyRect(button);
                if (frame.HasValue) r = frame.Value;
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

        bool automap, biography, travelPopup, restPopup, pausePopup, picturePopup;
        // A switched-on choice's square in the fast travel window (TravelPopupPatch) rests this share of the way down
        const float ToggleOnDepth = 0.5f;
        // The biography's answer text boxes are sunk this far into the plate (metres), so the square beside
        // each stands proud of them like a button
        const float BiographyRecessDepth = 0.003f;
        // The plate's sunken areas this frame (root space): the biography's text boxes, or a picture window's
        // box DFU adds to it, as deep as its platforms are high, with its floor (PictureInset)
        readonly List<Rect> recesses = new List<Rect>(), recessFloors = new List<Rect>();
        float RecessDepth { get { return picturePopup ? PicturePlatformHeight : BiographyRecessDepth; } }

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

            // A framed button (an Exit, the travel window's Begin) is built as it's painted: its frame, its well
            // sloping down over the painted pixel round it, and the button inside (ExitFrame)
            Rect well, inner;
            bool framed = FramedParts(button, r, nativePixel, out well, out inner);
            Rect keyRect = framed ? inner : r;

            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight, uv;
            if (!ToRoot(keyRect.xMin, keyRect.yMin, out topLeft, out uvTopLeft) | !ToRoot(keyRect.xMax, keyRect.yMax, out bottomRight, out uvBottomRight))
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

            // The biography's squares get no margin: the art's edge pixels round them are the chamfer's room
            // and neither do the fast travel window's choice squares (their light frame is)
            bool toggle = travelPopup && TravelPopupPatch.IsToggle(button);
            // Keys in a 3D window's platform stand a chamfer above it (KeyLift); the travel window's Begin and
            // Exit stand on the plate, like any button
            float lift = picturePopup ? PictureKeyLift(button) : travelPopup && !toggle ? 0f : KeyLift;
            float full = Surface3D.ButtonHeight + lift;
            // The key fills its well exactly: no gap round it, and no chamfer at the plate (TightWells). A framed
            // button sinks whole, so its well is round the frame
            if (framed)
            {
                Vector3 outerA, outerB;
                ToRoot(r.xMin, r.yMin, out outerA, out uv);
                ToRoot(r.xMax, r.yMax, out outerB, out uv);
                AddWell(outerA, outerB, 0f, true, true);
            }
            else
                AddWell(topLeft, bottomRight, 0f, true, true);
            wellKeys[wellKeys.Count - 1] = key;
            if (lift <= 0f && KeyLift > 0f) unliftedWells.Add(wells[wells.Count - 1]);
            key.height = Mathf.Clamp(key.height, KeyMinHeight, full);
            // A choice that's on stays part way down, like a latched switch; pressing pushes it on from there
            PicturePiece piece = PieceOf(button);
            float rest = toggle && TravelPopupPatch.IsOn(button) || piece != null && piece.latched ? Mathf.Lerp(full, KeyMinHeight, ToggleOnDepth) : full;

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

            bool ownSides = piece != null && piece.ownSides;
            if (key.ownSides != ownSides)
            {
                key.ownSides = ownSides;
                key.go.GetComponent<MeshRenderer>().sharedMaterials = ownSides ? new[] { keyMaterial, keyMaterial, keyMaterial } : new[] { keyLightSides, keyDarkSides, keyMaterial };
            }
            if (piece != null && piece.shaped) ShapedKey(key, piece, topLeft, bottomRight, uvTopLeft, uvBottomRight);
            else BuildKey(key, topLeft, bottomRight, uvTopLeft, uvBottomRight, texture);
            ExitFrame(key, framed, r, well, inner, nativePixel, full);
        }

        static float ExitFrameHeight { get { return Surface3D.ButtonChamfer; } }

        // A framed button's well and the button inside it (layout pixels): a picture window's framed piece, the
        // travel window's Begin and Exit, or any other window's gold Exit (ExitWellInset, ExitButtonInset)
        bool FramedParts(Button button, Rect r, float nativePixel, out Rect well, out Rect inner)
        {
            if (picturePopup) return PictureFramed(button, out well, out inner);
            if (travelPopup) return TravelFramed(button, out well, out inner);
            well = inner = new Rect();
            if (pausePopup || !ExitButton(button) || r.width <= 12f * nativePixel || r.height <= 12f * nativePixel) return false;
            well = Inset(r, ExitWellInset, nativePixel);
            inner = Inset(r, ExitButtonInset, nativePixel);
            return true;
        }

        // A framed button's frame (over its whole rect, outer) and its well, round the key (the button inside):
        // the frame's top level with the key's, a chamfer a Daggerfall pixel wide, the well sloping down to the
        // groove's floor, a key's chamfer lower. Frame and groove are a block from the panel's face, in the key's
        // well, carried down with the key: the whole button sinks
        void ExitFrame(Key key, bool show, Rect outer, Rect well, Rect inner, float pixel, float full)
        {
            if (!show)
            {
                if (key.frame != null) { key.frame.Clear(); key.slope.Clear(); key.groove.Clear(); }
                return;
            }
            if (key.frame == null)
            {
                GameObject frame = NewMeshObject("Exit Frame", keyMaterial, out key.frame);
                frame.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                frame.transform.SetParent(key.go.transform, false);
                NewMeshObject("Exit Well", keyMaterial, out key.slope).transform.SetParent(key.go.transform, false);
                GameObject groove = NewMeshObject("Exit Groove", keyMaterial, out key.groove);
                groove.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                groove.transform.SetParent(key.go.transform, false);
            }
            Vector3 a, b, ha, hb, ia, ib, pe;
            Vector2 uvA, uvB, uv;
            if (!ToRoot(outer.xMin, outer.yMin, out a, out uvA) | !ToRoot(outer.xMax, outer.yMax, out b, out uvB))
            {
                key.frame.Clear();
                key.slope.Clear();
                key.groove.Clear();
                return;
            }
            ToRoot(well.xMin, well.yMin, out ha, out uv);
            ToRoot(well.xMax, well.yMax, out hb, out uv);
            ToRoot(outer.xMin + pixel, outer.yMin + pixel, out pe, out uv);
            float px = Mathf.Abs(pe.x - a.x), py = Mathf.Abs(pe.y - a.y);
            Rect hole = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
            float face = a.z, top = face - full;
            float chamfer = Mathf.Min(px, ExitFrameHeight * 0.8f);
            // From the face, with the groove's floor a ring between the well's edge and the button
            BuildPlatform(key.frame, a, b, uvA, uvB, hole, face, full, chamfer);
            ToRoot(inner.xMin, inner.yMin, out ia, out uv);
            ToRoot(inner.xMax, inner.yMax, out ib, out uv);
            Vector2 uvHa, uvHb;
            ToRoot(well.xMin, well.yMin, out ha, out uvHa);
            ToRoot(well.xMax, well.yMax, out hb, out uvHb);
            Rect button = Rect.MinMaxRect(Mathf.Min(ia.x, ib.x), Mathf.Min(ia.y, ib.y), Mathf.Max(ia.x, ib.x), Mathf.Max(ia.y, ib.y));
            BuildPlatform(key.groove, ha, hb, uvHa, uvHb, button, face, full - ExitFrameHeight, 0f);
            BuildRecesses(key.slope, new List<Rect> { hole }, a, b, uvA, uvB, top, ExitFrameHeight, px, py, false);
            // Carried down as far as the key is pressed
            float sunk = full - key.height;
            Vector3 down = new Vector3(0f, 0f, sunk);
            foreach (Transform child in key.go.transform)
                if (child.name == "Exit Frame" || child.name == "Exit Well" || child.name == "Exit Groove")
                    child.localPosition = down;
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

        // A scroll bar's painted track, bevel and all (layout pixels): DFU's bar sits inside it, a Daggerfall pixel
        // in on each side (the spellbook's), or 1, 2, 2 and 1 in from the left, top, right and bottom (the
        // inventory's lists, ItemListScroller). The list pickers' (class list's) bar sits inside a wider golden
        // track: its track is the bar itself
        static bool fullWidthBars;

        static Rect TrackRect(VerticalScrollBar bar, float pixel)
        {
            Rect r = bar.Rectangle;
            if (fullWidthBars) return r;
            Panel3D p = instance;
            if (p != null && p.picturePopup && p.picLayout.track.HasValue && bar.Parent == p.picPanel)
            {
                Rect panel = p.picPanel.Rectangle;
                return ArtRect(panel, panel.width / p.picLayout.width, panel.height / p.picLayout.height, p.picLayout.track.Value);
            }
            if (bar.Parent is ItemListScroller)
                return Rect.MinMaxRect(r.xMin - pixel, r.yMin - 2f * pixel, r.xMax + 2f * pixel, r.yMax + pixel);
            return Rect.MinMaxRect(r.xMin - pixel, r.yMin - pixel, r.xMax + pixel, r.yMax + pixel);
        }

        // A scroll bar is raised like its picture: the painted track (TrackRect, its painted bevel the chamfer)
        // stands as high as a button, not pressed, in a hole in the plate its size; the thumb, where DFU draws it
        // (VerticalScrollBar.DrawScrollBar: the bar's width, displayUnits/totalUnits of its height but at least
        // 10 pixels, moved down by scrollIndex), stands a chamfer higher on it (ThumbHeight).
        // Dragging it is still DFU's own.
        public static float ThumbHeight { get { return Surface3D.ButtonHeight + Surface3D.ButtonChamfer; } }

        void UpdateScrollBar(VerticalScrollBar bar, Texture texture)
        {
            Rect r = bar.Rectangle;
            Rect trackRect = TrackRect(bar, PanelGrab.Crop.height * Screen.height / NativeHeight);
            Vector3 topLeft, bottomRight;
            Vector2 uvTopLeft, uvBottomRight;
            if (!ToRoot(trackRect.xMin, trackRect.yMin, out topLeft, out uvTopLeft) | !ToRoot(trackRect.xMax, trackRect.yMax, out bottomRight, out uvBottomRight))
                return;
            AddWell(topLeft, bottomRight, 0f, false, true);
            Key track;
            if (!tracks.TryGetValue(bar, out track))
            {
                track = new Key();
                track.go = NewMeshObject("Scroll Track", keyMaterial, out track.mesh);
                track.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                tracks[bar] = track;
            }
            track.used = true;
            track.height = Surface3D.ButtonHeight;
            trackRects.Add(Rect.MinMaxRect(Mathf.Min(topLeft.x, bottomRight.x), Mathf.Min(topLeft.y, bottomRight.y),
                Mathf.Max(topLeft.x, bottomRight.x), Mathf.Max(topLeft.y, bottomRight.y)));
            BuildKey(track, topLeft, bottomRight, uvTopLeft, uvBottomRight, texture);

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
            key.height = ThumbHeight;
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

            // Its own sides: its picture's edge pixels all the way back, lit like the stone's
            if (key.ownSides)
                for (int k = 0; k < 16; k++)
                {
                    float a = Mathf.InverseLerp(x0, x1, keyVertices[k].x), b = Mathf.InverseLerp(y0, y1, keyVertices[k].y);
                    keyUVs[k] = new Vector2(Mathf.LerpUnclamped(u0, u1, Mathf.Clamp(a, OwnSideInset, 1f - OwnSideInset)), Mathf.LerpUnclamped(v0, v1, Mathf.Clamp(b, OwnSideInset, 1f - OwnSideInset)));
                    keyColors[k] = k < 8 ? OwnSideLit : OwnSideShaded;
                }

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

        const float OwnSideInset = 0.02f;
        static readonly Color OwnSideLit = new Color(0.8f, 0.8f, 0.8f, 1f), OwnSideShaded = new Color(0.55f, 0.55f, 0.55f, 1f);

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
            // A scroll is no stone tablet (UpdateScroll)
            if (block.gameObject.activeSelf == scrollShown) block.gameObject.SetActive(!scrollShown);
            if (scrollShown) return;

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
            block.Recesses = recesses;
            block.RecessDepth = RecessDepth;
            block.RecessChamfer = recessChamfer;
            block.RecessFloors = recessFloors;
            Vector3 position = block.transform.localPosition;
            if (position.z != topLeft.z) block.transform.localPosition = new Vector3(0f, 0f, topLeft.z);
            block.TightWells = tightWells;
            block.Holes = picHoles;
            block.GlassMaterial = GlassMaterial;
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
            wellKeys.Add(null);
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
