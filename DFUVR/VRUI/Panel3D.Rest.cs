using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The rest window (DaggerfallRestWindow) built as the 3D object its pictures draw (3D menus on), like the
    // fast travel window (Panel3D.Travel).
    //
    // REST00I0.IMG (choosing how to rest) is one stone slab with a 2-pixel bevel round it, the title in yellow
    // text with a drop shadow, and three raised buttons with a 1-pixel bevel. REST01I0/REST02I0.IMG (the hours
    // counter while resting) are the same slab with a sunken box for DFU's counter number and a raised Stop
    // button in a sunken frame. In 3D the slab is a platform PlatformHeight above the plate, its bevel a
    // chamfer, with a hole for each button and for the counter box (a recess down to the plate, the number
    // standing on its floor); the buttons are keys filling their holes exactly, their tops a chamfer above the
    // platform (KeyLift), their painted bevels (and Stop's sunken frame) gone. The pictures' text stands out as voxels
    // (the buttons' riding on their keys) and DFU's counter label is drawn as voxels, with its drop shadow.
    // The 2D shading is taken out of the pictures (FlatPicture): bevels and text covered with 4x4 blocks of
    // clean stone from the same area; the text's drop shadows stay.
    public partial class Panel3D
    {
        // A window's picture with its 2D shading taken out: each area's ring of bevel pixels (ring wide) and its
        // yellow text are covered with stone copied from elsewhere inside the same area (not the text's drop
        // shadow, which stays), 4x4 blocks at a time, so the stone's grain carries on without streaks. A pixel
        // belongs to the last area containing it. An area can take its stone from another (sources: an area's
        // index, or -1 for its own), such as a button's outer bevel line lying on the slab round it.
        class FlatPicture
        {
            public readonly string img;
            public readonly int width, height;
            readonly RectInt[] areas;
            readonly int[] rings;
            readonly int[] sources;
            // The flattened picture, the original's colours in VoxelBuilder's bands, the original (bottom row
            // first), and which pixels are text (x + y * width, y down)
            public Texture2D flat, colours;
            // With fillGaps, the picture with its gaps left see-through (glass, Panel3D.PictureHoles), and those gaps as
            // rects (art pixels, y down), which the window's block is cut through at
            public Texture2D glass;
            public readonly List<RectInt> gaps = new List<RectInt>();
            // Rects whose gaps stay filled with stone in glass too (keys: a letter's inside)
            public RectInt[] solid;
            public Color32[] original;
            public bool[] text;
            // Rects whose yellows aren't writing (a gold button, a painting)
            public RectInt[] plain;
            // Transparent pixels get stone too (from their area's source)
            public bool fillGaps;
            // The palette index DFU makes see-through in this picture, when it isn't 0 (the spell maker's 12). Its gaps
            // are most of it, so only those in solid rects are filled with stone
            public int alphaIndex;
            // Rects whose writing is light grey (the effect editor's), a pixel in from their bevels
            public RectInt[] grey;
            // With fillGaps: only gaps in here are glass (null: anywhere)
            public RectInt? glassIn;
            // Parts of other pictures DFU lays over it (the transport window's greyed ways)
            public struct Patch
            {
                public string img;
                public RectInt from;
                public Vector2Int to;
            }
            public Patch[] patches;
            // Rects with greyed writing, grey on grey: it's where the picture greyedLike has its yellow writing
            public RectInt[] greyed;
            public string greyedLike;
            // Areas covered with the picture's own pixels from the same rows, starting at column from: the painted
            // shadows of the scroll's buttons, which are cast (Panel3D.ScrollShadows). Not the pixels wipeKeeps says
            public struct Wipe
            {
                public RectInt area;
                public int from;
            }
            public Wipe[] wipes;
            public System.Func<int, int, bool> wipeKeeps;
            // Paints it, instead of loading one (the spell maker's tablet)
            public System.Func<PixelCanvas> compose;
            bool failed;

            public FlatPicture(string img, int width, int height, RectInt[] areas, int[] rings, int[] sources = null)
            {
                this.img = img;
                this.width = width;
                this.height = height;
                this.areas = areas;
                this.rings = rings;
                this.sources = sources;
            }

            int SourceOf(int area)
            {
                return sources != null && area < sources.Length && sources[area] >= 0 ? sources[area] : area;
            }

            public bool IsText(int x, int y)
            {
                return x >= 0 && y >= 0 && x < width && y < height && text[x + y * width];
            }

            bool NearText(int x, int y, int reach)
            {
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                        if ((dx != 0 || dy != 0) && IsText(x + dx, y + dy)) return true;
                return false;
            }

            // False when the picture can't be loaded
            public bool Prepare()
            {
                if (flat != null) return true;
                if (failed) return false;
                if (compose != null) return Compose();
                Texture2D texture = null;
                try
                {
                    texture = alphaIndex > 0 ? LoadWithAlpha() : DaggerfallUI.GetTextureFromImg(img, TextureFormat.ARGB32, false);
                }
                catch (System.Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("3D window: could not load " + img + ": " + e.Message);
                }
                if (texture == null || texture.width != width || texture.height != height)
                {
                    if (texture != null)
                        Plugin.LoggerInstance.LogWarning("3D window: " + img + " is " + texture.width + "x" + texture.height + ", not " + width + "x" + height);
                    failed = true;
                    return false;
                }

                Color32[] pixels = texture.GetPixels32();
                int n = width * height;
                // Art (x, y down) to the texture's index (bottom row first)
                System.Func<int, int, int> at = (x, y) => x + (height - 1 - y) * width;
                Color32[] like = null;
                if (greyed != null) like = greyedLike == img ? (Color32[])pixels.Clone() : PixelsOf(greyedLike, width, height);
                if (patches != null)
                    foreach (Patch p in patches)
                    {
                        // (whole bars, so its width is the picture's)
                        Texture2D over = DaggerfallUI.GetTextureFromImg(p.img, TextureFormat.ARGB32, false);
                        if (over == null || p.from.xMax > over.width || p.from.yMax > over.height) continue;
                        Color32[] from = ReadPixels(over);
                        for (int y = 0; y < p.from.height; y++)
                            for (int x = 0; x < p.from.width; x++)
                                pixels[at(p.to.x + x, p.to.y + y)] = from[p.from.x + x + (over.height - 1 - p.from.y - y) * over.width];
                    }
                original = (Color32[])pixels.Clone();
                if (wipes != null)
                    foreach (Wipe w in wipes)
                        for (int y = w.area.yMin; y < w.area.yMax; y++)
                            for (int x = w.area.xMin; x < w.area.xMax; x++)
                                if (wipeKeeps == null || !wipeKeeps(x, y))
                                    pixels[at(x, y)] = original[at(x, y)] = original[at(w.from + x - w.area.xMin, y)];

                text = new bool[n];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color32 c = original[at(x, y)];
                        text[x + y * width] = Yellow(c);
                        if (like != null)
                            foreach (RectInt r in greyed)
                                if (InArt(r, x, y) && Yellow(like[at(x, y)])) text[x + y * width] = true;
                        if (grey != null && c.a > 0 && c.r >= GreyWriting && c.g >= GreyWriting && c.b >= GreyWriting)
                            foreach (RectInt r in grey)
                                if (x > r.xMin && x < r.xMax - 1 && y > r.yMin && y < r.yMax - 1) text[x + y * width] = true;
                        if (plain != null)
                            foreach (RectInt r in plain)
                                if (InArt(r, x, y)) text[x + y * width] = false;
                    }

                // The letters' palest glints (254 255 199), only beside other writing
                var glints = new List<int>();
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color32 c = original[at(x, y)];
                        if (text[x + y * width] || c.a == 0 || c.r < 240 || c.g < 230 || c.b > 210 || c.r - c.b < 40) continue;
                        bool isPlain = false;
                        if (plain != null)
                            foreach (RectInt r in plain)
                                if (InArt(r, x, y)) isPlain = true;
                        if (!isPlain && NearText(x, y, 1)) glints.Add(x + y * width);
                    }
                foreach (int i in glints) text[i] = true;

                int[] owner = new int[n];
                for (int i = 0; i < n; i++) owner[i] = -1;
                for (int a = 0; a < areas.Length; a++)
                    for (int y = Mathf.Max(0, areas[a].yMin); y < Mathf.Min(height, areas[a].yMax); y++)
                        for (int x = Mathf.Max(0, areas[a].xMin); x < Mathf.Min(width, areas[a].xMax); x++)
                            owner[x + y * width] = a;

                bool[] fill = new bool[n], clean = new bool[n];
                var cleanLists = new List<int>[areas.Length];
                for (int a = 0; a < areas.Length; a++) cleanLists[a] = new List<int>();
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int i = x + y * width, a = owner[i];
                        if (a < 0) continue;
                        RectInt r = areas[a];
                        int ring = rings[a];
                        bool inRing = x - r.xMin < ring || r.xMax - 1 - x < ring || y - r.yMin < ring || r.yMax - 1 - y < ring;
                        Color32 c = original[at(x, y)];
                        fill[i] = (inRing && !KeepShading) || text[i] || (fillGaps && c.a == 0 && (alphaIndex == 0 || InSolid(x, y)));
                        bool shadowed = NearText(x, y, 1) || (c.r + c.g + c.b < 200 && NearText(x, y, 2));
                        if (!fill[i] && !inRing && !shadowed && c.a > 0) { clean[i] = true; cleanLists[a].Add(i); }
                    }

                const int Block = 4;
                System.Random random = new System.Random(7);
                var need = new List<int>();
                for (int a = 0; a < areas.Length; a++)
                {
                    int from_ = SourceOf(a);
                    List<int> sources = cleanLists[from_];
                    for (int by = 0; by < height; by += Block)
                        for (int bx = 0; bx < width; bx += Block)
                        {
                            need.Clear();
                            for (int y = by; y < by + Block && y < height; y++)
                                for (int x = bx; x < bx + Block && x < width; x++)
                                    if (fill[x + y * width] && owner[x + y * width] == a) need.Add(x + y * width);
                            if (need.Count == 0) continue;
                            bool copied = false;
                            for (int attempt = 0; attempt < 4000 && !copied && sources.Count > 0; attempt++)
                            {
                                int source = sources[random.Next(sources.Count)];
                                int dx = source % width - need[0] % width, dy = source / width - need[0] / width;
                                bool fits = true;
                                foreach (int i in need)
                                {
                                    int sx = i % width + dx, sy = i / width + dy;
                                    if (sx < 0 || sy < 0 || sx >= width || sy >= height || !clean[sx + sy * width] || owner[sx + sy * width] != from_) { fits = false; break; }
                                }
                                if (!fits) continue;
                                foreach (int i in need)
                                    pixels[at(i % width, i / width)] = original[at(i % width + dx, i / width + dy)];
                                copied = true;
                            }
                            if (copied) continue;
                            // No block fits: each pixel from a clean one of the same row, else anywhere in the area
                            foreach (int i in need)
                            {
                                int y = i / width, from = -1;
                                for (int attempt = 0; attempt < 200 && from < 0; attempt++)
                                {
                                    int x = random.Next(areas[from_].xMin, areas[from_].xMax);
                                    if (x >= 0 && x < width && clean[x + y * width] && owner[x + y * width] == from_) from = x + y * width;
                                }
                                if (from < 0 && sources.Count > 0) from = sources[random.Next(sources.Count)];
                                pixels[at(i % width, y)] = from >= 0 ? original[at(from % width, from / width)] : new Color32(90, 90, 90, 255);
                            }
                        }
                }

                colours = Banded(original, width, height, null);
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                texture.name = "DFUVR flat " + img;
                flat = texture;
                if (fillGaps) glass = MakeGlass(pixels, at);
                return true;
            }

            bool Compose()
            {
                PixelCanvas painted = compose();
                original = painted.original;
                text = painted.text;
                colours = Banded(original, width, height, null);
                flat = new Texture2D(width, height, TextureFormat.ARGB32, false) { name = "DFUVR flat " + img, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                flat.SetPixels32(painted.flat);
                flat.Apply(false, false);
                return true;
            }

            // A painted one's textures, once it isn't shown any more
            public void Free()
            {
                if (flat != null) Destroy(flat);
                if (colours != null) Destroy(colours);
            }

            const byte GreyWriting = 215;

            // The yellows and golds (palette 144-155: REST00I0's title has a 155), not the greys
            static bool Yellow(Color32 c)
            {
                return c.a > 0 && c.r >= 90 && c.g >= 70 && c.b <= 110 && c.r - c.b >= 80;
            }

            // Another picture's pixels (bottom row first), null when it isn't that size
            static Color32[] PixelsOf(string img, int width, int height)
            {
                Texture2D texture = DaggerfallUI.GetTextureFromImg(img, TextureFormat.ARGB32, false);
                return texture != null && texture.width == width && texture.height == height ? ReadPixels(texture) : null;
            }

            bool InSolid(int x, int y)
            {
                if (solid != null)
                    foreach (RectInt r in solid)
                        if (InArt(r, x, y)) return true;
                return false;
            }

            // The picture as DFU's window loads it, with palette index alphaIndex see-through, in a texture of our own.
            // A last row that's all see-through (INFO01I0.IMG's, under its frame) repeats the one above it, so no
            // sliver of glass sticks out below the stone
            Texture2D LoadWithAlpha()
            {
                Texture2D loaded = DaggerfallWorkshop.Utility.ImageReader.GetTexture(img, 0, 0, true, alphaIndex);
                if (loaded == null) return null;
                int w = loaded.width, h = loaded.height;
                Color32[] pixels = ReadPixels(loaded);   // (left alone after: it can be a mod's own picture)
                bool empty = true;
                for (int x = 0; x < w && empty; x++) empty = pixels[x].a == 0;
                if (empty && h > 1)
                    for (int x = 0; x < w; x++) pixels[x] = pixels[x + w];
                Texture2D own = new Texture2D(w, h, TextureFormat.ARGB32, false);
                own.SetPixels32(pixels);
                own.Apply(false, false);
                return own;
            }

            // The picture with its gaps (transparent pixels outside the solid rects) see-through again, and the
            // gaps as rects: runs of a row merged down while the next row has the same run. Specks under 3 pixels
            // (inside a letter on a platform) stay stone
            Texture2D MakeGlass(Color32[] flatPixels, System.Func<int, int, int> at)
            {
                Color32[] pixels = (Color32[])flatPixels.Clone();
                System.Func<int, int, bool> gap = (x, y) =>
                {
                    if (original[at(x, y)].a != 0) return false;
                    if (glassIn.HasValue && !InArt(glassIn.Value, x, y)) return false;
                    return !InSolid(x, y);
                };
                gaps.Clear();
                var open = new Dictionary<Vector2Int, int>();
                var runs = new HashSet<Vector2Int>();
                for (int y = 0; y <= height; y++)
                {
                    runs.Clear();
                    for (int x = 0; y < height && x < width;)
                    {
                        if (!gap(x, y)) { x++; continue; }
                        int start = x;
                        while (x < width && gap(x, y)) x++;
                        runs.Add(new Vector2Int(start, x));
                    }
                    var next = new Dictionary<Vector2Int, int>();
                    foreach (Vector2Int run in runs)
                    {
                        int top;
                        next[run] = open.TryGetValue(run, out top) ? top : y;
                        open.Remove(run);
                    }
                    foreach (KeyValuePair<Vector2Int, int> pair in open)
                        gaps.Add(new RectInt(pair.Key.x, pair.Value, pair.Key.y - pair.Key.x, y - pair.Value));
                    open = next;
                }
                gaps.RemoveAll(r => r.width * r.height < 3);
                foreach (RectInt r in gaps)
                    for (int y = r.yMin; y < r.yMax; y++)
                        for (int x = r.xMin; x < r.xMax; x++)
                            pixels[at(x, y)] = original[at(x, y)];
                Texture2D texture = new Texture2D(width, height, TextureFormat.ARGB32, false);
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                texture.name = "DFUVR glass " + img;
                return texture;
            }

            // A label's colours row by row, like this picture's text in area (its yellows run from light at the
            // top to dark at the bottom): each glyph row takes the commonest text colour of the matching row
            public Texture2D RowColours(RectInt area, int glyphHeight, Texture2D texture)
            {
                int first = -1;
                for (int y = area.yMin; y < area.yMax && first < 0; y++)
                    for (int x = area.xMin; x < area.xMax; x++)
                        if (IsText(x, y)) { first = y; break; }
                Color32[] rows = new Color32[glyphHeight];
                for (int gy = 0; gy < glyphHeight; gy++)
                {
                    Color32 colour = TravelYellow;
                    int y = first + gy;
                    if (first >= 0 && y < area.yMax)
                    {
                        var counts = new Dictionary<int, int>();
                        int best = 0;
                        for (int x = area.xMin; x < area.xMax; x++)
                        {
                            if (!IsText(x, y)) continue;
                            Color32 c = original[x + (height - 1 - y) * width];
                            int key = c.r | c.g << 8 | c.b << 16, count;
                            counts.TryGetValue(key, out count);
                            counts[key] = ++count;
                            if (count > best) { best = count; colour = c; }
                        }
                    }
                    rows[glyphHeight - 1 - gy] = colour;
                }
                return Banded(rows, 1, glyphHeight, texture);
            }
        }

        // Art rects (x, y, width, height in the pictures' pixels, y down)
        static readonly RectInt[] RestButtonsArt = { new RectInt(4, 13, 48, 24), new RectInt(53, 13, 48, 24), new RectInt(102, 13, 48, 24) };
        // The counter's sunken box (its frame included) and the Stop button's sunken frame (the button 1 pixel inside;
        // the frame is flattened to stone like a bevel)
        static readonly RectInt RestCounterBox = new RectInt(4, 10, 15, 9), RestStopWell = new RectInt(32, 25, 42, 12);
        static readonly RectInt RestStopArt = new RectInt(33, 26, 40, 10);
        // Where the counter picture's own text is (HOURS PAST/REMAINING), for the counter's colours
        static readonly RectInt RestCounterText = new RectInt(20, 10, 80, 9);

        static readonly FlatPicture restMainArt = new FlatPicture("REST00I0.IMG", 154, 41,
            new[] { new RectInt(0, 0, 154, 41), RestButtonsArt[0], RestButtonsArt[1], RestButtonsArt[2] }, new[] { 2, 1, 1, 1 });
        static readonly FlatPicture restPastArt = new FlatPicture("REST01I0.IMG", 105, 41,
            new[] { new RectInt(0, 0, 105, 41), RestCounterBox, RestStopWell }, new[] { 2, 1, 2 });
        static readonly FlatPicture restRemainingArt = new FlatPicture("REST02I0.IMG", 105, 41,
            new[] { new RectInt(0, 0, 105, 41), RestCounterBox, RestStopWell }, new[] { 2, 1, 2 });

        static readonly FieldInfo restMainField = AccessTools.Field(typeof(DaggerfallRestWindow), "mainPanel");
        static readonly FieldInfo restCounterField = AccessTools.Field(typeof(DaggerfallRestWindow), "counterPanel");
        static readonly FieldInfo restLabelField = AccessTools.Field(typeof(DaggerfallRestWindow), "counterLabel");
        static readonly FieldInfo restPastTextureField = AccessTools.Field(typeof(DaggerfallRestWindow), "hoursPastTexture");
        static readonly FieldInfo restRemainingTextureField = AccessTools.Field(typeof(DaggerfallRestWindow), "hoursRemainingTexture");
        static readonly FieldInfo[] restButtonFields =
        {
            AccessTools.Field(typeof(DaggerfallRestWindow), "whileButton"),
            AccessTools.Field(typeof(DaggerfallRestWindow), "healedButton"),
            AccessTools.Field(typeof(DaggerfallRestWindow), "loiterButton"),
        };
        static readonly FieldInfo restStopField = AccessTools.Field(typeof(DaggerfallRestWindow), "stopButton");

        DaggerfallRestWindow restWindow;
        Panel restMainPanel;
        Texture2D restMainOriginal;
        TextLabel restHiddenLabel;
        // The shown picture's platform and text, the counter number and its shadow
        Key restPlatform;
        Voxels restText, restCounter, restCounterShadow;
        readonly Dictionary<Button, Voxels> restKeyText = new Dictionary<Button, Voxels>();
        // Holes in this frame's platforms (root space): the surface there is the plate's (SurfaceAt)
        readonly List<Rect> platformHoles = new List<Rect>();
        readonly List<Rect> restHoles = new List<Rect>();

        static bool PrepareRestArt()
        {
            return restMainArt.Prepare() && restPastArt.Prepare() && restRemainingArt.Prepare();
        }

        // Called each frame from LateUpdate with the top window when 3D menus are showing it, null otherwise
        void UpdateRest(UserInterfaceWindow window)
        {
            DaggerfallRestWindow rest = window as DaggerfallRestWindow;
            if (rest != restWindow) RestoreRest();
            if (rest == null)
            {
                SetRestObjects(false);
                return;
            }
            restWindow = rest;
            // DFU sets a window up on its first frame, so its panels can turn up a frame after the window
            Panel main = restMainField != null ? restMainField.GetValue(rest) as Panel : null;
            Panel counter = restCounterField != null ? restCounterField.GetValue(rest) as Panel : null;
            Panel shown = main != null && main.Enabled ? main : counter != null && counter.Enabled ? counter : null;
            if (shown == null)
            {
                SetRestObjects(false);
                return;
            }

            // The flattened picture instead of DFU's (it sets the counter's every frame)
            FlatPicture art;
            if (shown == main)
            {
                art = restMainArt;
                if (main.BackgroundTexture != art.flat)
                {
                    restMainOriginal = main.BackgroundTexture;
                    restMainPanel = main;
                    if (restMainOriginal != null) art.flat.filterMode = restMainOriginal.filterMode;
                    main.BackgroundTexture = art.flat;
                }
            }
            else
            {
                Texture2D past = restPastTextureField != null ? restPastTextureField.GetValue(rest) as Texture2D : null;
                Texture2D current = counter.BackgroundTexture;
                art = current == past || current == restPastArt.flat ? restPastArt : restRemainingArt;
                if (current != art.flat)
                {
                    if (current != null) art.flat.filterMode = current.filterMode;
                    counter.BackgroundTexture = art.flat;
                }
            }
            SetRestObjects(true);

            Rect panel = shown.Rectangle;
            float px = panel.width / art.width, py = panel.height / art.height;
            float back = FaceZ() - Surface3D.PlateHeight, top = back - PlatformHeight;
            string signature = Signature(panel) + "|" + art.img;

            // The platform, with its holes
            var holesArt = new List<RectInt>();
            if (art == restMainArt) holesArt.AddRange(RestButtonsArt);
            else { holesArt.Add(RestCounterBox); holesArt.Add(RestStopArt); }
            if (restPlatform == null)
            {
                restPlatform = new Key();
                restPlatform.go = NewMeshObject("Rest Platform", keyMaterial, out restPlatform.mesh);
                restPlatform.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
            }
            Vector3 a, b;
            Vector2 uvA, uvB, uv;
            if (!ToRoot(panel.xMin, panel.yMin, out a, out uvA) | !ToRoot(panel.xMax, panel.yMax, out b, out uvB))
                restPlatform.mesh.Clear();
            else
            {
                restHoles.Clear();
                foreach (RectInt h in holesArt)
                {
                    Rect hr = ArtRect(panel, px, py, h);
                    Vector3 ha, hb;
                    ToRoot(hr.xMin, hr.yMin, out ha, out uv);
                    ToRoot(hr.xMax, hr.yMax, out hb, out uv);
                    Rect root = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
                    restHoles.Add(root);
                    platformHoles.Add(root);
                }
                raised.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
                // The bevel was two picture pixels wide
                Vector3 pixelEnd;
                ToRoot(panel.xMin + 2f * px, panel.yMin, out pixelEnd, out uv);
                float chamfer = Mathf.Min(Mathf.Abs(pixelEnd.x - a.x), PlatformHeight * 0.8f);
                BuildPlatformWithHoles(restPlatform.mesh, a, b, uvA, uvB, restHoles, back, PlatformHeight, chamfer);
            }

            // The picture's text on the platform (the buttons' rides on their keys)
            if (restText == null) restText = NewVoxels("Rest Text", root);
            if (restText.signature != signature)
            {
                restText.signature = signature;
                VoxelBuilder vb = new VoxelBuilder(art.width, art.height);
                for (int y = 0; y < art.height; y++)
                    for (int x = 0; x < art.width; x++)
                    {
                        if (!art.IsText(x, y) || InAny(holesArt, x, y)) continue;
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, top,
                            art.IsText(x - 1, y), art.IsText(x + 1, y), art.IsText(x, y - 1), art.IsText(x, y + 1), x, art.height - 1 - y);
                    }
                vb.Apply(restText, art.colours);
            }

            // The buttons' letters
            if (art == restMainArt)
                for (int i = 0; i < restButtonFields.Length; i++)
                    RestKeyLetters(restButtonFields[i], RestButtonsArt[i], art, panel, px, py, signature);
            else
                RestKeyLetters(restStopField, RestStopArt, art, panel, px, py, signature);

            // The counter's number, on the floor of its box
            TextLabel label = restLabelField != null ? restLabelField.GetValue(rest) as TextLabel : null;
            bool counting = shown == counter && label != null;
            if (restCounter == null)
            {
                restCounter = NewVoxels("Rest Counter", root);
                restCounterShadow = NewVoxels("Rest Counter Shadow", root);
            }
            if (restCounter.go.activeSelf != counting) restCounter.go.SetActive(counting);
            if (restCounterShadow.go.activeSelf != counting) restCounterShadow.go.SetActive(counting);
            if (counting)
            {
                if (label.Enabled)
                {
                    label.Enabled = false;
                    restHiddenLabel = label;
                }
                Voxels voxels = restCounter;
                LabelVoxels(voxels, label, back, signature + "|" + art.img, h => art.RowColours(RestCounterText, h, voxels.material.mainTexture as Texture2D), restCounterShadow);
            }
        }

        static bool InAny(List<RectInt> rects, int x, int y)
        {
            foreach (RectInt r in rects)
                if (InArt(r, x, y)) return true;
            return false;
        }

        void RestKeyLetters(FieldInfo field, RectInt art, FlatPicture picture, Rect panel, float px, float py, string signature)
        {
            Button button = field != null ? field.GetValue(restWindow) as Button : null;
            PictureKeyLetters(button, art, picture, panel, px, py, signature, restKeyText);
        }

        // A button's letters from a picture (its art rect), built on the panel's face and moved out with its key's top
        void PictureKeyLetters(Button button, RectInt art, FlatPicture picture, Rect panel, float px, float py, string signature, Dictionary<Button, Voxels> store)
        {
            Key key;
            if (button == null || !keys.TryGetValue(button, out key) || key.go == null) return;
            Voxels letters;
            if (!store.TryGetValue(button, out letters) || letters.go == null)
            {
                letters = NewVoxels("Key Letters", key.go.transform);
                store[button] = letters;
            }
            letters.go.transform.localPosition = new Vector3(0f, 0f, -key.height);
            if (letters.signature == signature) return;
            letters.signature = signature;
            float face = FaceZ();
            VoxelBuilder vb = new VoxelBuilder(picture.width, picture.height);
            for (int y = art.yMin; y < art.yMax; y++)
                for (int x = art.xMin; x < art.xMax; x++)
                    if (picture.IsText(x, y))
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, face,
                            picture.IsText(x - 1, y), picture.IsText(x + 1, y), picture.IsText(x, y - 1), picture.IsText(x, y + 1), x, picture.height - 1 - y);
            vb.Apply(letters, picture.colours);
        }

        void SetRestObjects(bool show)
        {
            if (restPlatform != null && restPlatform.go.activeSelf != show) restPlatform.go.SetActive(show);
            if (restText != null && restText.go.activeSelf != show) restText.go.SetActive(show);
            if (!show && restCounter != null)
            {
                if (restCounter.go.activeSelf) restCounter.go.SetActive(false);
                if (restCounterShadow.go.activeSelf) restCounterShadow.go.SetActive(false);
            }
        }

        // DFU's pictures and counter back, when the window closes, another window covers it or 3D menus go off
        void RestoreRest()
        {
            if (restMainPanel != null && restMainOriginal != null && restMainPanel.BackgroundTexture == restMainArt.flat)
                restMainPanel.BackgroundTexture = restMainOriginal;
            if (restWindow != null)
            {
                Panel counter = restCounterField != null ? restCounterField.GetValue(restWindow) as Panel : null;
                if (counter != null)
                {
                    if (counter.BackgroundTexture == restPastArt.flat && restPastTextureField != null)
                        counter.BackgroundTexture = restPastTextureField.GetValue(restWindow) as Texture2D;
                    else if (counter.BackgroundTexture == restRemainingArt.flat && restRemainingTextureField != null)
                        counter.BackgroundTexture = restRemainingTextureField.GetValue(restWindow) as Texture2D;
                }
            }
            if (restHiddenLabel != null) restHiddenLabel.Enabled = true;
            restHiddenLabel = null;
            restWindow = null;
            restMainPanel = null;
            restMainOriginal = null;
        }

        // A raised box with chamfered front edges and straight-sided holes (any number, overlapping or not) down
        // to the surface it stands on: its top is cut on a grid through the holes' edges, and a wall faces into
        // a hole wherever a hole's cell meets the top. Submeshes as BuildPlatform's.
        void BuildPlatformWithHoles(Mesh mesh, Vector3 corner, Vector3 opposite, Vector2 uvCorner, Vector2 uvOpposite, List<Rect> holes, float back, float height, float c)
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

            top(new Vector3(x0, y1, sideFront), new Vector3(x1, y1, sideFront), new Vector3(xi1, yi1, front), new Vector3(xi0, yi1, front), TopChamfer);
            top(new Vector3(x0, y0, sideFront), new Vector3(x0, y1, sideFront), new Vector3(xi0, yi1, front), new Vector3(xi0, yi0, front), LeftChamfer);
            top(new Vector3(x1, y1, sideFront), new Vector3(x1, y0, sideFront), new Vector3(xi1, yi0, front), new Vector3(xi1, yi1, front), RightChamfer);
            top(new Vector3(x1, y0, sideFront), new Vector3(x0, y0, sideFront), new Vector3(xi0, yi0, front), new Vector3(xi1, yi0, front), BottomChamfer);

            // The top on a grid through the holes' edges (holes kept inside the chamfer)
            var xs = new List<float> { xi0, xi1 };
            var ys = new List<float> { yi0, yi1 };
            var cut = new List<Rect>();
            foreach (Rect h in holes)
            {
                Rect k = Rect.MinMaxRect(Mathf.Max(h.xMin, xi0), Mathf.Max(h.yMin, yi0), Mathf.Min(h.xMax, xi1), Mathf.Min(h.yMax, yi1));
                if (k.width <= 0f || k.height <= 0f) continue;
                cut.Add(k);
                xs.Add(k.xMin); xs.Add(k.xMax);
                ys.Add(k.yMin); ys.Add(k.yMax);
            }
            SortUnique(xs);
            SortUnique(ys);
            int nx = xs.Count - 1, ny = ys.Count - 1;
            bool[,] open = new bool[Mathf.Max(nx, 0), Mathf.Max(ny, 0)];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    Vector2 centre = new Vector2((xs[i] + xs[i + 1]) / 2f, (ys[j] + ys[j + 1]) / 2f);
                    foreach (Rect k in cut)
                        if (k.Contains(centre)) { open[i, j] = true; break; }
                }
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    float ax = xs[i], bx = xs[i + 1], ay = ys[j], by = ys[j + 1];
                    if (!open[i, j])
                    {
                        top(new Vector3(ax, ay, front), new Vector3(ax, by, front), new Vector3(bx, by, front), new Vector3(bx, ay, front), Color.white);
                        continue;
                    }
                    // Walls where the top (or the chamfered rim, past the grid) meets this hole's cell, facing into it
                    if (i == 0 || !open[i - 1, j])
                        side(new Vector3(ax, ay, back), new Vector3(ax, by, back), new Vector3(ax, by, front), new Vector3(ax, ay, front), Vector3.right);
                    if (i == nx - 1 || !open[i + 1, j])
                        side(new Vector3(bx, ay, back), new Vector3(bx, by, back), new Vector3(bx, by, front), new Vector3(bx, ay, front), Vector3.left);
                    if (j == 0 || !open[i, j - 1])
                        side(new Vector3(ax, ay, back), new Vector3(bx, ay, back), new Vector3(bx, ay, front), new Vector3(ax, ay, front), Vector3.up);
                    if (j == ny - 1 || !open[i, j + 1])
                        side(new Vector3(ax, by, back), new Vector3(bx, by, back), new Vector3(bx, by, front), new Vector3(ax, by, front), Vector3.down);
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

        static void SortUnique(List<float> values)
        {
            values.Sort();
            for (int i = values.Count - 1; i > 0; i--)
                if (values[i] - values[i - 1] < 1e-6f) values.RemoveAt(i);
        }
    }
}
