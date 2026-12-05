using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The character sheet (DaggerfallCharacterSheetWindow) built as the 3D object its picture draws (3D menus on),
    // like the rest window and pause menu.
    //
    // INFO00I0.IMG (320x200, the whole screen) has, on the left, the info strips (name to encumbrance) and
    // Affiliations, the Skills box with its four buttons in a sunken area, Inventory, Spellbook, Log, History and
    // Exit; in the middle the stat column with a box per stat; on the right the paper doll in a frame. In 3D the
    // strips that aren't buttons, the Skills box, the stat column and the portrait's frame are platforms as high
    // as a key (SheetPlatformHeight); the Skills box's and the frame's openings slope down to the plate over their
    // painted bevels. Every button is a key as big as the piece it's drawn on (SheetButtons moves DFU's buttons
    // onto them), the stat boxes level with their column. The picture keeps its painting (KeepShading); its
    // writing stands out as voxels, and DFU's labels (name, race, gold, the stats...) are drawn as voxels with
    // their drop shadows, on their strip or riding their key, instead of flat (SheetLabelDrawPatch).
    public partial class Panel3D
    {
        const int SheetWidth = 320, SheetHeight = 200;
        // The sheet's raised parts stand as high as a key (Surface3D.ButtonChamfer above the plate), so strips
        // that aren't buttons are level with those that are
        static float SheetPlatformHeight { get { return Surface3D.ButtonChamfer; } }

        // A piece of the sheet: a platform (with holes), or a key (a button, moved from DFU's rect onto it). Art
        // rects are the painted bevels' outer edges
        class SheetPiece
        {
            public RectInt art;
            public RectInt? button;
            public RectInt[] holes;
            public int ring;
            // Holes whose painted bevel slopes down to the plate (the skills' sunken area, the portrait's frame)
            public bool sloped;
            // Keys in its holes stand level with it (the stat boxes in their column)
            public bool liftKeys;
            public SheetPiece(RectInt art, int ring, RectInt? button = null, params RectInt[] holes)
            {
                this.art = art;
                this.ring = ring;
                this.button = button;
                this.holes = holes;
            }
            public bool IsKey { get { return button.HasValue; } }
        }

        static readonly RectInt SkillsHole = new RectInt(8, 103, 121, 44);
        static readonly RectInt SheetExit = new RectInt(50, 179, 39, 19);
        // The paper doll's frame and the sunken opening it's seen through
        static readonly RectInt PortraitFrame = new RectInt(192, 1, 125, 198);
        static readonly RectInt PortraitHole = new RectInt(196, 6, 116, 188);
        static SheetPiece[] sheetPiecesMade;
        static SheetPiece[] SheetPieces { get { return sheetPiecesMade ?? (sheetPiecesMade = MakeSheetPieces()); } }

        static SheetPiece[] MakeSheetPieces()
        {
            var pieces = new List<SheetPiece>
            {
                // The info strips (name, level, gold, health and affiliations are buttons)
                new SheetPiece(new RectInt(2, 1, 132, 11), 2, new RectInt(4, 3, 132, 8)),
                new SheetPiece(new RectInt(2, 12, 132, 10), 1),
                new SheetPiece(new RectInt(2, 22, 132, 10), 1),
                new SheetPiece(new RectInt(2, 32, 132, 10), 1, new RectInt(4, 33, 132, 8)),
                new SheetPiece(new RectInt(2, 42, 132, 10), 1, new RectInt(4, 43, 132, 8)),
                new SheetPiece(new RectInt(2, 52, 132, 10), 1),
                new SheetPiece(new RectInt(2, 62, 132, 10), 1, new RectInt(4, 63, 128, 8)),
                new SheetPiece(new RectInt(2, 72, 132, 11), 1),
                new SheetPiece(new RectInt(2, 83, 132, 10), 1, new RectInt(3, 84, 130, 8)),
                new SheetPiece(new RectInt(2, 93, 132, 57), 2, null, SkillsHole) { sloped = true },
                new SheetPiece(PortraitFrame, 2, null, PortraitHole) { sloped = true },
            };
            for (int k = 0; k < 4; k++)
                pieces.Add(new SheetPiece(new RectInt(10, 105 + 10 * k, 117, 10), 1, new RectInt(11, 106 + 10 * k, 115, 8)));
            var cells = new RectInt[8];
            for (int i = 0; i < 8; i++)
                cells[i] = new RectInt(140, 5 + 24 * i, 30, 22);
            pieces.Add(new SheetPiece(new RectInt(136, 1, 38, 198), 2, null, cells) { liftKeys = true });
            for (int i = 0; i < 8; i++)
                pieces.Add(new SheetPiece(cells[i], 1, new RectInt(141, 6 + 24 * i, 28, 20)));
            // Inventory, Spellbook, Log, History, Exit
            pieces.Add(new SheetPiece(new RectInt(1, 150, 67, 14), 2, new RectInt(3, 151, 65, 12)));
            pieces.Add(new SheetPiece(new RectInt(68, 150, 66, 14), 2, new RectInt(69, 151, 65, 12)));
            pieces.Add(new SheetPiece(new RectInt(1, 164, 67, 14), 2, new RectInt(3, 165, 65, 12)));
            pieces.Add(new SheetPiece(new RectInt(68, 164, 66, 14), 2, new RectInt(69, 165, 65, 12)));
            pieces.Add(new SheetPiece(SheetExit, 2, SheetExit));
            return pieces.ToArray();
        }

        // Pieces standing on the plate (not inside another piece)
        static bool OnPlate(SheetPiece piece)
        {
            foreach (SheetPiece other in SheetPieces)
                if (other != piece && !other.IsKey && other.holes != null)
                    foreach (RectInt h in other.holes)
                        if (Overlaps(h, piece.art)) return false;
            return true;
        }

        static bool Overlaps(RectInt a, RectInt b)
        {
            return a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;
        }

        static FlatPicture sheetArtMade;
        static FlatPicture sheetArt { get { return sheetArtMade ?? (sheetArtMade = MakeSheetArt()); } }

        static FlatPicture MakeSheetArt()
        {
            // Only the writing is covered (KeepShading): each piece is an area, so the stone over its letters
            // comes from its own; the pieces inside a platform's holes after it. Exit's gold and the portrait
            // aren't writing
            var areas = new List<RectInt> { new RectInt(0, 0, SheetWidth, SheetHeight) };
            var rings = new List<int> { 0 };
            foreach (SheetPiece p in SheetPieces)
                if (OnPlate(p)) { areas.Add(p.art); rings.Add(p.ring); }
            foreach (SheetPiece p in SheetPieces)
                if (!OnPlate(p)) { areas.Add(p.art); rings.Add(p.ring); }
            var art = new FlatPicture("INFO00I0.IMG", SheetWidth, SheetHeight, areas.ToArray(), rings.ToArray());
            art.plain = new[] { SheetExit, PortraitHole };
            return art;
        }

        static readonly string[] SheetLabelNames =
        {
            "nameLabel", "raceLabel", "classLabel", "levelLabel", "goldLabel", "fatigueLabel", "healthLabel", "encumbranceLabel",
        };
        static readonly FieldInfo[] sheetLabelFields = MakeSheetLabelFields();
        static readonly FieldInfo sheetStatLabelsField = AccessTools.Field(typeof(DaggerfallCharacterSheetWindow), "statLabels");

        static FieldInfo[] MakeSheetLabelFields()
        {
            var fields = new FieldInfo[SheetLabelNames.Length];
            for (int i = 0; i < fields.Length; i++)
                fields[i] = AccessTools.Field(typeof(DaggerfallCharacterSheetWindow), SheetLabelNames[i]);
            return fields;
        }

        DaggerfallCharacterSheetWindow sheetWindow;
        Panel sheetPanel;
        Texture2D sheetOriginal;
        Voxels sheetText;
        readonly List<Key> sheetPlatforms = new List<Key>();
        readonly Dictionary<Button, Voxels> sheetKeyText = new Dictionary<Button, Voxels>();
        // DFU's labels as voxels (and their shadows), by label
        readonly Dictionary<TextLabel, Voxels[]> sheetLabels = new Dictionary<TextLabel, Voxels[]>();
        // Labels drawn as voxels: still enabled, so DFU keeps laying them out (the stats are centred in their
        // boxes each Update), but not drawn (SheetLabelDrawPatch)
        internal static readonly HashSet<TextLabel> sheetHidden = new HashSet<TextLabel>();
        // DFU's buttons moved onto their pieces, and where they were
        readonly Dictionary<Button, Rect> sheetMoved = new Dictionary<Button, Rect>();

        static bool PrepareSheetArt()
        {
            return sheetArt.Prepare();
        }

        // Before the keys are built: DFU's buttons onto the pieces they're drawn on
        void SheetButtons(UserInterfaceWindow window)
        {
            DaggerfallCharacterSheetWindow sheet = window as DaggerfallCharacterSheetWindow;
            if (sheet == null || sheet.NativePanel == null) return;
            foreach (BaseScreenComponent c in sheet.NativePanel.Components)
            {
                Button button = c as Button;
                if (button == null || sheetMoved.ContainsKey(button)) continue;
                foreach (SheetPiece p in SheetPieces)
                {
                    if (!p.IsKey) continue;
                    RectInt b = p.button.Value;
                    if (Mathf.Abs(button.Position.x - b.x) > 0.5f || Mathf.Abs(button.Position.y - b.y) > 0.5f ||
                        Mathf.Abs(button.Size.x - b.width) > 0.5f || Mathf.Abs(button.Size.y - b.height) > 0.5f) continue;
                    sheetMoved[button] = new Rect(button.Position, button.Size);
                    button.Position = new Vector2(p.art.x, p.art.y);
                    button.Size = new Vector2(p.art.width, p.art.height);
                    break;
                }
            }
        }

        // How far a key on the sheet is lifted: the stat boxes are flush with the stat column round them; the
        // keys on the left stand on the plate (the skills' in the box's sunken area)
        float SheetKeyLift(Button button)
        {
            SheetPiece p = SheetPieceOf(button);
            if (p == null) return 0f;
            foreach (SheetPiece other in SheetPieces)
                if (other.liftKeys)
                    foreach (RectInt h in other.holes)
                        if (Overlaps(h, p.art)) return SheetPlatformHeight;
            return 0f;
        }

        // While the sheet is shown its platforms stand SheetPlatformHeight, the other windows' PlatformHeight
        float RaisedHeight { get { return sheetPopup ? SheetPlatformHeight : PlatformHeight; } }

        Key sheetSlopes;

        // Where on the sheet keys are lifted (root space): the stat column
        Rect sheetLiftArea;

        // The piece a button was moved onto
        SheetPiece SheetPieceOf(Button button)
        {
            if (!sheetMoved.ContainsKey(button)) return null;
            foreach (SheetPiece p in SheetPieces)
                if (p.IsKey && Mathf.Abs(button.Position.x - p.art.x) < 0.5f && Mathf.Abs(button.Position.y - p.art.y) < 0.5f) return p;
            return null;
        }

        // Called each frame from LateUpdate with the top window when 3D menus are showing it, null otherwise
        void UpdateSheet(UserInterfaceWindow window)
        {
            DaggerfallCharacterSheetWindow sheet = window as DaggerfallCharacterSheetWindow;
            if (sheet != sheetWindow) RestoreSheet();
            Panel shown = sheet != null ? sheet.NativePanel : null;
            if (shown == null || !shown.Enabled)
            {
                SetSheetObjects(false);
                return;
            }
            sheetWindow = sheet;
            FlatPicture art = sheetArt;
            if (shown.BackgroundTexture != art.flat)
            {
                sheetOriginal = shown.BackgroundTexture;
                sheetPanel = shown;
                if (sheetOriginal != null) art.flat.filterMode = sheetOriginal.filterMode;
                shown.BackgroundTexture = art.flat;
            }
            SetSheetObjects(true);

            Rect panel = shown.Rectangle;
            float px = panel.width / art.width, py = panel.height / art.height;
            float back = FaceZ() - Surface3D.PlateHeight, top = back - SheetPlatformHeight;
            string signature = Signature(panel) + "|" + art.img;
            Vector3 pixelEnd;
            Vector2 uv;
            ToRoot(panel.xMin + px, panel.yMin, out pixelEnd, out uv);
            Vector3 origin;
            ToRoot(panel.xMin, panel.yMin, out origin, out uv);
            float pixel = Mathf.Abs(pixelEnd.x - origin.x);
            Vector3 pixelDown;
            ToRoot(panel.xMin, panel.yMin + py, out pixelDown, out uv);
            float pixelY = Mathf.Abs(pixelDown.y - origin.y);
            var slopedHoles = new List<Rect>();

            // The platforms
            int k = 0;
            var platformRects = new List<RectInt>();
            foreach (SheetPiece p in SheetPieces)
            {
                if (p.IsKey) continue;
                platformRects.Add(p.art);
                if (k >= sheetPlatforms.Count)
                {
                    Key key = new Key();
                    key.go = NewMeshObject("Sheet Platform", keyMaterial, out key.mesh);
                    key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                    sheetPlatforms.Add(key);
                }
                Key platform = sheetPlatforms[k++];
                if (!platform.go.activeSelf) platform.go.SetActive(true);
                Rect r = ArtRect(panel, px, py, p.art);
                Vector3 a, b;
                Vector2 uvA, uvB;
                if (!ToRoot(r.xMin, r.yMin, out a, out uvA) | !ToRoot(r.xMax, r.yMax, out b, out uvB))
                {
                    platform.mesh.Clear();
                    continue;
                }
                var holes = new List<Rect>();
                if (p.holes != null)
                    foreach (RectInt h in p.holes)
                    {
                        Rect hr = ArtRect(panel, px, py, h);
                        Vector3 ha, hb;
                        ToRoot(hr.xMin, hr.yMin, out ha, out uv);
                        ToRoot(hr.xMax, hr.yMax, out hb, out uv);
                        Rect root_ = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
                        holes.Add(root_);
                        platformHoles.Add(root_);
                        if (p.sloped) slopedHoles.Add(root_);
                    }
                Rect platformRoot = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                raised.Add(platformRoot);
                if (p.liftKeys) sheetLiftArea = platformRoot;
                float chamfer = Mathf.Min(p.ring * pixel, SheetPlatformHeight * 0.8f);
                BuildPlatformWithHoles(platform.mesh, a, b, uvA, uvB, holes, back, SheetPlatformHeight, chamfer);
            }

            // The sunken holes' painted bevels (two pixels) slope from the platform's top down to the plate
            if (sheetSlopes == null)
            {
                sheetSlopes = new Key();
                sheetSlopes.go = NewMeshObject("Sheet Slopes", keyMaterial, out sheetSlopes.mesh);
            }
            Vector3 pa, pb;
            Vector2 puvA, puvB;
            if (ToRoot(panel.xMin, panel.yMin, out pa, out puvA) & ToRoot(panel.xMax, panel.yMax, out pb, out puvB))
                BuildRecesses(sheetSlopes.mesh, slopedHoles, pa, pb, puvA, puvB, top, SheetPlatformHeight, 2f * pixel, 2f * pixelY, false);
            else
                sheetSlopes.mesh.Clear();

            // The picture's writing on the platforms (and the plate), not on the keys or in the portrait
            var keyRects = new List<RectInt>();
            foreach (SheetPiece p in SheetPieces)
                if (p.IsKey) keyRects.Add(p.art);
            if (sheetText == null) sheetText = NewVoxels("Sheet Text", root);
            if (sheetText.signature != signature)
            {
                sheetText.signature = signature;
                VoxelBuilder vb = new VoxelBuilder(art.width, art.height);
                for (int y = 0; y < art.height; y++)
                    for (int x = 0; x < art.width; x++)
                    {
                        if (!art.IsText(x, y) || InAny(keyRects, x, y)) continue;
                        bool onPlatform = InAny(platformRects, x, y) && !InSheetHole(x, y);
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, onPlatform ? top : back,
                            art.IsText(x - 1, y), art.IsText(x + 1, y), art.IsText(x, y - 1), art.IsText(x, y + 1), x, art.height - 1 - y);
                    }
                vb.Apply(sheetText, art.colours);
            }

            // Each key's writing, and DFU's labels
            foreach (Button button in found)
            {
                SheetPiece p = SheetPieceOf(button);
                if (p != null) PictureKeyLetters(button, p.art, art, panel, px, py, signature, sheetKeyText);
            }
            var labels = new List<TextLabel>();
            foreach (FieldInfo f in sheetLabelFields)
            {
                TextLabel label = f != null ? f.GetValue(sheet) as TextLabel : null;
                if (label != null) labels.Add(label);
            }
            TextLabel[] stats = sheetStatLabelsField != null ? sheetStatLabelsField.GetValue(sheet) as TextLabel[] : null;
            if (stats != null) labels.AddRange(stats);
            foreach (TextLabel label in labels)
                SheetLabel(label, panel, px, py, top, back, signature, art, stats != null && System.Array.IndexOf(stats, label) >= 0);
        }

        bool InSheetHole(int x, int y)
        {
            foreach (SheetPiece p in SheetPieces)
                if (!p.IsKey && p.holes != null)
                    foreach (RectInt h in p.holes)
                        if (InArt(h, x, y)) return true;
            return false;
        }

        // A DFU label drawn as voxels with its drop shadow: on the key it's on (riding it), else on the platform
        // or plate under it. Coloured like the picture's writing on its piece, unless DFU colours it otherwise
        // (a drained or raised stat)
        void SheetLabel(TextLabel label, Rect panel, float px, float py, float top, float back, string signature, FlatPicture art, bool stat)
        {
            if (!label.Enabled) return;
            sheetHidden.Add(label);
            Rect r = label.Rectangle;
            // The label's middle in art pixels
            int ax = Mathf.FloorToInt((r.center.x - panel.x) / px), ay = Mathf.FloorToInt((r.yMin + 1f - panel.y) / py);
            SheetPiece on = null;
            foreach (SheetPiece p in SheetPieces)
                if (InArt(p.art, ax, ay) && (p.IsKey || on == null)) on = p;
            Key key = null;
            Button keyButton = null;
            if (on != null && on.IsKey)
                foreach (KeyValuePair<Button, Key> pair in keys)
                    if (SheetPieceOf(pair.Key) == on) { key = pair.Value; keyButton = pair.Key; break; }

            Voxels[] v;
            Transform parent = key != null && key.go != null ? key.go.transform : root;
            if (!sheetLabels.TryGetValue(label, out v) || v[0].go == null || v[0].go.transform.parent != parent)
            {
                if (v != null)
                    foreach (Voxels old in v)
                        if (old.go != null) Destroy(old.go);
                v = new[] { NewVoxels("Sheet Label", parent), NewVoxels("Sheet Label Shadow", parent) };
                sheetLabels[label] = v;
            }
            float z;
            if (key != null)
            {
                z = FaceZ();
                v[0].go.transform.localPosition = new Vector3(0f, 0f, -key.height);
                v[1].go.transform.localPosition = new Vector3(0f, 0f, -key.height);
            }
            else
                z = on != null && !InSheetHole(ax, ay) ? top : back;
            RectInt area = on != null ? on.art : new RectInt(ax - 10, ay - 4, 20, 8);
            Color32 colour = label.TextColor;
            bool own = label.TextColor != DaggerfallUI.DaggerfallDefaultTextColor;
            Voxels voxels = v[0];
            // The stats are centred in their boxes (their panels), whatever their labels' rects say
            Rect? centre = stat && label.Parent != null && label.Parent.Rectangle.width < 60f * px ? label.Parent.Rectangle : (Rect?)null;
            LabelVoxels(voxels, label, z, signature + "|" + (key != null ? "key" : "flat"),
                h => own ? Banded(SolidRows(colour, h), 1, h, voxels.material.mainTexture as Texture2D) : art.RowColours(area, h, voxels.material.mainTexture as Texture2D), v[1], centre);
        }

        static Color32[] SolidRows(Color32 colour, int height)
        {
            colour.a = 255;
            Color32[] rows = new Color32[height];
            for (int i = 0; i < height; i++) rows[i] = colour;
            return rows;
        }

        void SetSheetObjects(bool show)
        {
            foreach (Key key in sheetPlatforms)
                if (key.go != null && key.go.activeSelf != show) key.go.SetActive(show);
            if (sheetText != null && sheetText.go.activeSelf != show) sheetText.go.SetActive(show);
            if (sheetSlopes != null && sheetSlopes.go.activeSelf != show) sheetSlopes.go.SetActive(show);
            foreach (Voxels[] v in sheetLabels.Values)
                foreach (Voxels one in v)
                    if (one.go != null && one.go.transform.parent == root && one.go.activeSelf != show) one.go.SetActive(show);
        }

        // DFU's picture, labels and buttons back, when the window closes, another window covers it or 3D menus go off
        void RestoreSheet()
        {
            if (sheetPanel != null && sheetOriginal != null && sheetPanel.BackgroundTexture == sheetArt.flat)
                sheetPanel.BackgroundTexture = sheetOriginal;
            sheetHidden.Clear();
            foreach (KeyValuePair<Button, Rect> pair in sheetMoved)
                if (pair.Key != null)
                {
                    pair.Key.Position = pair.Value.position;
                    pair.Key.Size = pair.Value.size;
                }
            sheetMoved.Clear();
            foreach (Voxels[] v in sheetLabels.Values)
                foreach (Voxels one in v)
                    if (one.go != null) Destroy(one.go);
            sheetLabels.Clear();
            sheetWindow = null;
            sheetPanel = null;
            sheetOriginal = null;
        }
    }
}

namespace DFUVR
{
    // The character sheet's labels drawn as voxels aren't drawn flat (they stay enabled so DFU keeps aligning them)
    [HarmonyPatch(typeof(DaggerfallWorkshop.Game.UserInterface.TextLabel), "Draw")]
    static class SheetLabelDrawPatch
    {
        static bool Prefix(DaggerfallWorkshop.Game.UserInterface.TextLabel __instance)
        {
            return Panel3D.sheetHidden.Count == 0 || !Panel3D.sheetHidden.Contains(__instance);
        }
    }
}
