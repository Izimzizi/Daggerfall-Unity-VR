using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The fast travel window (DaggerfallTravelPopUp) built as the 3D object its picture draws (3D menus on).
    //
    // TRAV0I04.IMG is stone strips with a one-pixel bevel round each (light top and right, dark bottom and left)
    // and yellow text with a drop shadow, on black gaps. In 3D each strip is a platform raised off the plate,
    // its bevel a real chamfer, and the text stands out of it as voxels a little above the platform; the
    // choices' cells are platforms with a hole where their square (the toggle key) sits. The 2D shading is
    // taken out of the picture (PrepareTravelArt): bevels and text covered with stone copied from the platforms'
    // clean parts (the voxels are the text, in the picture's own colours), the squares' frames one colour,
    // Begin's and Exit's letters covered with their own surface. The text's drop shadows stay, as if cast by the
    // raised letters. Gold, cost and time are DFU's labels: they're hidden and drawn as voxels (without a
    // shadow, like DFU draws them).
    // Every key in the window is raised by the platforms' height so the squares and Begin/Exit are flush with them.
    public partial class Panel3D
    {
        // Metres
        const float PlatformHeight = 0.003f;
        const float TextHeight = 0.0012f;
        // The 3D windows keep their pictures' painted bevels and shading (only the writing, redrawn as voxels,
        // is covered): the 3D shapes follow the art, which still looks exactly as it does flat
        const bool KeepShading = true;

        const int ArtWidth = 223, ArtHeight = 96;
        const string TravelImg = "TRAV0I04.IMG";

        // Art rects (x, y, width, height in TRAV0I04.IMG's pixels, y down)
        static readonly RectInt[] TravelStrips =
        {
            new RectInt(0, 0, 223, 10),                                 // title
            new RectInt(0, 12, 110, 10), new RectInt(113, 12, 110, 10),  // speed, transport
            new RectInt(10, 22, 100, 10), new RectInt(10, 32, 100, 10),  // cautiously, recklessly
            new RectInt(123, 22, 100, 10), new RectInt(123, 32, 100, 10), // foot/horse, ship
            new RectInt(0, 44, 223, 10),                                 // night
            new RectInt(10, 54, 100, 10), new RectInt(123, 54, 100, 10), // inns, camp out
            new RectInt(0, 66, 169, 10), new RectInt(0, 76, 169, 10), new RectInt(0, 86, 169, 10), // gold, cost, time
        };
        // The choices' cells: a bevelled 10x10 square with the toggle's 6x6 square 2 pixels in
        static readonly Vector2Int[] TravelCells =
        {
            new Vector2Int(0, 22), new Vector2Int(0, 32), new Vector2Int(113, 22), new Vector2Int(113, 32),
            new Vector2Int(0, 54), new Vector2Int(113, 54),
        };
        const int CellSize = 10, CellSquareInset = 2, CellSquareSize = 6;
        static readonly RectInt TravelBeginArt = new RectInt(171, 66, 52, 14), TravelExitArt = new RectInt(171, 81, 52, 14);
        // Begin and Exit are each painted as a button in a sunken well inside a raised frame: their keys are the
        // whole frame (TravelKeyRect), built with the well and button (TravelFramed, Panel3D.ExitFrame)
        static readonly RectInt[] TravelFrames = { new RectInt(171, 66, 52, 15), new RectInt(171, 81, 52, 15) };
        static readonly RectInt[] TravelWells = { new RectInt(173, 68, 48, 11), new RectInt(173, 83, 48, 11) };
        static readonly RectInt[] TravelButtons = { new RectInt(174, 69, 46, 9), new RectInt(174, 84, 46, 9) };

        // 0 for Begin, 1 for Exit, else -1
        int TravelFramedIndex(Button button)
        {
            if (travelWindow == null || travelPanel == null) return -1;
            if (travelBeginField != null && ReferenceEquals(travelBeginField.GetValue(travelWindow), button)) return 0;
            if (travelExitField != null && ReferenceEquals(travelExitField.GetValue(travelWindow), button)) return 1;
            return -1;
        }

        Rect TravelArt(RectInt art)
        {
            Rect panel = travelPanel.Rectangle;
            return ArtRect(panel, panel.width / ArtWidth, panel.height / ArtHeight, art);
        }

        // Begin's or Exit's key: its whole frame (layout pixels), else null
        Rect? TravelKeyRect(Button button)
        {
            int i = TravelFramedIndex(button);
            return i < 0 ? (Rect?)null : TravelArt(TravelFrames[i]);
        }

        bool TravelFramed(Button button, out Rect well, out Rect inner)
        {
            well = inner = new Rect();
            int i = travelPopup ? TravelFramedIndex(button) : -1;
            if (i < 0) return false;
            well = TravelArt(TravelWells[i]);
            inner = TravelArt(TravelButtons[i]);
            return true;
        }
        // The text's main yellow (palette 146)
        static readonly Color32 TravelYellow = new Color32(226, 220, 0, 255);

        static readonly FieldInfo travelPanelField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "travelPanel");
        static readonly FieldInfo travelBeginField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "beginButton");
        static readonly FieldInfo travelExitField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "exitButton");
        // The label's own glyph places (TextLabel.GlyphLayoutData: x, y in its unscaled pixels, code)
        static readonly FieldInfo glyphLayoutField = AccessTools.Field(typeof(TextLabel), "glyphLayout");
        static FieldInfo glyphCode;
        static readonly FieldInfo[] travelLabelFields =
        {
            AccessTools.Field(typeof(DaggerfallTravelPopUp), "availableGoldLabel"),
            AccessTools.Field(typeof(DaggerfallTravelPopUp), "tripCostLabel"),
            AccessTools.Field(typeof(DaggerfallTravelPopUp), "travelTimeLabel"),
        };

        // The picture with its 2D shading taken out, and which of its pixels are text (index x + y * ArtWidth, y down)
        static Texture2D travelFlat, travelTextColours;
        // The picture as it is (bottom row first)
        static Color32[] travelOriginal32;
        static bool[] travelText;
        static bool travelArtFailed;

        DaggerfallTravelPopUp travelWindow;
        Panel travelPanel;
        Texture2D travelOriginal;
        // Labels drawn as voxels instead
        readonly List<TextLabel> travelHidden = new List<TextLabel>();
        // Raised platforms this frame (root space), for SurfaceAt
        readonly List<Rect> raised = new List<Rect>();

        class Voxels
        {
            public GameObject go;
            public Mesh mesh;
            public Material material;
            public string signature;
        }

        // Strips, then cells (each with its hole)
        readonly List<Key> travelPlatforms = new List<Key>();
        Voxels travelArtText;
        readonly Voxels[] travelLabelText = new Voxels[3];
        // Begin's and Exit's letters, children of their keys
        readonly Dictionary<Button, Voxels> travelKeyText = new Dictionary<Button, Voxels>();

        // Whether the travel window is being drawn in 3D: its keys stand as high as its platforms
        bool travel3D;

        float KeyLift { get { return travel3D || restPopup || pausePopup ? PlatformHeight : 0f; } }
        // The lift of the key in a well at a point (root space)
        float WellLift(Vector2 at)
        {
            if (picturePopup)
            {
                foreach (Rect r in picLiftAreas)
                    if (r.Contains(at)) return PicturePlatformHeight;
                return 0f;
            }
            foreach (Rect r in unliftedWells)
                if (r.Contains(at)) return 0f;
            return KeyLift;
        }
        // Wells this frame whose keys aren't lifted although the window's are (travel's Begin and Exit)
        readonly List<Rect> unliftedWells = new List<Rect>();

        // Called each frame from LateUpdate with the top window when 3D menus are showing, null otherwise
        void UpdateTravel(UserInterfaceWindow window)
        {
            DaggerfallTravelPopUp popup = window as DaggerfallTravelPopUp;
            if (popup != travelWindow) RestoreTravel();
            travel3D = popup != null && PrepareTravelArt();
            if (!travel3D)
            {
                SetTravelObjects(false);
                return;
            }

            // DFU sets a window up on its first frame, so its panel can turn up a frame after the window
            travelWindow = popup;
            if (travelPanel == null)
                travelPanel = travelPanelField != null ? travelPanelField.GetValue(popup) as Panel : null;
            if (travelPanel == null) { travel3D = false; return; }

            // The flattened picture instead of DFU's, and its labels as voxels instead of text
            if (travelPanel.BackgroundTexture != travelFlat)
            {
                travelOriginal = travelPanel.BackgroundTexture;
                if (travelOriginal != null) travelFlat.filterMode = travelOriginal.filterMode;
                travelPanel.BackgroundTexture = travelFlat;
            }
            SetTravelObjects(true);

            Rect panel = travelPanel.Rectangle;
            float px = panel.width / ArtWidth, py = panel.height / ArtHeight;
            float back = FaceZ() - Surface3D.PlateHeight;

            // Platforms
            int k = 0;
            foreach (RectInt strip in TravelStrips)
                TravelPlatform(k++, ArtRect(panel, px, py, strip), Rect.zero, back);
            foreach (Vector2Int cell in TravelCells)
            {
                RectInt outer = new RectInt(cell.x, cell.y, CellSize, CellSize);
                RectInt hole = new RectInt(cell.x + CellSquareInset, cell.y + CellSquareInset, CellSquareSize, CellSquareSize);
                TravelPlatform(k++, ArtRect(panel, px, py, outer), ArtRect(panel, px, py, hole), back);
            }

            // The picture's text, on the platforms
            float top = back - PlatformHeight;
            string signature = Signature(panel);
            if (travelArtText == null) travelArtText = NewVoxels("Travel Text", root);
            if (travelArtText.signature != signature)
            {
                travelArtText.signature = signature;
                VoxelBuilder vb = new VoxelBuilder(ArtWidth, ArtHeight);
                for (int y = 0; y < ArtHeight; y++)
                    for (int x = 0; x < ArtWidth; x++)
                        if (travelText[x + y * ArtWidth] && !InArt(TravelBeginArt, x, y) && !InArt(TravelExitArt, x, y))
                            vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, top, IsText(x - 1, y), IsText(x + 1, y), IsText(x, y - 1), IsText(x, y + 1), x, ArtHeight - 1 - y);
                vb.Apply(travelArtText, travelTextColours);
            }

            // Gold, cost and time
            for (int i = 0; i < travelLabelFields.Length; i++)
            {
                TextLabel label = travelLabelFields[i] != null ? travelLabelFields[i].GetValue(popup) as TextLabel : null;
                if (label == null) continue;
                if (label.Enabled) { label.Enabled = false; travelHidden.Add(label); }
                if (travelLabelText[i] == null) travelLabelText[i] = NewVoxels("Travel Label", root);
                Voxels voxels = travelLabelText[i];
                RectInt strip = TravelStrips[TravelStrips.Length - 3 + i];
                LabelVoxels(voxels, label, top, signature, h => LabelColours(voxels, strip, h));
            }

            // Begin's and Exit's letters ride on their keys
            KeyLetters(travelBeginField, TravelBeginArt, panel, px, py, signature);
            KeyLetters(travelExitField, TravelExitArt, panel, px, py, signature);
        }

        void KeyLetters(FieldInfo field, RectInt art, Rect panel, float px, float py, string signature)
        {
            Button button = field != null ? field.GetValue(travelWindow) as Button : null;
            Key key;
            if (button == null || !keys.TryGetValue(button, out key) || key.go == null) return;
            Voxels letters;
            if (!travelKeyText.TryGetValue(button, out letters) || letters.go == null)
            {
                letters = NewVoxels("Key Letters", key.go.transform);
                travelKeyText[button] = letters;
            }
            // Built on the panel's face; moved out with the key's top
            letters.go.transform.localPosition = new Vector3(0f, 0f, -key.height);
            if (letters.signature == signature) return;
            letters.signature = signature;
            float face = FaceZ();
            VoxelBuilder vb = new VoxelBuilder(ArtWidth, ArtHeight);
            for (int y = art.yMin; y < art.yMax; y++)
                for (int x = art.xMin; x < art.xMax; x++)
                    if (travelText[x + y * ArtWidth])
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, face, IsText(x - 1, y), IsText(x + 1, y), IsText(x, y - 1), IsText(x, y + 1), x, ArtHeight - 1 - y);
            vb.Apply(letters, travelTextColours);
        }

        // Where a label may be, when that isn't where DFU has it (layout pixels): its room, and the x it's centred on if
        // that leaves it in there
        struct LabelSpace
        {
            public Rect rect;
            public float centre;
        }

        // The rows a font's capitals have ink in, from top up to bottom
        static void CapitalRows(DaggerfallFont font, ref int top, ref int bottom)
        {
            if (!font.HasGlyph('H')) return;
            DaggerfallFont.GlyphInfo glyph = font.GetGlyph('H');
            int height = font.GlyphHeight, first = -1, last = -1;
            if (glyph.colors == null || glyph.colors.Length < glyph.width * height) return;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < glyph.width; x++)
                    if (GlyphPixel(glyph.colors, glyph.width, height, x, y)) { if (first < 0) first = y; last = y; }
            if (first < 0) return;
            top = first;
            bottom = last + 1;
        }

        // A label's text as voxels, from DFU's classic font, laid out as DFU lays that out whichever font it draws the
        // label in: its smooth (SDF) one is narrower, and the classic letters put at its places run into each other
        // colours: the glyph rows' colour texture (VoxelBuilder's bands) for the font's height. With a shadow
        // (Voxels to draw it in), a label DFU draws with a drop shadow gets one: flat on the surface, offset by
        // the label's ShadowPosition, in its ShadowColor
        void LabelVoxels(Voxels voxels, TextLabel label, float z, string signature, System.Func<int, Texture2D> colours, Voxels shadow = null, Rect? centreIn = null, Color32? painted = null, int down = 0, LabelSpace? space = null)
        {
            DaggerfallFont font = label.Font;
            string text = label.Text ?? string.Empty;
            Rect r = label.Rectangle;
            string sig = signature + "|" + text + "|" + r + "|" + label.TextColor + "|" + centreIn + (space.HasValue ? "|" + space.Value.rect + space.Value.centre : "");
            if (voxels.signature == sig || font == null) return;
            voxels.signature = sig;
            float sx = label.LocalScale.x * label.TextScale, sy = label.LocalScale.y * label.TextScale;
            int height = font.GlyphHeight;
            VoxelBuilder vb = new VoxelBuilder(1, height);
            // The glyphs DFU shows (its layout: what fits of the text), each after the last with the classic font's
            // spacing
            var places = new List<float>();
            var codes = new List<int>();
            System.Collections.IList layout = glyphLayoutField != null ? glyphLayoutField.GetValue(label) as System.Collections.IList : null;
            if (layout != null && layout.Count > 0)
            {
                if (glyphCode == null) glyphCode = AccessTools.Field(layout[0].GetType(), "code");
                if (glyphCode != null)
                    foreach (object g in layout) codes.Add((int)glyphCode.GetValue(g));
            }
            if (codes.Count == 0)
                foreach (char c in text) codes.Add(c);
            float advance = 0f, most = label.MaxWidth > 0 ? label.MaxWidth / label.TextScale + 1f : float.PositiveInfinity;
            for (int k = 0; k < codes.Count; k++)
            {
                codes[k] = ClassicCode(font, codes[k]);
                float wide = font.HasGlyph(codes[k]) ? font.GetGlyph(codes[k]).width : 0f;
                if (advance + wide > most) { codes.RemoveRange(k, codes.Count - k); break; }
                places.Add(advance);
                advance += wide + ClassicSpacing;
            }
            // A label DFU centres or sets to the right is as wide as the font it draws it in
            if (sx > 0f && label.HorizontalAlignment != HorizontalAlignment.None && label.HorizontalAlignment != HorizontalAlignment.Left)
            {
                float spare = Mathf.Round(r.width / sx - advance);
                r.x += (label.HorizontalAlignment == HorizontalAlignment.Center ? Mathf.Floor(spare / 2f) : spare) * sx;
            }

            float end = float.NegativeInfinity;
            // Inked pixels in the label's own pixels (x from its left, y down)
            var ink = new HashSet<Vector2Int>();
            for (int k = 0; k < codes.Count; k++)
            {
                int code = codes[k];
                if (!font.HasGlyph(code)) continue;
                DaggerfallFont.GlyphInfo glyph = font.GetGlyph(code);
                int width = glyph.width;
                Color32[] colors = glyph.colors;
                if (colors == null || colors.Length < width * height) continue;
                // The glyph's inked columns
                int firstInk = width, lastInk = -1;
                for (int gx = 0; gx < width; gx++)
                    for (int gy = 0; gy < height; gy++)
                        if (GlyphPixel(colors, width, height, gx, gy)) { firstInk = Mathf.Min(firstInk, gx); lastInk = Mathf.Max(lastInk, gx); }
                if (lastInk < 0) continue;
                float pen = Mathf.Round(places[k]);
                if (pen + firstInk < end + 1f) pen = end + 1f - firstInk;
                end = pen + lastInk + 1f;
                for (int gy = 0; gy < height; gy++)
                    for (int gx = 0; gx < width; gx++)
                        if (GlyphPixel(colors, width, height, gx, gy))
                            ink.Add(new Vector2Int((int)pen + gx, gy));
            }

            r.y += down * sy;

            // Centred across a rect: the inked columns' middle on its middle, in whole pixels
            if (centreIn.HasValue && ink.Count > 0 && sx > 0f)
            {
                int minX = int.MaxValue, maxX = int.MinValue;
                foreach (Vector2Int c in ink) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); }
                Rect c_ = centreIn.Value;
                r.x = c_.x + Mathf.Round((c_.width / sx - (maxX - minX + 1)) / 2f) * sx - minX * sx;
            }

            // Within a space of its own: smaller when it's too wide for it, under its centre as far as it can be, and
            // its capitals halfway down it
            if (space.HasValue && ink.Count > 0 && sx > 0f)
            {
                int minX = int.MaxValue, maxX = int.MinValue;
                foreach (Vector2Int c in ink) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); }
                int top = 0, bottom = height;
                CapitalRows(font, ref top, ref bottom);
                Rect room = space.Value.rect;
                float wide = (maxX - minX + 1) * sx, scale = Mathf.Min(1f, room.width / wide);
                float left = Mathf.Clamp(space.Value.centre - wide * scale / 2f, room.xMin, room.xMax - wide * scale), above = room.center.y - (top + bottom) / 2f * sy * scale;
                // (whole ones lie on the picture's pixels)
                if (scale == 1f) { left = room.xMin + Mathf.Round((left - room.xMin) / sx) * sx; above = room.yMin + Mathf.Floor((above - room.yMin) / sy) * sy; }
                sx *= scale;
                sy *= scale;
                r.x = left - minX * sx;
                r.y = above;
            }

            // The letters (DFU draws these numbers without a shadow)
            foreach (Vector2Int c in ink)
                vb.AddPixel(this, r.x + c.x * sx, r.y + c.y * sy, sx, sy, z,
                    ink.Contains(new Vector2Int(c.x - 1, c.y)), ink.Contains(new Vector2Int(c.x + 1, c.y)),
                    ink.Contains(new Vector2Int(c.x, c.y - 1)), ink.Contains(new Vector2Int(c.x, c.y + 1)), 0, height - 1 - c.y);
            vb.Apply(voxels, colours(height));

            if (shadow == null) return;
            Vector2Int own = new Vector2Int(Mathf.RoundToInt(label.ShadowPosition.x), Mathf.RoundToInt(label.ShadowPosition.y));
            VoxelBuilder sb = new VoxelBuilder(1, 1);
            if (painted.HasValue || own != Vector2Int.zero)
            {
                var dark = new HashSet<Vector2Int>();
                foreach (Vector2Int c in ink)
                    foreach (Vector2Int o in painted.HasValue ? PaintedShadow : new[] { own })
                        if (!ink.Contains(c + o)) dark.Add(c + o);
                foreach (Vector2Int c in dark)
                    sb.AddPixel(this, r.x + c.x * sx, r.y + c.y * sy, sx, sy, z, dark.Contains(new Vector2Int(c.x - 1, c.y)), dark.Contains(new Vector2Int(c.x + 1, c.y)),
                        dark.Contains(new Vector2Int(c.x, c.y - 1)), dark.Contains(new Vector2Int(c.x, c.y + 1)), 0, 0, ShadowHeight);
            }
            Color32 sc = painted ?? (Color32)label.ShadowColor;
            sc.a = 255;
            sb.Apply(shadow, Banded(new[] { sc }, 1, 1, shadow.material.mainTexture as Texture2D));
        }

        // The shadow of the writing painted on Daggerfall's stone: a pixel to the left and below
        static readonly Vector2Int[] PaintedShadow = { new Vector2Int(-1, 0), new Vector2Int(-1, 1), new Vector2Int(0, 1) };

        // Between two letters of the classic font (DaggerfallFont's own, which it doesn't tell while it draws the smooth one)
        const float ClassicSpacing = 1f;

        // The classic font's glyph for a character: without its accent where the font hasn't got it, else a question
        // mark, as DFU does
        internal static int ClassicCode(DaggerfallFont font, int code)
        {
            if (font.HasGlyph(code)) return code;
            if (code > 127 && code < 0xD800)
            {
                int plain = ((char)code).ToString().Normalize(System.Text.NormalizationForm.FormD)[0];
                if (font.HasGlyph(plain)) return plain;
            }
            return '?';
        }

        // A drawn shadow's thickness (metres): just off the surface it lies on
        const float ShadowHeight = 0.0002f;

        // A glyph's pixel (gy down from its top; DFU keeps the bottom row first)
        internal static bool GlyphPixel(Color32[] colors, int width, int height, int gx, int gy)
        {
            if (gx < 0 || gy < 0 || gx >= width || gy >= height) return false;
            return colors[(height - 1 - gy) * width + gx].a > 0;
        }

        static bool InArt(RectInt r, int x, int y)
        {
            return x >= r.xMin && x < r.xMax && y >= r.yMin && y < r.yMax;
        }

        static bool IsText(int x, int y)
        {
            return x >= 0 && y >= 0 && x < ArtWidth && y < ArtHeight && travelText[x + y * ArtWidth];
        }

        // What the voxels' places depend on: where the panel is cut and how big the window is
        string Signature(Rect panel)
        {
            return PanelGrab.Crop + "|" + PanelGrab.Content + "|" + Screen.width + "x" + Screen.height + "|" + panel + "|" + board.min;
        }

        // The panel's face in the root's space
        float FaceZ()
        {
            Vector3 p;
            Vector2 uv;
            ToRoot(Screen.width * 0.5f, Screen.height * 0.5f, out p, out uv);
            return p.z;
        }

        static Rect ArtRect(Rect panel, float px, float py, RectInt art)
        {
            return new Rect(panel.x + art.x * px, panel.y + art.y * py, art.width * px, art.height * py);
        }

        void SetTravelObjects(bool show)
        {
            foreach (Key key in travelPlatforms)
                if (key.go != null && key.go.activeSelf != show) key.go.SetActive(show);
            if (travelArtText != null && travelArtText.go.activeSelf != show) travelArtText.go.SetActive(show);
            foreach (Voxels v in travelLabelText)
                if (v != null && v.go.activeSelf != show) v.go.SetActive(show);
        }

        // DFU's picture and labels back, when the window closes, another window covers it or 3D menus go off
        void RestoreTravel()
        {
            if (travelPanel != null && travelOriginal != null && travelPanel.BackgroundTexture == travelFlat)
                travelPanel.BackgroundTexture = travelOriginal;
            foreach (TextLabel label in travelHidden)
                if (label != null) label.Enabled = true;
            travelHidden.Clear();
            travelWindow = null;
            travelPanel = null;
            travelOriginal = null;
            travel3D = false;
        }

        // A platform (layout rect), raised off the plate with a chamfered edge a picture pixel wide; with a hole
        // (the cells, round their toggle's square) its inner sides go down to the plate. Gives the hole in the
        // root's space
        Rect TravelPlatform(int index, Rect outer, Rect hole, float back)
        {
            float height = PlatformHeight;
            while (travelPlatforms.Count <= index)
            {
                Key added = new Key();
                added.go = NewMeshObject("Travel Platform", keyMaterial, out added.mesh);
                added.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                travelPlatforms.Add(added);
            }
            Key key = travelPlatforms[index];
            Vector3 a, b;
            Vector2 uvA, uvB, uv;
            if (!ToRoot(outer.xMin, outer.yMin, out a, out uvA) | !ToRoot(outer.xMax, outer.yMax, out b, out uvB))
            {
                key.mesh.Clear();
                return Rect.zero;
            }
            raised.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            // The bevel was a picture pixel wide
            Vector3 pixelEnd;
            ToRoot(outer.xMin + travelPanel.Rectangle.width / ArtWidth, outer.yMin, out pixelEnd, out uv);
            float chamfer = Mathf.Min(Mathf.Abs(pixelEnd.x - a.x), height * 0.8f);

            Rect holeRoot = Rect.zero;
            if (hole.width > 0f)
            {
                Vector3 ha, hb;
                ToRoot(hole.xMin, hole.yMin, out ha, out uv);
                ToRoot(hole.xMax, hole.yMax, out hb, out uv);
                holeRoot = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
            }
            BuildPlatform(key.mesh, a, b, uvA, uvB, holeRoot, back, height, chamfer);
            return holeRoot;
        }

        // A raised box with chamfered front edges and, optionally, a straight-sided hole: submesh 0 lit stone
        // sides, 1 shaded stone sides, 2 the top and chamfers (the UI texture, shaded by vertex colour)
        void BuildPlatform(Mesh mesh, Vector3 corner, Vector3 opposite, Vector2 uvCorner, Vector2 uvOpposite, Rect hole, float back, float height, float c)
        {
            float x0 = Mathf.Min(corner.x, opposite.x), x1 = Mathf.Max(corner.x, opposite.x);
            float y0 = Mathf.Min(corner.y, opposite.y), y1 = Mathf.Max(corner.y, opposite.y);
            float u0 = corner.x <= opposite.x ? uvCorner.x : uvOpposite.x, u1 = corner.x <= opposite.x ? uvOpposite.x : uvCorner.x;
            float v0 = corner.y <= opposite.y ? uvCorner.y : uvOpposite.y, v1 = corner.y <= opposite.y ? uvOpposite.y : uvCorner.y;
            float front = back - height, sideFront = front + c;
            c = Mathf.Min(c, (x1 - x0) / 2f, (y1 - y0) / 2f);
            float xi0 = x0 + c, xi1 = x1 - c, yi0 = y0 + c, yi1 = y1 - c;
            float slabWidth = StonePixelsWide * StonePixel, slabHeight = StonePixelsHigh * StonePixel;

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var lit = new List<int>();
            var shaded = new List<int>();
            var faces = new List<int>();

            // Outer stone sides, facing out (up, left, right, down), the stone continuing the block's
            System.Action<Vector3, Vector3, Vector3, Vector3, Vector3> side = (p, q, r, s, normal) =>
            {
                int i = vertices.Count;
                foreach (Vector3 v in new[] { p, q, r, s })
                {
                    float o = back - v.z;
                    vertices.Add(v);
                    uvs.Add(StoneUV(v.x + normal.x * o, v.y + normal.y * o, slabWidth, slabHeight));
                    colors.Add(Color.white);
                }
                bool isLit = normal.y > 0.5f || normal.x < -0.5f;
                Quad(isLit ? lit : shaded, vertices, i, normal);
            };
            System.Action<Vector3, Vector3, Vector3, Vector3, Color> top = (p, q, r, s, shade) =>
            {
                int i = vertices.Count;
                foreach (Vector3 v in new[] { p, q, r, s })
                {
                    vertices.Add(v);
                    uvs.Add(new Vector2(Mathf.LerpUnclamped(u0, u1, Mathf.InverseLerp(x0, x1, v.x)), Mathf.LerpUnclamped(v0, v1, Mathf.InverseLerp(y0, y1, v.y))));
                    colors.Add(shade);
                }
                Quad(faces, vertices, i, Vector3.back);
            };

            side(new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, sideFront), new Vector3(x0, y1, sideFront), Vector3.up);
            side(new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, sideFront), new Vector3(x0, y0, sideFront), Vector3.left);
            side(new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, sideFront), new Vector3(x1, y1, sideFront), Vector3.right);
            side(new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, sideFront), new Vector3(x1, y0, sideFront), Vector3.down);

            // Chamfers (lit from the top left, like the keys')
            top(new Vector3(x0, y1, sideFront), new Vector3(x1, y1, sideFront), new Vector3(xi1, yi1, front), new Vector3(xi0, yi1, front), TopChamfer);
            top(new Vector3(x0, y0, sideFront), new Vector3(x0, y1, sideFront), new Vector3(xi0, yi1, front), new Vector3(xi0, yi0, front), LeftChamfer);
            top(new Vector3(x1, y1, sideFront), new Vector3(x1, y0, sideFront), new Vector3(xi1, yi0, front), new Vector3(xi1, yi1, front), RightChamfer);
            top(new Vector3(x1, y0, sideFront), new Vector3(x0, y0, sideFront), new Vector3(xi0, yi0, front), new Vector3(xi1, yi0, front), BottomChamfer);

            if (hole.width <= 0f)
                top(new Vector3(xi0, yi0, front), new Vector3(xi0, yi1, front), new Vector3(xi1, yi1, front), new Vector3(xi1, yi0, front), Color.white);
            else
            {
                float hx0 = hole.xMin, hx1 = hole.xMax, hy0 = hole.yMin, hy1 = hole.yMax;
                // The top round the hole: above, below, left and right of it
                top(new Vector3(xi0, hy1, front), new Vector3(xi0, yi1, front), new Vector3(xi1, yi1, front), new Vector3(xi1, hy1, front), Color.white);
                top(new Vector3(xi0, yi0, front), new Vector3(xi0, hy0, front), new Vector3(xi1, hy0, front), new Vector3(xi1, yi0, front), Color.white);
                top(new Vector3(xi0, hy0, front), new Vector3(xi0, hy1, front), new Vector3(hx0, hy1, front), new Vector3(hx0, hy0, front), Color.white);
                top(new Vector3(hx1, hy0, front), new Vector3(hx1, hy1, front), new Vector3(xi1, hy1, front), new Vector3(xi1, hy0, front), Color.white);
                // The hole's walls face into it
                side(new Vector3(hx0, hy1, back), new Vector3(hx1, hy1, back), new Vector3(hx1, hy1, front), new Vector3(hx0, hy1, front), Vector3.down);
                side(new Vector3(hx0, hy0, back), new Vector3(hx1, hy0, back), new Vector3(hx1, hy0, front), new Vector3(hx0, hy0, front), Vector3.up);
                side(new Vector3(hx0, hy0, back), new Vector3(hx0, hy1, back), new Vector3(hx0, hy1, front), new Vector3(hx0, hy0, front), Vector3.right);
                side(new Vector3(hx1, hy0, back), new Vector3(hx1, hy1, back), new Vector3(hx1, hy1, front), new Vector3(hx1, hy0, front), Vector3.left);
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(lit, 0, false);
            mesh.SetTriangles(shaded, 1, false);
            mesh.SetTriangles(faces, 2, false);
            mesh.RecalculateBounds();
        }

        // Two triangles over the quad starting at vertex i, wound to face along normal (as KeySide does)
        static void Quad(List<int> triangles, List<Vector3> vertices, int i, Vector3 normal)
        {
            Vector3 a = vertices[i], b = vertices[i + 1], c = vertices[i + 2];
            bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) > 0f;
            if (facing)
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            else
                triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        Voxels NewVoxels(string name, Transform parent)
        {
            Voxels v = new Voxels();
            Shader shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
            // After the platforms' and keys' tops (3001)
            v.material = new Material(shader) { name = "DFUVR " + name, renderQueue = 3002 };
            v.go = NewMeshObject(name, v.material, out v.mesh);
            v.go.transform.SetParent(parent, false);
            return v;
        }

        // Voxels for picture or glyph pixels: each a box from the surface at z out toward the viewer, with
        // only the faces no neighbour covers. Opaque and depth-writing, drawn after the platforms' and keys' tops
        // (which don't write depth, so drawn first they'd paint over the letters). Each pixel's colour is a texel
        // of a texture in three bands, bottom up: as it is (the front), lit (top and left sides), shaded.
        class VoxelBuilder
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<int> triangles = new List<int>();
            readonly float width, band;

            // The colour texture's width and band height in texels
            public VoxelBuilder(int width, int band)
            {
                this.width = width;
                this.band = band;
            }

            // A pixel at layout (x, y), w by h layout pixels; which neighbours are pixels too; its texel (tx, ty
            // from the bottom of the first band)
            public void AddPixel(Panel3D p, float x, float y, float w, float h, float z, bool left, bool right, bool up, bool down, int tx, int ty, float height = TextHeight)
            {
                Vector3 a, b;
                Vector2 uv;
                p.ToRoot(x, y, out a, out uv);
                p.ToRoot(x + w, y + h, out b, out uv);
                float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x), y0 = Mathf.Min(a.y, b.y), y1 = Mathf.Max(a.y, b.y);
                float zf = z - height;
                Vector2 front = Texel(tx, ty, 0), lit = Texel(tx, ty, 1), shaded = Texel(tx, ty, 2);
                Face(new Vector3(x0, y0, zf), new Vector3(x0, y1, zf), new Vector3(x1, y1, zf), new Vector3(x1, y0, zf), Vector3.back, front);
                if (!up) Face(new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y1, zf), new Vector3(x0, y1, zf), Vector3.up, lit);
                if (!left) Face(new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x0, y1, zf), new Vector3(x0, y0, zf), Vector3.left, lit);
                if (!right) Face(new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x1, y1, zf), new Vector3(x1, y0, zf), Vector3.right, shaded);
                if (!down) Face(new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y0, zf), new Vector3(x0, y0, zf), Vector3.down, shaded);
            }

            Vector2 Texel(int tx, int ty, int b)
            {
                return new Vector2((tx + 0.5f) / width, (ty + b * band + 0.5f) / (3f * band));
            }

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 colour)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                uvs.Add(colour); uvs.Add(colour); uvs.Add(colour); uvs.Add(colour);
                Quad(triangles, vertices, i, normal);
            }

            public void Apply(Voxels voxels, Texture2D colours)
            {
                voxels.mesh.Clear();
                voxels.mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                voxels.mesh.SetVertices(vertices);
                voxels.mesh.SetUVs(0, uvs);
                voxels.mesh.SetTriangles(triangles, 0, false);
                voxels.mesh.RecalculateBounds();
                voxels.material.mainTexture = colours;
            }
        }

        // A colour texture in VoxelBuilder's three bands
        static Texture2D Banded(Color32[] front, int width, int band, Texture2D texture)
        {
            if (texture == null || texture.width != width || texture.height != band * 3)
                texture = new Texture2D(width, band * 3, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Color32[] all = new Color32[width * band * 3];
            float[] shade = { 1f, 0.85f, 0.6f };
            for (int b = 0; b < 3; b++)
                for (int i = 0; i < width * band; i++)
                {
                    Color32 c = front[i];
                    all[b * width * band + i] = new Color32((byte)(c.r * shade[b]), (byte)(c.g * shade[b]), (byte)(c.b * shade[b]), 255);
                }
            texture.SetPixels32(all);
            texture.Apply(false, false);
            return texture;
        }

        // A label's colours row by row, like the picture's text on its strip (its yellows run from light at the
        // top to dark at the bottom): each glyph row takes the commonest text colour of the strip's matching row
        Texture2D LabelColours(Voxels voxels, RectInt strip, int height)
        {
            int first = -1;
            for (int y = strip.yMin; y < strip.yMax && first < 0; y++)
                for (int x = strip.xMin; x < strip.xMax; x++)
                    if (travelText[x + y * ArtWidth]) { first = y; break; }
            Color32[] rows = new Color32[height];
            for (int gy = 0; gy < height; gy++)
            {
                Color32 colour = TravelYellow;
                int y = first + gy;
                if (first >= 0 && y < strip.yMax)
                {
                    var counts = new Dictionary<int, int>();
                    int best = 0;
                    for (int x = strip.xMin; x < strip.xMax; x++)
                    {
                        if (!travelText[x + y * ArtWidth]) continue;
                        Color32 c = travelOriginal32[x + (ArtHeight - 1 - y) * ArtWidth];
                        int key = c.r | c.g << 8 | c.b << 16, count;
                        counts.TryGetValue(key, out count);
                        counts[key] = ++count;
                        if (count > best) { best = count; colour = c; }
                    }
                }
                rows[height - 1 - gy] = colour;
            }
            return Banded(rows, 1, height, voxels.material.mainTexture as Texture2D);
        }

        // TRAV0I04.IMG with its 2D shading taken out (see the class comment); false when it can't be loaded
        static bool PrepareTravelArt()
        {
            if (travelFlat != null) return true;
            if (travelArtFailed) return false;
            Texture2D texture = null;
            try
            {
                texture = DaggerfallUI.GetTextureFromImg(TravelImg, TextureFormat.ARGB32, false);
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("3D travel window: could not load " + TravelImg + ": " + e.Message);
            }
            if (texture == null || texture.width != ArtWidth || texture.height != ArtHeight)
            {
                travelArtFailed = true;
                return false;
            }

            Color32[] pixels = texture.GetPixels32();
            // Art (x, y down) to the texture's index (bottom row first)
            System.Func<int, int, int> at = (x, y) => x + (ArtHeight - 1 - y) * ArtWidth;
            Color32[] original = (Color32[])pixels.Clone();

            travelText = new bool[ArtWidth * ArtHeight];
            for (int y = 0; y < ArtHeight; y++)
                for (int x = 0; x < ArtWidth; x++)
                {
                    Color32 c = original[at(x, y)];
                    // The yellows (palette 144-153), not the greys, greens or reds
                    travelText[x + y * ArtWidth] = c.a > 0 && c.r >= 120 && c.g >= 100 && c.b <= 110 && c.r - c.b >= 80;
                }

            // Platforms: their bevel ring and their text are filled with stone copied from clean parts of the
            // platforms (not the text's shadow round it: within a pixel of the text, or two if dark), 4x4 blocks at a time each
            // from somewhere else, so the stone's grain carries on without streaks; then each ring pixel takes the
            // stone just inside it
            var platforms = new List<RectInt>(TravelStrips);
            foreach (Vector2Int cell in TravelCells) platforms.Add(new RectInt(cell.x, cell.y, CellSize, CellSize));
            int n = ArtWidth * ArtHeight;
            bool[] fill = new bool[n], interior = new bool[n], clean = new bool[n], shadowed = new bool[n];
            foreach (RectInt r in platforms)
            {
                bool isCell = r.width == CellSize && r.height == CellSize;
                for (int y = r.yMin; y < r.yMax; y++)
                    for (int x = r.xMin; x < r.xMax; x++)
                    {
                        // The cells' squares are the toggle keys, done below
                        if (isCell && InSquare(r, x, y)) continue;
                        int i = x + y * ArtWidth;
                        bool ring = x == r.xMin || x == r.xMax - 1 || y == r.yMin || y == r.yMax - 1;
                        Color32 c = original[at(x, y)];
                        interior[i] = !ring;
                        // The text's drop shadow stays, cast by the raised letters; it's no source of stone either
                        fill[i] = (ring && !KeepShading) || travelText[i];
                        shadowed[i] = NearText(x, y, 1) || (c.r + c.g + c.b < 200 && NearText(x, y, 2));
                    }
            }
            var cleanList = new List<int>();
            for (int i = 0; i < n; i++)
                if (interior[i] && !fill[i] && !shadowed[i]) { clean[i] = true; cleanList.Add(i); }

            const int Block = 4;
            System.Random random = new System.Random(7);
            var need = new List<int>();
            for (int by = 0; by < ArtHeight && cleanList.Count > 0; by += Block)
                for (int bx = 0; bx < ArtWidth; bx += Block)
                {
                    need.Clear();
                    for (int y = by; y < by + Block && y < ArtHeight; y++)
                        for (int x = bx; x < bx + Block && x < ArtWidth; x++)
                            if (fill[x + y * ArtWidth] && interior[x + y * ArtWidth]) need.Add(x + y * ArtWidth);
                    if (need.Count == 0) continue;
                    bool copied = false;
                    for (int attempt = 0; attempt < 4000 && !copied; attempt++)
                    {
                        int source = cleanList[random.Next(cleanList.Count)];
                        int dx = source % ArtWidth - need[0] % ArtWidth, dy = source / ArtWidth - need[0] / ArtWidth;
                        bool fits = true;
                        foreach (int i in need)
                        {
                            int sx = i % ArtWidth + dx, sy = i / ArtWidth + dy;
                            if (sx < 0 || sy < 0 || sx >= ArtWidth || sy >= ArtHeight || !clean[sx + sy * ArtWidth]) { fits = false; break; }
                        }
                        if (!fits) continue;
                        foreach (int i in need)
                            pixels[at(i % ArtWidth, i / ArtWidth)] = original[at(i % ArtWidth + dx, i / ArtWidth + dy)];
                        copied = true;
                    }
                    if (!copied)
                        foreach (int i in need) pixels[at(i % ArtWidth, i / ArtWidth)] = new Color32(90, 90, 90, 255);
                }

            foreach (RectInt r in platforms)
            {
                bool isCell = r.width == CellSize && r.height == CellSize;
                for (int y = r.yMin; y < r.yMax; y++)
                    for (int x = r.xMin; x < r.xMax; x++)
                    {
                        int i = x + y * ArtWidth;
                        if (!fill[i] || interior[i] || (isCell && InSquare(r, x, y))) continue;
                        int ix = Mathf.Clamp(x, r.xMin + 1, r.xMax - 2), iy = Mathf.Clamp(y, r.yMin + 1, r.yMax - 2);
                        pixels[at(x, y)] = pixels[at(ix, iy)];
                    }
                if (!isCell || KeepShading) continue;

                // The square's bevelled frame round its lamp, one colour (its average)
                int qx = r.xMin + CellSquareInset, qy = r.yMin + CellSquareInset;
                int count = 0, rs = 0, gs = 0, bs = 0;
                for (int y = 0; y < CellSquareSize; y++)
                    for (int x = 0; x < CellSquareSize; x++)
                    {
                        if (x > 0 && x < CellSquareSize - 1 && y > 0 && y < CellSquareSize - 1) continue;
                        Color32 c = original[at(qx + x, qy + y)];
                        rs += c.r; gs += c.g; bs += c.b; count++;
                    }
                Color32 frame = new Color32((byte)(rs / count), (byte)(gs / count), (byte)(bs / count), 255);
                for (int y = 0; y < CellSquareSize; y++)
                    for (int x = 0; x < CellSquareSize; x++)
                        if (x == 0 || x == CellSquareSize - 1 || y == 0 || y == CellSquareSize - 1)
                            pixels[at(qx + x, qy + y)] = frame;
            }

            // Begin and Exit keep their picture; only their letters and the letters' shadow go
            ClearLetters(pixels, original, at, TravelBeginArt, false);
            ClearLetters(pixels, original, at, TravelExitArt, true);
            travelOriginal32 = original;
            travelTextColours = Banded(original, ArtWidth, ArtHeight, null);

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            texture.name = "DFUVR flat TRAV0I04";
            travelFlat = texture;
            return true;
        }

        static bool NearText(int x, int y, int reach)
        {
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                    if ((dx != 0 || dy != 0) && IsText(x + dx, y + dy)) return true;
            return false;
        }

        static bool InSquare(RectInt cell, int x, int y)
        {
            int sx = x - cell.xMin - CellSquareInset, sy = y - cell.yMin - CellSquareInset;
            return sx >= 0 && sy >= 0 && sx < CellSquareSize && sy < CellSquareSize;
        }

        // Begin's or Exit's letters taken out of the picture (their shadow, dark green or brown within two pixels,
        // stays): each run of up to three letter pixels takes a run of clean button surface from elsewhere in
        // the same row (inside the button's inner frame, art x 175-219), so its grain carries on
        static void ClearLetters(Color32[] pixels, Color32[] original, System.Func<int, int, int> at, RectInt r, bool red)
        {
            const int InnerLeft = 175, InnerRight = 219, Run = 3;
            // Only the letters go; their shadow stays, cast by the raised letters, but isn't copied from
            System.Func<int, int, bool> gone = (x, y) => travelText[x + y * ArtWidth];
            System.Func<int, int, bool> dirty = (x, y) =>
            {
                if (travelText[x + y * ArtWidth]) return true;
                Color32 c = original[at(x, y)];
                return NearText(x, y, 2) && (red ? c.r <= 60 : c.g <= 60);
            };
            System.Random random = new System.Random(7);
            for (int y = r.yMin; y < r.yMax; y++)
            {
                int x = r.xMin;
                while (x < r.xMax)
                {
                    if (!gone(x, y)) { x++; continue; }
                    int x0 = x;
                    while (x < r.xMax && gone(x, y) && x - x0 < Run) x++;
                    bool copied = false;
                    for (int attempt = 0; attempt < 500 && !copied; attempt++)
                    {
                        int shift = random.Next(-45, 46);
                        if (shift == 0) continue;
                        bool fits = true;
                        for (int i = x0; i < x && fits; i++)
                            fits = i + shift >= InnerLeft && i + shift <= InnerRight && !dirty(i + shift, y);
                        if (!fits) continue;
                        for (int i = x0; i < x; i++) pixels[at(i, y)] = original[at(i + shift, y)];
                        copied = true;
                    }
                    if (!copied && y > r.yMin)
                        for (int i = x0; i < x; i++) pixels[at(i, y)] = pixels[at(i, y - 1)];
                }
            }
        }
    }
}
