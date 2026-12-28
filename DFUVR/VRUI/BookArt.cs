using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // What the spellbook under the altar's orb (SpellAltar.Book.cs) is made of, painted on a PixelCanvas: pages and torn
    // cards of Daggerfall's parchment written on in ink, its pictures of the targets and elements in faded watercolours, the
    // chosen one's in full colour and framed in gold leaf. The stone of the other looks (SpellMakerState, SpellEffects) done over.
    static class BookArt
    {
        public static readonly Color32 Ink = SpellEffects.Ink, Red = new Color32(142, 22, 8, 255), Soft = new Color32(104, 72, 38, 255), Faint = new Color32(146, 110, 66, 255);
        // What can't be chosen, on its faded card
        static readonly Color32 Gone = new Color32(84, 66, 46, 255);

        // A line of writing with room under it for its longer letters
        public const int Line = 9;

        // ---- Cards ----

        // How deep each pixel of a card is in from its torn edge (1: on it; 0: torn off), x + y * width, y down. Those less
        // than 24 high are torn less, for their writing's sake
        static readonly Dictionary<long, int[]> depths = new Dictionary<long, int[]>();

        public static int[] Depths(int w, int h, int seed)
        {
            long id = seed * 1000000L + w * 1000L + h;
            int[] d;
            if (depths.TryGetValue(id, out d)) return d;
            d = new int[w * h];
            int most = h < 24 ? 1 : 2;
            System.Func<int, int, int> bite = (i, side) => Mathf.Clamp((int)(Mathf.PerlinNoise(seed * 3.7f + i * 0.19f, side * 9.1f + seed * 1.3f) * 4.4f - 1.2f), 0, side < 2 ? most : 2);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int left = bite(y, 2), right = bite(y, 3), top = bite(x, 0), bottom = bite(x, 1);
                    bool corner = Mathf.Min(x, w - 1 - x) + Mathf.Min(y, h - 1 - y) < 2;
                    d[x + y * w] = x < left || x >= w - right || y < top || y >= h - bottom || corner ? 0 : 99;
                }
            // From the left and above, then from the right and below
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    d[x + y * w] = Mathf.Min(d[x + y * w], 1 + Mathf.Min(x > 0 ? d[x - 1 + y * w] : 0, y > 0 ? d[x + (y - 1) * w] : 0));
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                    d[x + y * w] = Mathf.Min(d[x + y * w], 1 + Mathf.Min(x < w - 1 ? d[x + 1 + y * w] : 0, y < h - 1 ? d[x + (y + 1) * w] : 0));
            depths[id] = d;
            return d;
        }

        static Color32 Times(Color32 c, float k) { return new Color32((byte)Mathf.Clamp(c.r * k, 0f, 255f), (byte)Mathf.Clamp(c.g * k, 0f, 255f), (byte)Mathf.Clamp(c.b * k, 0f, 255f), 255); }

        static readonly Color32 leaf = new Color32(214, 166, 48, 255), leafLight = new Color32(255, 230, 128, 255), leafDark = new Color32(138, 92, 20, 255);

        // A torn card all over the canvas, browned at its edges; gilded: inside them a frame of gold leaf, two pixels wide;
        // faded: one that can't be chosen
        public static void Card(PixelCanvas c, int seed, bool gilded = false, bool faded = false)
        {
            int w = c.width, h = c.height;
            int[] depth = Depths(w, h, seed);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int d = depth[x + y * w];
                    float stain = 0.95f + 0.12f * Mathf.PerlinNoise((x + seed * 11) * 0.09f, (y + seed * 5) * 0.09f);
                    if (gilded && (d == 2 || d == 3))
                    {
                        // (lit from the top left, like all of the menus)
                        bool lit = Mathf.Min(x, y) < Mathf.Min(w - 1 - x, h - 1 - y);
                        c.Set(x, y, Times(d == 2 ? lit ? leafLight : leafDark : leaf, 0.9f + 0.2f * Mathf.PerlinNoise(x * 0.7f + seed, y * 0.7f)));
                        continue;
                    }
                    float k = d <= 1 ? 0.5f : gilded ? 1.06f : d == 2 ? 0.78f : d == 3 ? 0.93f : 1f;
                    Color32 p = Times(PixelCanvas.BareParchment(x + seed * 37, y + seed * 23), k * stain);
                    c.Set(x, y, faded ? (Color32)Color.Lerp(Times(p, 0.8f), new Color32(116, 106, 92, 255), 0.35f) : p);
                }
        }

        // A smooth piece of it, paler: something on a page that's pressed, or written anew
        public static void Slip(PixelCanvas c, RectInt r, int seed, bool gilded = false)
        {
            for (int y = r.yMin; y < r.yMax; y++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x - r.xMin, r.xMax - 1 - x), Mathf.Min(y - r.yMin, r.yMax - 1 - y));
                    bool lit = Mathf.Min(x - r.xMin, y - r.yMin) < Mathf.Min(r.xMax - 1 - x, r.yMax - 1 - y);
                    if (gilded && d < 2) c.Set(x, y, d == 0 ? lit ? leafLight : leafDark : leaf);
                    else c.Set(x, y, Times(PixelCanvas.BareParchment(x + seed * 31, y + seed * 17), d == 0 ? lit ? 0.92f : 0.62f : 1.09f));
                }
        }

        // ---- Pictures ----

        // One of Daggerfall's grey pictures as an ink drawing: what stands out from its ground, lighter or darker, is drawn.
        // Only where the card is this deep
        public static void Draw(PixelCanvas c, int x, int y, PixelCanvas.Source source, RectInt from, Color32 ink, int[] depth, int deep)
        {
            if (source == null) return;
            var all = new List<int>();
            System.Func<int, int, int> grey = (i, j) =>
            {
                Color32 p = source.pixels[from.x + i + (source.height - 1 - from.y - j) * source.width];
                return p.r + p.g + p.b;
            };
            for (int j = 0; j < from.height; j++)
                for (int i = 0; i < from.width; i++) all.Add(grey(i, j));
            all.Sort();
            float ground = all[all.Count / 2], most = Mathf.Max(24f, Mathf.Max(all[all.Count * 97 / 100] - ground, ground - all[all.Count * 3 / 100]));
            for (int j = 0; j < from.height; j++)
                for (int i = 0; i < from.width; i++)
                {
                    if (depth != null && depth[x + i + (y + j) * c.width] < deep) continue;
                    // In four strengths of ink
                    float much = Mathf.Clamp01((Mathf.Abs(grey(i, j) - ground) / most - 0.16f) / 0.7f);
                    c.Set(x + i, y + j, Color32.Lerp(c.Get(x + i, y + j), ink, Mathf.Ceil(much * 4f) / 4f * 0.92f));
                }
        }

        // One of its coloured pictures, as it is
        static void Painted(PixelCanvas c, int x, int y, PixelCanvas.Source source, RectInt from, int[] depth, int deep)
        {
            if (source == null) return;
            for (int j = 0; j < from.height; j++)
                for (int i = 0; i < from.width; i++)
                    if (depth[x + i + (y + j) * c.width] >= deep) c.Set(x + i, y + j, source.pixels[from.x + i + (source.height - 1 - from.y - j) * source.width]);
        }

        // One in thin colours, its golden ground left out; faded: only a trace of it
        static void Tinted(PixelCanvas c, int x, int y, PixelCanvas.Source source, RectInt from, int[] depth, int deep, bool faded)
        {
            if (source == null) return;
            for (int j = 0; j < from.height; j++)
                for (int i = 0; i < from.width; i++)
                {
                    if (depth[x + i + (y + j) * c.width] < deep) continue;
                    Color32 p = source.pixels[from.x + i + (source.height - 1 - from.y - j) * source.width], card = c.Get(x + i, y + j), mixed;
                    if (p.b < 45 && p.r >= p.g && p.r - p.g < 60)
                        // The ground: what's darker in it is drawn in ink, what's lighter shines
                        mixed = p.r <= 150 ? Color32.Lerp(card, Ink, Mathf.Clamp01((108 - p.r) / 60f) * 0.9f) : p.r > 215 ? p : Color32.Lerp(card, new Color32(196, 120, 20, 255), (p.r - 150) / 80f);
                    else
                        mixed = Color32.Lerp(Color32.Lerp(card, p, 0.8f), Ink, 0.25f * Mathf.Clamp01((110f - Grey(p)) / 110f));
                    c.Set(x + i, y + j, faded ? Color32.Lerp(card, Ink, Mathf.Clamp01((Grey(card) - 0.72f * Grey(mixed)) / 200f)) : mixed);
                }
        }

        static float Grey(Color32 p) { return p.r * 0.3f + p.g * 0.5f + p.b * 0.2f; }

        // ---- Writing ----

        // As it's written in a book: what the stones say in capitals starts with one
        public static string Said(string text)
        {
            if (text.Length < 2 || text != text.ToUpperInvariant()) return text;
            return text.Substring(0, 1) + text.Substring(1).ToLowerInvariant();
        }

        public static void Centred(PixelCanvas c, int middle, int y, string text, Color32 ink) { c.Inscribe(middle - PixelCanvas.Width(text) / 2, y, text, ink); }

        // Paragraphs down a page, each line as wide as the page is there (its left and right by the line's y). What there's
        // no room for loses its last sentences
        public static void Flow(PixelCanvas c, List<KeyValuePair<string, Color32>> paragraphs, int top, int bottom, System.Func<int, Vector2Int> across)
        {
            var text = new List<string>();
            foreach (KeyValuePair<string, Color32> p in paragraphs) text.Add(p.Key);
            var lines = new List<KeyValuePair<Vector2Int, string>>();
            var of = new List<int>();
            for (int tries = 0; tries < 40; tries++)
            {
                // (closer together before anything is left out)
                int high = tries == 0 ? Line : Line - 1, y = top;
                lines.Clear();
                of.Clear();
                for (int i = 0; i < text.Count; i++)
                {
                    string current = "";
                    foreach (string word in text[i].Split(' '))
                    {
                        string longer = current.Length > 0 ? current + " " + word : word;
                        Vector2Int room = across(y);
                        if (current.Length > 0 && PixelCanvas.Width(longer) > room.y - room.x)
                        {
                            lines.Add(new KeyValuePair<Vector2Int, string>(new Vector2Int(room.x, y), current));
                            of.Add(i);
                            y += high;
                            current = word;
                        }
                        else
                            current = longer;
                    }
                    if (current.Length == 0) continue;
                    lines.Add(new KeyValuePair<Vector2Int, string>(new Vector2Int(across(y).x, y), current));
                    of.Add(i);
                    y += high + (tries == 0 ? 3 : 1);
                }
                if (lines.Count == 0 || lines[lines.Count - 1].Key.y + PixelCanvas.Capital + 2 <= bottom) break;
                if (tries == 0) continue;
                int longest = -1;
                for (int i = 0; i < text.Count; i++)
                    if (text[i].LastIndexOf(". ") > 0 && (longest < 0 || text[i].Length > text[longest].Length)) longest = i;
                if (longest < 0) break;
                text[longest] = text[longest].Substring(0, text[longest].LastIndexOf(". ") + 1);
            }
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Key.y + PixelCanvas.Capital + 2 <= bottom) c.Inscribe(lines[i].Key.x, lines[i].Key.y, lines[i].Value, paragraphs[of[i]].Value);
        }

        public static void Rule(PixelCanvas c, int x, int y, int length, Color32 ink) { for (int i = 0; i < length; i++) c.Set(x + i, y, ink); }

        static readonly string[] inkArrow = { ".........#.....", "..........##...", "#..........###.", ".#############.", "...........###.", "..........##...", ".........#....." };
        public const int InkArrowWide = 14;

        // An arrow drawn with a pen
        public static void InkArrow(PixelCanvas c, int x, int y, bool left, Color32 ink)
        {
            for (int j = 0; j < inkArrow.Length; j++)
                for (int i = 0; i < InkArrowWide; i++)
                    if (inkArrow[j][i] == '#') c.Set(x + (left ? InkArrowWide - 1 - i : i), y + j, ink);
        }

        // A line under words, drawn in one go: thicker in its middle, curling up at both ends. As wide as that with the
        // curls, 6 high, its lowest at y + 2
        public static void Flourish(PixelCanvas c, int x, int y, int wide, Color32 ink)
        {
            int from = x + 2, length = wide - 4;
            for (int i = 0; i < length; i++)
            {
                int bend = Mathf.RoundToInt(Mathf.Sin(i / (float)length * Mathf.PI * 2f) * 0.9f);
                c.Set(from + i, y + bend, ink);
                if (i > length / 4 && i < length * 3 / 4) c.Set(from + i, y + bend + 1, ink);
            }
            c.Set(from - 1, y - 1, ink);
            c.Set(from - 2, y - 2, ink);
            c.Set(from - 1, y - 3, ink);
            c.Set(from + length, y + 1, ink);
            c.Set(from + length + 1, y, ink);
            c.Set(from + length, y - 1, ink);
        }

        public static void Frame(PixelCanvas c, RectInt r, Color32 ink)
        {
            Rule(c, r.xMin, r.yMin, r.width, ink);
            Rule(c, r.xMin, r.yMax - 1, r.width, ink);
            for (int y = r.yMin; y < r.yMax; y++) { c.Set(r.xMin, y, ink); c.Set(r.xMax - 1, y, ink); }
        }

        // ---- The altar's stones as cards ----

        public static void Bar(SpellMakerState s, PixelCanvas c, bool isElement, int i, int seed)
        {
            bool on = i == (isElement ? s.element : s.target), can = isElement ? s.elements[i] : s.targets[i];
            Card(c, seed, on, !can && !on);
            int[] depth = Depths(c.width, c.height, seed);
            int wide = isElement ? 14 : 22, high = Mathf.Min(14, c.height - 6), skip = (14 - high) / 2, y = (c.height - high) / 2;
            PixelCanvas.Source pictures = PixelCanvas.Load(SpellMakerState.ColourImg);
            var from = new RectInt((isElement ? 24 : 0) + 1, 16 * i + 1 + skip, wide, high);
            if (on) Painted(c, 4, y, pictures, from, depth, 4);
            else Tinted(c, 4, y, pictures, from, depth, 2, !can);
            string[] words = isElement ? new[] { SpellMakerState.ElementNames[i] } : SpellMakerState.TargetNames[i];
            int x = 4 + wide + (isElement ? 3 : 4), top = (c.height - 7 * words.Length + 2) / 2;
            for (int k = 0; k < words.Length; k++) c.Inscribe(x, top + 7 * k, k == 0 ? Said(words[k]) : words[k].ToLowerInvariant(), on ? Red : can ? Ink : Gone);
        }

        public static void Effect(SpellMakerState s, PixelCanvas c, int slot, int seed)
        {
            Card(c, seed);
            int[] depth = Depths(c.width, c.height, seed);
            if (!s.Filled(slot))
            {
                Draw(c, 5, 6, PixelCanvas.Load(SpellMakerState.MakerImg), new RectInt(245, 115, 26, c.height - 12), Red, depth, 3);
                c.Inscribe(37, (c.height - PixelCanvas.Capital) / 2, "Add an effect", Red);
                return;
            }
            int most = c.width - 14, rows = (c.height - 4) / 8;
            string[] title = PixelCanvas.Wrap(s.effects[slot], most, Mathf.Min(2, rows));
            List<string> does = s.Summary(slot, most, rows - title.Length);
            int used = title.Length + does.Count, y = (c.height - 8 * used + 3) / 2;
            foreach (string line in title) { c.Inscribe(7, y, line, Red); y += 8; }
            foreach (string line in does) { c.Inscribe(7, y, line.ToLowerInvariant(), Ink); y += 8; }
        }

        public static void Choice(PixelCanvas c, string text, bool on, bool centred, int seed)
        {
            Card(c, seed, on);
            Say(c, new RectInt(0, 0, c.width, c.height), text, on, centred);
        }

        // The same on a slip: a pack of icons, a number
        public static void SlipChoice(PixelCanvas c, RectInt r, string text, bool on, bool centred)
        {
            Slip(c, r, r.width + r.y, on);
            Say(c, r, text, on, centred);
        }

        // A letter to write the spell's name with
        public static void Key(PixelCanvas c, RectInt r, string sign, bool on)
        {
            Slip(c, r, r.width + sign[0], on);
            Centred(c, r.x + r.width / 2 + 1, r.y + (r.height - PixelCanvas.Capital) / 2, sign, on ? Red : Ink);
        }

        static void Say(PixelCanvas c, RectInt r, string text, bool on, bool centred)
        {
            text = PixelCanvas.Fit(Said(text), r.width - 9);
            int y = r.y + (r.height - PixelCanvas.Capital) / 2;
            if (centred) Centred(c, r.x + r.width / 2, y, text, on ? Red : Ink);
            else c.Inscribe(r.x + 7, y, text, on ? Red : Ink);
        }

        // An icon's key: parchment, gold leaf for the spell's; the icon covers its middle
        public static void IconKey(PixelCanvas c, RectInt r, bool on)
        {
            Slip(c, r, 3, on);
            if (!on) Frame(c, new RectInt(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Ink);
        }

        public static void Arrow(PixelCanvas c, RectInt r, bool left)
        {
            Slip(c, r, left ? 5 : 8);
            c.Arrow(r.x + (r.width - 4) / 2, r.y + r.height / 2, left, Ink);
        }

    }
}