using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The pause menu (DaggerfallPauseOptionsWindow) built as the 3D object its picture draws (3D menus on), like
    // the rest window (Panel3D.Rest).
    //
    // OPTN00I0.IMG (150x84) is one stone slab with a 2-pixel bevel round it, seven raised buttons (Save, Load,
    // Exit, the Full Screen and Head Bobbing toggles, Controls, Continue), each framed by painted lines inside
    // its rect and up to two pixels outside it, three sunken slider tracks (sound, music, detail) and their labels. In 3D
    // the slab is a platform PlatformHeight above the plate, its bevel a chamfer, with a hole for each button and
    // track. The buttons are keys filling their holes exactly (lifted by KeyLift), their painted frames gone
    // (the outer line covered with the slab's stone). The tracks are troughs sunk into the platform (and the
    // plate under it), their painted sunken bevel a slope a picture pixel wide down to a floor showing the
    // picture (BuildRecesses), and DFU's level bar is a solid bar BarHeight tall standing on the floor, its top as
    // far below the platform as a key stands above it (Surface3D.ButtonChamfer); DFU's flat bar is hidden. The
    // picture's text stands out as voxels (the buttons' riding on their keys).
    public partial class Panel3D
    {
        // Art rects (x, y, width, height in OPTN00I0.IMG's pixels, y down): DFU's buttons, which match the art
        static readonly RectInt[] PauseKeysArt =
        {
            new RectInt(4, 4, 45, 16), new RectInt(52, 4, 46, 16), new RectInt(101, 4, 45, 16), // save, load, exit
            new RectInt(5, 47, 70, 8), new RectInt(76, 47, 70, 8),                               // full screen, head bobbing
            new RectInt(5, 60, 70, 17), new RectInt(76, 60, 70, 17),                             // controls, continue
        };
        // The sliders' sunken tracks, their dark top and light bottom rows included
        static readonly RectInt[] PauseTracksArt = { new RectInt(5, 23, 111, 5), new RectInt(5, 31, 111, 5), new RectInt(5, 39, 111, 5) };

        // Made on first use: static fields across a partial class's files initialise in no set order, and
        // this reads the arrays above (an exception here breaks every use of Panel3D)
        static FlatPicture pauseArtMade;
        static FlatPicture pauseArt { get { return pauseArtMade ?? (pauseArtMade = MakePauseArt()); } }

        // How many of a button's edge pixels inside its rect are painted bevel (Controls and Continue have two
        // light rows along the top)
        static readonly int[] PauseKeyRings = { 1, 1, 1, 1, 1, 2, 2 };
        // The toggles are mostly letters and their tick's black square, so their edges take the slab's stone
        // (their own clean pixels include the square, which left black specks along the keys' chamfers)
        static readonly bool[] PauseKeySlabStone = { false, false, false, true, true, false, false };

        static FlatPicture MakePauseArt()
        {
            // The slab (its 2-pixel bevel), the two pixels round each button (its outer lines, stone from the
            // slab), each button's inner lines, each track's bevel
            var areas = new List<RectInt> { new RectInt(0, 0, 150, 84) };
            var rings = new List<int> { 2 };
            var sources = new List<int> { -1 };
            foreach (RectInt k in PauseKeysArt)
            {
                areas.Add(new RectInt(k.x - 2, k.y - 2, k.width + 4, k.height + 4));
                rings.Add(2);
                sources.Add(0);
            }
            for (int i = 0; i < PauseKeysArt.Length; i++) { areas.Add(PauseKeysArt[i]); rings.Add(PauseKeyRings[i]); sources.Add(PauseKeySlabStone[i] ? 0 : -1); }
            foreach (RectInt t in PauseTracksArt) { areas.Add(t); rings.Add(1); sources.Add(-1); }
            return new FlatPicture("OPTN00I0.IMG", 150, 84, areas.ToArray(), rings.ToArray(), sources.ToArray());
        }

        static readonly FieldInfo pausePanelField = AccessTools.Field(typeof(DaggerfallPauseOptionsWindow), "optionsPanel");

        DaggerfallPauseOptionsWindow pauseWindow;
        Panel pausePanel;
        Texture2D pauseOriginal;
        Key pausePlatform, pauseTracks;
        Voxels pauseText;
        readonly Dictionary<Button, Voxels> pauseKeyText = new Dictionary<Button, Voxels>();
        readonly List<Rect> pauseHoles = new List<Rect>();
        // The tracks' recesses this frame (root space), whose floor is TrackFloor in front of the plate, and the
        // level bars standing in them, whose tops are TrackBarTop
        readonly List<Rect> trackRecesses = new List<Rect>();
        readonly List<Rect> trackBars = new List<Rect>();
        // Metres
        const float BarHeight = 0.004f;
        static float TrackBarTop { get { return PlatformHeight - Surface3D.ButtonChamfer; } }
        static float TrackFloor { get { return TrackBarTop - BarHeight; } }
        static readonly FieldInfo[] pauseBarFields =
        {
            AccessTools.Field(typeof(DaggerfallPauseOptionsWindow), "soundBar"),
            AccessTools.Field(typeof(DaggerfallPauseOptionsWindow), "musicBar"),
            AccessTools.Field(typeof(DaggerfallPauseOptionsWindow), "detailBar"),
        };
        // DFU's flat bars, hidden while the 3D ones stand in for them, and their colour
        readonly Dictionary<Panel, Color> hiddenBars = new Dictionary<Panel, Color>();
        Key pauseBars;
        Material barMaterial;
        // While a drag clicks a slider, DFU's click sound is muted (PauseSliderSilencePatch)
        public static bool MuteClicks;

        static bool PreparePauseArt()
        {
            return pauseArt.Prepare();
        }

        Panel PausePanel(UserInterfaceWindow window)
        {
            return pausePanelField != null && window != null ? pausePanelField.GetValue(window) as Panel : null;
        }

        // Which slider track a pause menu button is (DFU's 109.1 x 5.5 bar buttons), or -1
        int PauseTrack(Button button)
        {
            if (button.Size.y > 8f || button.Size.x < 100f) return -1;
            for (int i = 0; i < PauseTracksArt.Length; i++)
                if (Mathf.Abs(button.Position.y - PauseTracksArt[i].y) < 2f) return i;
            return -1;
        }

        // A slider's button gets no key: its track is a trough in the platform (UpdatePause), reaching into the
        // plate, so the plate has a hole there (no chamfer, not pressed: the trough's own surfaces show)
        bool PauseTrackWell(Button button)
        {
            int i = PauseTrack(button);
            Panel panel = PausePanel(currentWindow);
            if (i < 0) return false;
            if (panel == null) return true;
            Rect p = panel.Rectangle;
            Rect r = ArtRect(p, p.width / pauseArt.width, p.height / pauseArt.height, PauseTracksArt[i]);
            Vector3 a, b;
            Vector2 uv;
            if (ToRoot(r.xMin, r.yMin, out a, out uv) & ToRoot(r.xMax, r.yMax, out b, out uv))
                AddWell(a, b, 0f, false, true);
            return true;
        }

        // A slider's button under a layout position, in the shown pause menu
        Button TrackButtonAt(Vector2 cursor)
        {
            if (!pausePopup) return null;
            foreach (Button button in found)
                if (PauseTrack(button) >= 0 && button.Rectangle.Contains(cursor)) return button;
            return null;
        }

        // How far in front of the panel's face a slider's bar top is under a layout position (metres, the rig's
        // own), 0 off them: a fingertip presses there (VRUIInput.ThumbSurface), over the bar or the empty floor
        public static float TrackSurfaceAt(Vector2 cursor)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f || p.TrackButtonAt(cursor) == null) return 0f;
            return Surface3D.PlateHeight + TrackBarTop;
        }

        // Dragging a slider: a press (fingertip on a trough's floor, or the laser's trigger) that starts on one
        // sets the level under the pointer as it moves, through the button's own click (DFU sets the level from
        // where along it it's clicked, but only on mouse down). Volume moves in VolumeStep steps, detail by
        // quality level, each step a click and a tick of the controller.
        const float VolumeStep = 0.05f;
        Button slideButton;
        float slideValue;
        static MethodInfo mouseClick;

        void UpdateTrackSlide()
        {
            if (VRUIInput.ButtonDown)
            {
                slideButton = VRUIInput.Active ? TrackButtonAt(VRUIInput.Cursor) : null;
                slideValue = -1f;
            }
            if (slideButton == null || !VRUIInput.Button || !slideButton.Enabled || !found.Contains(slideButton))
            {
                slideButton = null;
                return;
            }
            if (!VRUIInput.Active) return;
            Rect r = slideButton.Rectangle;
            if (r.width <= 0f) return;
            float t = Mathf.Clamp01((VRUIInput.Cursor.x - r.xMin) / r.width);
            int levels = QualitySettings.names.Length;
            float value = PauseTrack(slideButton) == 2 && levels > 1
                ? Mathf.Round(t * (levels - 1)) / (levels - 1)
                : Mathf.Round(t / VolumeStep) * VolumeStep;
            if (Mathf.Abs(value - slideValue) < 1e-4f) return;
            bool first = slideValue < 0f;
            slideValue = value;
            // The press itself already clicked where it landed
            if (first) return;
            if (mouseClick == null)
                mouseClick = AccessTools.Method(typeof(BaseScreenComponent), "MouseClick", new[] { typeof(Vector2) });
            if (mouseClick == null) return;
            try
            {
                // The button plays its own ClickSound (ButtonPressEffect gives every button one), the handler
                // DFU's ButtonClick: both muted for a drag's steps
                AudioClip sound = slideButton.ClickSound;
                slideButton.ClickSound = null;
                MuteClicks = true;
                try { mouseClick.Invoke(slideButton, new object[] { new Vector2(value * slideButton.Size.x, slideButton.Size.y / 2f) }); }
                finally { slideButton.ClickSound = sound; }
                MuteClicks = false;
                VRControls.Haptic(VRUIInput.PokeActive ? VRUIInput.PokeHand : VRUIInput.ActiveHand, 0.01f, 0.25f);
            }
            catch (System.Exception e)
            {
                MuteClicks = false;
                Plugin.LoggerInstance.LogWarning("Pause slider: click failed: " + e.Message);
                mouseClick = null;
                slideButton = null;
            }
        }

        // Called each frame from LateUpdate with the top window when 3D menus are showing it, null otherwise
        void UpdatePause(UserInterfaceWindow window)
        {
            DaggerfallPauseOptionsWindow pause = window as DaggerfallPauseOptionsWindow;
            if (pause != pauseWindow) RestorePause();
            Panel shown = pause != null ? PausePanel(pause) : null;
            if (shown == null || !shown.Enabled)
            {
                SetPauseObjects(false);
                slideButton = null;
                return;
            }
            UpdateTrackSlide();
            pauseWindow = pause;
            FlatPicture art = pauseArt;
            if (shown.BackgroundTexture != art.flat)
            {
                pauseOriginal = shown.BackgroundTexture;
                pausePanel = shown;
                if (pauseOriginal != null) art.flat.filterMode = pauseOriginal.filterMode;
                shown.BackgroundTexture = art.flat;
            }
            SetPauseObjects(true);

            Rect panel = shown.Rectangle;
            float px = panel.width / art.width, py = panel.height / art.height;
            float back = FaceZ() - Surface3D.PlateHeight, top = back - PlatformHeight;
            string signature = Signature(panel) + "|" + art.img;

            var holesArt = new List<RectInt>(PauseKeysArt);
            holesArt.AddRange(PauseTracksArt);
            if (pausePlatform == null)
            {
                pausePlatform = new Key();
                pausePlatform.go = NewMeshObject("Pause Platform", keyMaterial, out pausePlatform.mesh);
                pausePlatform.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
            }
            Vector3 a, b;
            Vector2 uvA, uvB, uv;
            if (!ToRoot(panel.xMin, panel.yMin, out a, out uvA) | !ToRoot(panel.xMax, panel.yMax, out b, out uvB))
                pausePlatform.mesh.Clear();
            else
            {
                pauseHoles.Clear();
                foreach (RectInt h in holesArt)
                {
                    Rect hr = ArtRect(panel, px, py, h);
                    Vector3 ha, hb;
                    ToRoot(hr.xMin, hr.yMin, out ha, out uv);
                    ToRoot(hr.xMax, hr.yMax, out hb, out uv);
                    Rect root = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
                    pauseHoles.Add(root);
                    platformHoles.Add(root);
                }
                raised.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
                // The bevel was two picture pixels wide
                Vector3 pixelEnd;
                ToRoot(panel.xMin + 2f * px, panel.yMin, out pixelEnd, out uv);
                float chamfer = Mathf.Min(Mathf.Abs(pixelEnd.x - a.x), PlatformHeight * 0.8f);
                BuildPlatformWithHoles(pausePlatform.mesh, a, b, uvA, uvB, pauseHoles, back, PlatformHeight, chamfer);

                // The tracks: recesses filling their holes, a picture pixel of slope down to the floor
                if (pauseTracks == null)
                {
                    pauseTracks = new Key();
                    pauseTracks.go = NewMeshObject("Pause Tracks", keyMaterial, out pauseTracks.mesh);
                }
                var recesses_ = new List<Rect>();
                for (int t = 0; t < PauseTracksArt.Length; t++)
                {
                    Rect hole = pauseHoles[PauseKeysArt.Length + t];
                    recesses_.Add(hole);
                    trackRecesses.Add(hole);
                }
                Vector3 pixelDown;
                ToRoot(panel.xMin, panel.yMin + py, out pixelDown, out uv);
                float slopeX = Mathf.Abs(pixelEnd.x - a.x) / 2f, slopeY = Mathf.Abs(pixelDown.y - a.y);
                BuildRecesses(pauseTracks.mesh, recesses_, a, b, uvA, uvB, top, Surface3D.ButtonChamfer + BarHeight, slopeX, slopeY);
                UpdatePauseBars(pause, recesses_, back - TrackFloor, slopeX, slopeY);
            }

            // The picture's text on the platform (the slider labels)
            if (pauseText == null) pauseText = NewVoxels("Pause Text", root);
            if (pauseText.signature != signature)
            {
                pauseText.signature = signature;
                VoxelBuilder vb = new VoxelBuilder(art.width, art.height);
                for (int y = 0; y < art.height; y++)
                    for (int x = 0; x < art.width; x++)
                    {
                        if (!art.IsText(x, y) || InAny(holesArt, x, y)) continue;
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, top,
                            art.IsText(x - 1, y), art.IsText(x + 1, y), art.IsText(x, y - 1), art.IsText(x, y + 1), x, art.height - 1 - y);
                    }
                vb.Apply(pauseText, art.colours);
            }

            // The buttons' letters, on their keys (DFU's buttons sit at their art rects in the options panel)
            foreach (Button button in found)
            {
                if (button.Parent != shown) continue;
                foreach (RectInt k in PauseKeysArt)
                    if (Mathf.Abs(button.Position.x - k.x) < 0.5f && Mathf.Abs(button.Position.y - k.y) < 0.5f)
                    {
                        PictureKeyLetters(button, k, art, panel, px, py, signature, pauseKeyText);
                        break;
                    }
            }
        }

        // The level bars as solid bars on the troughs' floors, kept inside the floor (DFU's reach a little onto
        // the bottom slope)
        void UpdatePauseBars(DaggerfallPauseOptionsWindow pause, List<Rect> troughs, float floorZ, float slopeX, float slopeY)
        {
            if (pauseBars == null)
            {
                barMaterial = VRShaders.SolidMaterial("DFUVR Pause Bars", StoneBlock.OpaqueQueue, 0f, "UI/Default");
                barMaterial.mainTexture = Texture2D.whiteTexture;
                pauseBars = new Key();
                pauseBars.go = NewMeshObject("Pause Bars", barMaterial, out pauseBars.mesh);
            }
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var faces = new List<int>();
            float barTop = floorZ - BarHeight;
            System.Action<Vector3, Vector3, Vector3, Vector3, Color, Vector3> quad = (p, q, r, s_, c, normal) =>
            {
                int i = vertices.Count;
                vertices.Add(p); vertices.Add(q); vertices.Add(r); vertices.Add(s_);
                for (int k = 0; k < 4; k++) colors.Add(c);
                Quad(faces, vertices, i, normal);
            };
            for (int i = 0; i < pauseBarFields.Length && i < troughs.Count; i++)
            {
                Panel bar = pauseBarFields[i] != null ? pauseBarFields[i].GetValue(pause) as Panel : null;
                if (bar == null) continue;
                Color colour;
                if (!hiddenBars.TryGetValue(bar, out colour))
                {
                    colour = bar.BackgroundColor;
                    hiddenBars[bar] = colour;
                }
                bar.BackgroundColor = Color.clear;
                Rect r = bar.Rectangle;
                if (r.width <= 0f || r.height <= 0f) continue;
                Vector3 ra, rb;
                Vector2 uv;
                ToRoot(r.xMin, r.yMin, out ra, out uv);
                ToRoot(r.xMax, r.yMax, out rb, out uv);
                Rect floor = troughs[i];
                float x0 = Mathf.Max(Mathf.Min(ra.x, rb.x), floor.xMin + slopeX), x1 = Mathf.Min(Mathf.Max(ra.x, rb.x), floor.xMax - slopeX);
                float y0 = Mathf.Max(Mathf.Min(ra.y, rb.y), floor.yMin + slopeY), y1 = Mathf.Min(Mathf.Max(ra.y, rb.y), floor.yMax - slopeY);
                if (x1 <= x0 || y1 <= y0) continue;
                trackBars.Add(Rect.MinMaxRect(x0, y0, x1, y1));
                colour.a = 1f;
                quad(new Vector3(x0, y0, barTop), new Vector3(x0, y1, barTop), new Vector3(x1, y1, barTop), new Vector3(x1, y0, barTop), colour, Vector3.back);
                quad(new Vector3(x0, y1, floorZ), new Vector3(x1, y1, floorZ), new Vector3(x1, y1, barTop), new Vector3(x0, y1, barTop), colour * TopChamfer, Vector3.up);
                quad(new Vector3(x0, y0, floorZ), new Vector3(x0, y1, floorZ), new Vector3(x0, y1, barTop), new Vector3(x0, y0, barTop), colour * LeftChamfer, Vector3.left);
                quad(new Vector3(x1, y1, floorZ), new Vector3(x1, y0, floorZ), new Vector3(x1, y0, barTop), new Vector3(x1, y1, barTop), colour * RightChamfer, Vector3.right);
                quad(new Vector3(x1, y0, floorZ), new Vector3(x0, y0, floorZ), new Vector3(x0, y0, barTop), new Vector3(x1, y0, barTop), colour * BottomChamfer, Vector3.down);
            }
            Mesh mesh = pauseBars.mesh;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces, 0, false);
            mesh.RecalculateBounds();
        }

        void RestorePauseBars()
        {
            foreach (KeyValuePair<Panel, Color> pair in hiddenBars)
                if (pair.Key != null) pair.Key.BackgroundColor = pair.Value;
            hiddenBars.Clear();
        }

        void SetPauseObjects(bool show)
        {
            if (pauseBars != null && pauseBars.go.activeSelf != show) pauseBars.go.SetActive(show);
            if (pausePlatform != null && pausePlatform.go.activeSelf != show) pausePlatform.go.SetActive(show);
            if (pauseText != null && pauseText.go.activeSelf != show) pauseText.go.SetActive(show);
            if (pauseTracks != null && pauseTracks.go.activeSelf != show) pauseTracks.go.SetActive(show);
        }

        // Sunken rects in a platform's top (at z top): four slopes, slopeX across and slopeY high, down depth to a
        // floor, all showing the picture (UVs as the platform's top: corner/opposite and their UVs). The slopes are
        // shaded like a key's chamfers turned inside out: the one under the top edge faces down, the one above the
        // bottom edge up
        void BuildRecesses(Mesh mesh, List<Rect> rects, Vector3 corner, Vector3 opposite, Vector2 uvCorner, Vector2 uvOpposite, float top, float depth, float slopeX, float slopeY, bool withFloor = true)
        {
            float x0 = Mathf.Min(corner.x, opposite.x), x1 = Mathf.Max(corner.x, opposite.x);
            float y0 = Mathf.Min(corner.y, opposite.y), y1 = Mathf.Max(corner.y, opposite.y);
            float u0 = corner.x <= opposite.x ? uvCorner.x : uvOpposite.x, u1 = corner.x <= opposite.x ? uvOpposite.x : uvCorner.x;
            float v0 = corner.y <= opposite.y ? uvCorner.y : uvOpposite.y, v1 = corner.y <= opposite.y ? uvOpposite.y : uvCorner.y;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var faces = new List<int>();
            System.Action<Vector3, Vector3, Vector3, Vector3, Color> quad = (p, q, r, s_, shade) =>
            {
                int i = vertices.Count;
                foreach (Vector3 v in new[] { p, q, r, s_ })
                {
                    vertices.Add(v);
                    uvs.Add(new Vector2(Mathf.LerpUnclamped(u0, u1, Mathf.InverseLerp(x0, x1, v.x)), Mathf.LerpUnclamped(v0, v1, Mathf.InverseLerp(y0, y1, v.y))));
                    colors.Add(shade);
                }
                Quad(faces, vertices, i, Vector3.back);
            };
            float floor = top + depth;
            foreach (Rect r in rects)
            {
                float sx = Mathf.Min(slopeX, r.width / 3f), sy = Mathf.Min(slopeY, r.height / 3f);
                float ax = r.xMin, bx = r.xMax, ay = r.yMin, by = r.yMax;
                float ix0 = ax + sx, ix1 = bx - sx, iy0 = ay + sy, iy1 = by - sy;
                // Root y is up: the top edge is at by
                quad(new Vector3(ax, by, top), new Vector3(bx, by, top), new Vector3(ix1, iy1, floor), new Vector3(ix0, iy1, floor), BottomChamfer);
                quad(new Vector3(ax, ay, top), new Vector3(ax, by, top), new Vector3(ix0, iy1, floor), new Vector3(ix0, iy0, floor), RightChamfer);
                quad(new Vector3(bx, by, top), new Vector3(bx, ay, top), new Vector3(ix1, iy0, floor), new Vector3(ix1, iy1, floor), LeftChamfer);
                quad(new Vector3(bx, ay, top), new Vector3(ax, ay, top), new Vector3(ix0, iy0, floor), new Vector3(ix1, iy0, floor), TopChamfer);
                if (withFloor)
                    quad(new Vector3(ix0, iy0, floor), new Vector3(ix0, iy1, floor), new Vector3(ix1, iy1, floor), new Vector3(ix1, iy0, floor), Color.white);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces, 0, false);
            mesh.RecalculateBounds();
        }

        // DFU's picture back, when the window closes, another window covers it or 3D menus go off
        void RestorePause()
        {
            if (pausePanel != null && pauseOriginal != null && pausePanel.BackgroundTexture == pauseArt.flat)
                pausePanel.BackgroundTexture = pauseOriginal;
            RestorePauseBars();
            pauseWindow = null;
            pausePanel = null;
            pauseOriginal = null;
        }
    }
}

namespace DFUVR
{
    // No click sound for each step of a pause menu slider's drag (the press itself still clicks)
    [HarmonyPatch]
    static class PauseSliderSilencePatch
    {
        static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(DaggerfallUI), "PlayOneShot", new[] { typeof(DaggerfallWorkshop.SoundClips) });
        }

        static bool Prepare()
        {
            return TargetMethod() != null;
        }

        static bool Prefix()
        {
            return !Panel3D.MuteClicks;
        }
    }
}
