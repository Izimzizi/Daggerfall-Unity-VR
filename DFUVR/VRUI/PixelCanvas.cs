using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // A picture painted at Daggerfall's own pixels out of its art: the menus' stone, bevels in the colours of the painted
    // ones, parts of its pictures and its small font, for windows the mod lays out itself (the spell maker). The writing
    // is kept apart, so it can stand out as voxels: flat is the picture without it (its painted shadow stays), original
    // with it, text which pixels it is. x to the right, y down.
    public class PixelCanvas
    {
        public static readonly Color32 Yellow = new Color32(226, 220, 0, 255), Pale = new Color32(255, 250, 150, 255);
        public static readonly Color32 Grey = new Color32(186, 186, 190, 255), White = new Color32(240, 240, 235, 255);
        public static readonly Color32 Greyed = new Color32(134, 134, 138, 255);
        public static readonly Color32 Shadow = new Color32(36, 36, 40, 255), GoldShadow = new Color32(60, 52, 0, 255), RedShadow = new Color32(44, 8, 4, 255);
        // A gold and a red stone's middle colour (Tint)
        public static readonly Color Gold = new Color(150f / 255f, 128f / 255f, 0f), Red = new Color(120f / 255f, 24f / 255f, 8f / 255f);

        // The stone the menus' tablets are cut from, a pixel of it for each of the picture's
        const int SlabWidth = StoneBlock.TextureWidth, SlabHeight = StoneBlock.TextureHeight;
        static Color32[] slab;
        static float slabMean;

        public readonly int width, height;
        // Bottom row first
        public readonly Color32[] flat, original;
        // x + y * width
        public readonly bool[] text;
        // What's written on it in chalk, which isn't part of the picture (ChalkSheet)
        internal ChalkSheet chalk;
        // Where on the slab its corner is, so pictures cut from it aren't all alike
        readonly int slabX, slabY;

        public PixelCanvas(int width, int height, int slabX = 0, int slabY = 0)
        {
            this.width = width;
            this.height = height;
            this.slabX = slabX;
            this.slabY = slabY;
            flat = new Color32[width * height];
            original = new Color32[width * height];
            text = new bool[width * height];
            if (slab != null) return;
            slab = DFArt.StonePixels(SlabWidth, SlabHeight, StoneBlock.FaceStoneBrightness);
            long sum = 0;
            foreach (Color32 c in slab) sum += c.r + c.g + c.b;
            slabMean = sum / (3f * slab.Length);
        }

        // The same picture as another of its size
        public void Copy(PixelCanvas other)
        {
            other.flat.CopyTo(flat, 0);
            other.original.CopyTo(original, 0);
        }

        public bool IsText(int x, int y)
        {
            return x >= 0 && y >= 0 && x < width && y < height && text[x + y * width];
        }

        internal void Set(int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            int i = x + (height - 1 - y) * width;
            flat[i] = original[i] = c;
        }

        internal Color32 Get(int x, int y) { return flat[x + (height - 1 - y) * width]; }

        static byte Lit(float v) { return (byte)Mathf.Clamp(v, 0f, 255f); }

        // Bare stone, this bright beside the tablet's
        public void Stone(RectInt r, float brightness = 1f)
        {
            for (int i = 0; i < 256; i++) lit[i] = Lit(i * brightness);
            int left = Mathf.Max(0, r.xMin), right = Mathf.Min(width, r.xMax);
            for (int y = Mathf.Max(0, r.yMin); y < Mathf.Min(height, r.yMax); y++)
            {
                int row = SlabRow(y), to = (height - 1 - y) * width;
                for (int x = left; x < right; x++)
                {
                    Color32 c = slab[row + Mod(x + slabX, SlabWidth)];
                    c.r = lit[c.r]; c.g = lit[c.g]; c.b = lit[c.b]; c.a = 255;
                    flat[to + x] = original[to + x] = c;
                }
            }
        }

        // Every brightness as Stone has it now (whole tablets are painted anew as they change, so it's kept quick)
        static readonly byte[] lit = new byte[256];

        static int Mod(int a, int b) { a %= b; return a < 0 ? a + b : a; }
        int SlabRow(int y) { return Mod(SlabHeight - 1 - y - slabY, SlabHeight) * SlabWidth; }

        Color32 SlabAt(int x, int y)
        {
            return slab[SlabRow(y) + Mod(x + slabX, SlabWidth)];
        }

        // Stone of another colour: Daggerfall's gold and red buttons keep the stone's grain
        public void Tint(RectInt r, Color tint)
        {
            for (int y = r.yMin; y < r.yMax; y++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    Color32 c = SlabAt(x, y);
                    float k = (c.r + c.g + c.b) / (3f * slabMean) * 255f;
                    Set(x, y, new Color32(Lit(tint.r * k), Lit(tint.g * k), Lit(tint.b * k), 255));
                }
        }

        // A bevel a pixel wide inside a rect, lit from the top left like the menus' stone
        public void Bevel(RectInt r, Color32 light, Color32 dark)
        {
            for (int x = r.xMin; x < r.xMax; x++) { Set(x, r.yMin, light); Set(x, r.yMax - 1, dark); }
            for (int y = r.yMin; y < r.yMax; y++) { if (y < r.yMax - 1) Set(r.xMin, y, light); if (y > r.yMin) Set(r.xMax - 1, y, dark); }
        }

        static readonly Color32 BevelLight = new Color32(150, 150, 156, 255), BevelDark = new Color32(46, 46, 50, 255);

        public void Raised(RectInt r) { Bevel(r, BevelLight, BevelDark); }
        public void Sunken(RectInt r) { Bevel(r, BevelDark, BevelLight); }

        // The parchment of Daggerfall's lists (the bare part of PICK00I0.IMG, turned over where it's used again), dark and
        // worn at its edges
        static readonly RectInt Bare = new RectInt(45, 25, 120, 74);

        static int Over(int i, int n)
        {
            i = Mod(i, 2 * n);
            return i < n ? i : 2 * n - 1 - i;
        }

        // A pixel of it
        internal static Color32 BareParchment(int x, int y)
        {
            Source parchment = Load("PICK00I0.IMG");
            if (parchment == null) return new Color32(196, 154, 105, 255);
            return parchment.pixels[Bare.x + Over(x, Bare.width) + (parchment.height - 1 - Bare.y - Over(y, Bare.height)) * parchment.width];
        }

        public void Parchment(RectInt r)
        {
            for (int y = r.yMin; y < r.yMax; y++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    Color32 c = BareParchment(x - r.xMin, y - r.yMin);
                    int edge = Mathf.Min(Mathf.Min(x - r.xMin, r.xMax - 1 - x), Mathf.Min(y - r.yMin, r.yMax - 1 - y));
                    float k = edge <= 1 ? 0.6f : edge == 2 ? 0.82f : 1f;
                    Set(x, y, new Color32(Lit(c.r * k), Lit(c.g * k), Lit(c.b * k), 255));
                }
        }

        // A line one pixel cut into the stone, with its lit lower edge
        public void Groove(int x, int y, int length)
        {
            for (int i = 0; i < length; i++) { Set(x + i, y, new Color32(52, 52, 56, 255)); Set(x + i, y + 1, new Color32(122, 122, 128, 255)); }
        }

        // ---- Pictures ----

        // A picture's pixels, as they are in the file (palette index 0 see-through or not makes no difference here)
        public class Source
        {
            public int width, height;
            public Color32[] pixels;
        }

        static readonly Dictionary<string, Source> sources = new Dictionary<string, Source>();

        public static Source Load(string img)
        {
            Source source;
            if (sources.TryGetValue(img, out source)) return source;
            Texture2D t = null;
            try { t = ImageReader.GetTexture(img); }
            catch (System.Exception e) { Plugin.LoggerInstance.LogWarning("Could not load " + img + ": " + e.Message); }
            source = t != null ? new Source { width = t.width, height = t.height, pixels = Panel3D.ReadPixels(t) } : null;
            sources[img] = source;
            return source;
        }

        // Part of a picture with its top left at (x, y); brightness and added grey for a greyed one; cut: without the grey
        // stone it's painted on, as far as that reaches in from its edges
        public void Picture(int x, int y, Source source, RectInt from, float brightness = 1f, float add = 0f, bool cut = false)
        {
            if (source == null) return;
            HashSet<Vector2Int> ground = cut ? Ground(source, from) : null;
            for (int j = 0; j < from.height; j++)
                for (int i = 0; i < from.width; i++)
                {
                    int sx = from.x + i, sy = from.y + j;
                    if (sx < 0 || sy < 0 || sx >= source.width || sy >= source.height) continue;
                    Color32 c = source.pixels[sx + (source.height - 1 - sy) * source.width];
                    if (c.a == 0 || ground != null && ground.Contains(new Vector2Int(i, j))) continue;
                    Set(x + i, y + j, new Color32(Lit(c.r * brightness + add), Lit(c.g * brightness + add), Lit(c.b * brightness + add), 255));
                }
        }

        static HashSet<Vector2Int> Ground(Source source, RectInt from)
        {
            var ground = new HashSet<Vector2Int>();
            var next = new Queue<Vector2Int>();
            System.Action<int, int> visit = (i, j) =>
            {
                var p = new Vector2Int(i, j);
                if (i < 0 || j < 0 || i >= from.width || j >= from.height || ground.Contains(p)) return;
                int sx = from.x + i, sy = from.y + j;
                if (sx < 0 || sy < 0 || sx >= source.width || sy >= source.height) return;
                Color32 c = source.pixels[sx + (source.height - 1 - sy) * source.width];
                if (Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b) > 12) return;
                ground.Add(p);
                next.Enqueue(p);
            };
            for (int i = 0; i < from.width; i++) { visit(i, 0); visit(i, from.height - 1); }
            for (int j = 0; j < from.height; j++) { visit(0, j); visit(from.width - 1, j); }
            while (next.Count > 0)
            {
                Vector2Int p = next.Dequeue();
                visit(p.x - 1, p.y); visit(p.x + 1, p.y); visit(p.x, p.y - 1); visit(p.x, p.y + 1);
            }
            return ground;
        }

        // An arrow pointing left or right, carved (its middle's left end at x, y)
        public void Arrow(int x, int y, bool left, Color32 colour)
        {
            for (int i = 0; i < 4; i++)
                for (int j = -i; j <= i; j++)
                    Set(left ? x + i : x + 3 - i, y + j, colour);
        }

        // ---- Writing ----

        // The rows a capital letter fills
        public const int Capital = 5;

        static DaggerfallFont Font { get { return DaggerfallUI.DefaultFont; } }

        // How wide a line is, without the space after its last letter
        public static int Width(string line)
        {
            // (looking the font up is slow, so once a line)
            DaggerfallFont font = Font;
            int width = 0;
            foreach (char c in line)
            {
                int code = Panel3D.ClassicCode(font, c);
                if (font.HasGlyph(code)) width += font.GetGlyph(code).width + 1;
            }
            return Mathf.Max(0, width - 1);
        }

        // Cut to what fits
        public static string Fit(string line, int most)
        {
            if (Width(line) <= most) return line;
            while (line.Length > 0 && Width(line + "...") > most) line = line.Substring(0, line.Length - 1);
            return line.TrimEnd() + "...";
        }

        // In lines no wider than most, broken between words; what's left over is cut off the last
        public static string[] Wrap(string line, int most, int lines)
        {
            var made = new List<string>();
            string current = "";
            foreach (string word in line.Split(' '))
            {
                string longer = current.Length > 0 ? current + " " + word : word;
                if (current.Length > 0 && Width(longer) > most && made.Count < lines - 1)
                {
                    made.Add(current);
                    current = word;
                }
                else
                    current = longer;
            }
            made.Add(Fit(current, most));
            return made.ToArray();
        }

        static readonly Vector2Int[] ShadowOffsets = { new Vector2Int(-1, 0), new Vector2Int(-1, 1), new Vector2Int(0, 1) };

        // The pixels of a line of writing, its first letter's top left at (x, y)
        internal static List<Vector2Int> Letters(int x, int y, string line)
        {
            var ink = new List<Vector2Int>();
            DaggerfallFont font = Font;
            int rows = font.GlyphHeight;
            foreach (char c in line)
            {
                int code = Panel3D.ClassicCode(font, c);
                if (!font.HasGlyph(code)) continue;
                DaggerfallFont.GlyphInfo glyph = font.GetGlyph(code);
                if (glyph.colors != null && glyph.colors.Length >= glyph.width * rows)
                    for (int gy = 0; gy < rows; gy++)
                        for (int gx = 0; gx < glyph.width; gx++)
                            if (Panel3D.GlyphPixel(glyph.colors, glyph.width, rows, gx, gy)) ink.Add(new Vector2Int(x + gx, y + gy));
                x += glyph.width + 1;
            }
            return ink;
        }

        // A line of writing with the shadow Daggerfall paints under its own, its first letter's top left at (x, y)
        public void Write(int x, int y, string line, Color32 colour, Color32 shadow) { Raise(Letters(x, y, line), colour, shadow); }

        // Flat writing, as in ink on parchment: part of the picture
        public void Inscribe(int x, int y, string line, Color32 ink)
        {
            foreach (Vector2Int p in Letters(x, y, line)) Set(p.x, p.y, ink);
        }

        // One more pixel of writing
        internal void Mark(int x, int y, Color32 colour)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            text[x + y * width] = true;
            original[x + (height - 1 - y) * width] = colour;
        }

        // A minus or a plus in the middle of a key, raised like writing
        public void Sign(RectInt r, bool plus, Color32 colour, Color32 shadow)
        {
            var ink = new List<Vector2Int>();
            int mx = r.x + r.width / 2, my = r.y + r.height / 2, reach = Mathf.Min(r.width, r.height) / 2 - 3;
            for (int i = -reach; i <= reach; i++)
            {
                ink.Add(new Vector2Int(mx + i, my));
                if (plus && i != 0) ink.Add(new Vector2Int(mx, my + i));
            }
            Raise(ink, colour, shadow);
        }

        void Raise(List<Vector2Int> ink, Color32 colour, Color32 shadow)
        {
            foreach (Vector2Int p in ink)
                if (p.x >= 0 && p.y >= 0 && p.x < width && p.y < height) text[p.x + p.y * width] = true;
            foreach (Vector2Int p in ink)
                foreach (Vector2Int o in ShadowOffsets)
                    if (!IsText(p.x + o.x, p.y + o.y)) Set(p.x + o.x, p.y + o.y, shadow);
            foreach (Vector2Int p in ink)
                if (IsText(p.x, p.y)) original[p.x + (height - 1 - p.y) * width] = colour;
        }

        public void WriteCentred(int middle, int y, string line, Color32 colour, Color32 shadow)
        {
            Write(middle - Width(line) / 2, y, line, colour, shadow);
        }

        public void WriteRight(int right, int y, string line, Color32 colour, Color32 shadow)
        {
            Write(right - Width(line), y, line, colour, shadow);
        }
    }
}
