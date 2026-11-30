using System;
using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;

namespace DFUVR
{
    // Shield pictures for the voxel shields (SpriteWeapon.CreateShield), as palette indices (top-down rows).
    //
    // Daggerfall draws its shields on the paper doll at an angle: the round shield is a tilted ellipse, the
    // kite shield leans and the tower shield is slanted, with its edge showing down the left. Straighten
    // remaps a picture into a symmetric outline per type, row by row, so its face pattern follows. Back
    // makes the side the player sees: the front's rim with wooden planks inside. Straps are the leather
    // the forearm goes through. The generated wood and leather avoid DFU's dyed indices (0x70-0x7F), so
    // dyeing a shield only recolours its metal.
    public static class ShieldArt
    {
        const int DyeStart = 0x70, DyeEnd = 0x7F;

        public static string DefaultShape(int template)
        {
            switch ((Armor)template)
            {
                case Armor.Buckler: return "buckler";
                case Armor.Kite_Shield: return "kite";
                case Armor.Tower_Shield: return "tower";
                default: return "round";
            }
        }

        // Columns cut from the left of each row of the game's picture: the tower shield's edge seen side-on
        public static int DefaultTrim(int template)
        {
            return (Armor)template == Armor.Tower_Shield ? 7 : 0;
        }

        // Where the face's middle is in the game's picture, as a fraction of each row from its left edge, when
        // its left part is mirrored to make the whole face (-1: not mirrored). The kite picture is turned, its
        // ridge two thirds of the way across, so its broad left side is used.
        public static float DefaultMirrorAt(int template)
        {
            switch ((Armor)template)
            {
                case Armor.Kite_Shield: return 0.67f;
                case Armor.Buckler: return 0.47f;   // its boss, slightly left of the middle
                default: return -1f;
            }
        }

        // How far the shield wraps around the arm, in degrees across its width (0 = flat)
        public static float DefaultCurve(int template)
        {
            switch ((Armor)template)
            {
                case Armor.Tower_Shield: return 100f;
                case Armor.Kite_Shield: return 45f;
                default: return 0f;
            }
        }

        // Width over height of each outline
        static float Aspect(string shape)
        {
            switch (shape)
            {
                case "buckler": return 1f;
                case "kite": return 0.8f;
                case "tower": return 0.52f;
                default: return 1f;
            }
        }

        // The round shield's disc, as a fraction of the picture's half size (its spikes reach the edge)
        const float DiscRadius = 0.72f;

        // Whether a point is inside the outline: xn from -1 (left edge) to 1 (right edge), v from 0 (top) to 1 (bottom)
        static bool Inside(string shape, float xn, float v)
        {
            float ax = Mathf.Abs(xn), yn = 2f * v - 1f, ay = Mathf.Abs(yn);
            switch (shape)
            {
                case "buckler":
                    return ax <= CoreHalf(shape, v);
                case "round":
                    {
                        // A disc with four spikes, up, down, left and right
                        if (xn * xn + yn * yn <= DiscRadius * DiscRadius)
                            return true;
                        float along = Mathf.Max(ax, ay), across = ax >= ay ? ay : ax;
                        const float baseAt = DiscRadius * 0.85f, baseHalf = 0.2f;
                        return along >= baseAt && along <= 1f && across <= baseHalf * (1f - along) / (1f - baseAt);
                    }
                case "kite":
                    {
                        // The top dips in between a horn at each corner; outside the horns the edge runs down and
                        // out to a wing tip at each shoulder, then the wing's underside steps back in to the body
                        const float horn = 0.71f, dip = 0.09f, wingTip = 0.18f, notch = 0.28f;
                        float topEdge = ax <= horn
                            ? dip * (1f - (ax / horn) * (ax / horn))
                            : wingTip * (ax - horn) / (1f - horn);
                        float side;
                        if (v < wingTip)
                            side = 1f;
                        else if (v < notch)
                            side = Mathf.Lerp(1f, CoreHalf(shape, notch), (v - wingTip) / (notch - wingTip));
                        else
                            side = CoreHalf(shape, v);
                        return v >= topEdge && ax <= side;
                    }
                default:
                    return ax <= CoreHalf(shape, v);
            }
        }

        // Half width of the shield's face at height v, as a fraction of the outline's half width; the face
        // picture is stretched across it. Spikes and horns outside it repeat the face's edge.
        static float CoreHalf(string shape, float v)
        {
            float yn = 2f * v - 1f;
            switch (shape)
            {
                case "buckler":
                    {
                        // Wide across a flattish top with round corners, the sides narrowing a little to a flat bottom
                        const float cap = 0.3f, foot = 0.05f;
                        if (v < cap)
                        {
                            float c = (cap - v) / cap;
                            return 0.55f + 0.45f * Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                        }
                        float half = Mathf.Lerp(1f, 0.78f, (v - cap) / (1f - cap));
                        if (v > 1f - foot)
                        {
                            float c = (v - (1f - foot)) / foot;
                            half *= 0.9f + 0.1f * Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                        }
                        return half;
                    }
                case "round":
                    return Mathf.Sqrt(Mathf.Max(0f, DiscRadius * DiscRadius - yn * yn));
                case "kite":
                    {
                        // The body (the wings and horns outside it repeat the face's edge): narrow under the wings,
                        // a belly widening towards the bottom, then curving in to the point
                        if (v < 0.28f)
                            return 0.72f;
                        if (v < 0.62f)
                            return Mathf.Lerp(0.72f, 0.92f, Mathf.SmoothStep(0f, 1f, (v - 0.28f) / 0.34f));
                        float s = (v - 0.62f) / 0.38f;
                        return 0.92f * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(s * Mathf.PI * 0.5f)), 0.75f);
                    }
                case "tower":
                    {
                        // A long teardrop: a fully rounded top tapering to a narrow rounded bottom
                        const float cap = 0.26f, foot = 0.06f;
                        if (v < cap)
                        {
                            float c = (cap - v) / cap;
                            return Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                        }
                        float t = (v - cap) / (1f - cap);
                        float half = 1f - 0.72f * Mathf.Pow(t, 1.5f);
                        if (v > 1f - foot)
                        {
                            float c = (v - (1f - foot)) / foot;
                            half *= Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                        }
                        return half;
                    }
                default:
                    return Mathf.Sqrt(Mathf.Max(0f, 1f - yn * yn));
            }
        }

        // The rows (fractions of the height) the face picture fills: the round shield's disc leaves room for its spikes
        static void CoreRows(string shape, out float top, out float bottom)
        {
            top = 0f;
            bottom = 1f;
            if (shape == "round")
            {
                top = (1f - DiscRadius) * 0.5f;
                bottom = 1f - top;
            }
        }

        public static bool Opaque(DFBitmap bitmap, int x, int y)
        {
            return x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height && bitmap.Data[y * bitmap.Width + x] != 0;
        }

        // Rows from the first to the last with any opaque pixel (top-down), -1 when empty
        public static void OpaqueRows(DFBitmap bitmap, out int top, out int bottom)
        {
            top = bottom = -1;
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++)
                    if (bitmap.Data[y * bitmap.Width + x] != 0)
                    {
                        if (top < 0) top = y;
                        bottom = y;
                        break;
                    }
        }

        // Remaps the picture into the shape's outline: every output row samples the source row at the same
        // height, stretched from that row's left edge to its right edge (smoothed over a few rows, so a strap
        // or hand sticking out doesn't bend the face). trim cuts columns off the left of each source row.
        public static DFBitmap Straighten(DFBitmap source, string shape, int trim, float mirrorAt = -1f)
        {
            // The kite's wings are separate bits at the top of its picture, so it takes each row's whole extent
            bool wholeRow = shape == "kite";
            int w = source.Width, h = source.Height;
            int[] left = new int[h], right = new int[h];
            int top = -1, bottom = -1;
            for (int y = 0; y < h; y++)
            {
                // The longest run of opaque pixels in the row (the shield, not a stray bit beside it)
                int bestStart = -1, bestLength = 0, start = -1;
                for (int x = 0; x <= w; x++)
                {
                    bool solid = x < w && source.Data[y * w + x] != 0;
                    if (solid && start < 0) start = x;
                    if (!solid && start >= 0)
                    {
                        if (x - start > bestLength) { bestLength = x - start; bestStart = start; }
                        start = -1;
                    }
                }
                left[y] = right[y] = -1;
                if (bestStart < 0)
                    continue;
                int l = bestStart + trim, r = bestStart + bestLength - 1;
                if (wholeRow)
                {
                    int first = 0, last = w - 1;
                    while (source.Data[y * w + first] == 0) first++;
                    while (source.Data[y * w + last] == 0) last--;
                    l = first + trim;
                    r = last;
                }
                if (r < l)
                    continue;
                left[y] = l;
                right[y] = r;
                if (top < 0) top = y;
                bottom = y;
            }
            if (top < 0)
                return source;
            left = Median(left, 3);
            right = Median(right, 3);

            int height = bottom - top + 1;
            int width = Mathf.Max(1, Mathf.RoundToInt(height * Aspect(shape)));
            DFBitmap result = new DFBitmap(width, height) { Palette = source.Palette };
            float coreTop, coreBottom;
            CoreRows(shape, out coreTop, out coreBottom);
            for (int row = 0; row < height; row++)
            {
                float v = (row + 0.5f) / height;
                // This row's columns inside the outline, and their extent (the kite's top row has two wings)
                bool[] inside = new bool[width];
                int first = -1, last = -1;
                for (int x = 0; x < width; x++)
                {
                    inside[x] = Inside(shape, (x + 0.5f) / width * 2f - 1f, v);
                    if (inside[x]) { if (first < 0) first = x; last = x; }
                }
                if (first < 0)
                    continue;
                float sv = Mathf.Clamp01((v - coreTop) / (coreBottom - coreTop));
                int sy = NearestRow(left, top + Mathf.Min(height - 1, (int)(sv * height)));
                if (sy < 0)
                    continue;
                int l = left[sy], span = right[sy] - l + 1;
                // The face is stretched across the core's width (or the whole row where there's no core, the tips of spikes)
                float half = CoreHalf(shape, v) * width * 0.5f;
                float from = half >= 0.5f ? width * 0.5f - half : first, across = half >= 0.5f ? 2f * half : last - first + 1;
                for (int x = first; x <= last; x++)
                {
                    if (!inside[x])
                        continue;
                    float u = Mathf.Clamp((x + 0.5f - from) / across, 0f, 0.999f);
                    // Mirrored: both halves come from the source's left part, up to its middle
                    if (mirrorAt > 0f)
                        u = Mathf.Min(0.999f, (u < 0.5f ? u : 1f - u) * 2f * mirrorAt);
                    int sx = l + Mathf.Min(span - 1, (int)(u * span));
                    result.Data[row * width + x] = FilledIndex(source, sx, sy, l, l + span - 1);
                }
            }
            return result;
        }

        // A pixel's index, or the nearest opaque one in the same row span when it's a hole
        static byte FilledIndex(DFBitmap bitmap, int x, int y, int l, int r)
        {
            int w = bitmap.Width;
            for (int d = 0; d <= r - l; d++)
            {
                if (x - d >= l && bitmap.Data[y * w + x - d] != 0) return bitmap.Data[y * w + x - d];
                if (x + d <= r && bitmap.Data[y * w + x + d] != 0) return bitmap.Data[y * w + x + d];
            }
            return 0;
        }

        static int NearestRow(int[] left, int y)
        {
            for (int d = 0; d < left.Length; d++)
            {
                if (y - d >= 0 && left[y - d] >= 0) return y - d;
                if (y + d < left.Length && left[y + d] >= 0) return y + d;
            }
            return -1;
        }

        // Median over rows within the radius, of rows that have a value (-1 = none)
        static int[] Median(int[] values, int radius)
        {
            int[] result = (int[])values.Clone();
            var window = new List<int>();
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] < 0)
                    continue;
                window.Clear();
                for (int j = Mathf.Max(0, i - radius); j <= Mathf.Min(values.Length - 1, i + radius); j++)
                    if (values[j] >= 0)
                        window.Add(values[j]);
                window.Sort();
                result[i] = window[window.Count / 2];
            }
            return result;
        }

        // Copies one half over the other: "left" makes the right half a mirror of the left
        public static void Mirror(DFBitmap bitmap, string side)
        {
            if (side != "left" && side != "right")
                return;
            int w = bitmap.Width;
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < w / 2; x++)
                {
                    int a = y * w + x, b = y * w + (w - 1 - x);
                    if (side == "left") bitmap.Data[b] = bitmap.Data[a];
                    else bitmap.Data[a] = bitmap.Data[b];
                }
        }

        // The back: the front's rim (metal edge) around wooden planks running top to bottom.
        // scale is metres per pixel.
        public static DFBitmap Back(DFBitmap front, float scale)
        {
            int w = front.Width, h = front.Height;
            DFPalette palette = front.Palette;
            int[] distance = EdgeDistance(front);
            int rim = Mathf.Max(1, Mathf.RoundToInt(0.015f / scale));
            int plank = Mathf.Max(3, Mathf.RoundToInt(0.09f / scale));
            byte[] wood =
            {
                Nearest(palette, new Color32(118, 84, 52, 255)),
                Nearest(palette, new Color32(104, 72, 44, 255)),
                Nearest(palette, new Color32(128, 94, 60, 255)),
            };
            byte seam = Nearest(palette, new Color32(62, 42, 26, 255));
            byte grain = Nearest(palette, new Color32(88, 60, 36, 255));

            DFBitmap back = new DFBitmap(w, h) { Palette = palette };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (front.Data[i] == 0)
                        continue;
                    int d = distance[i];
                    byte index;
                    if (d <= rim)
                        index = front.Data[i];               // the rim, as on the front
                    else if (d == rim + 1 || x % plank == 0)
                        index = seam;                        // the rim's shadow and the gaps between planks
                    else
                    {
                        int p = x / plank;
                        index = Hash(p * 31 + y / 3, p) % 9 == 0 ? grain : wood[p % wood.Length];
                    }
                    back.Data[i] = index;
                }
            return back;
        }

        // Leather on the back: a handle across the middle for a buckler, otherwise a hand strap at the grip
        // and an arm strap towards the elbow (the picture's +x, see SpriteWeapon.CreateShield). Same size as
        // the front; empty pixels are 0. grip is top-down, continuous pixel coordinates.
        public static DFBitmap Straps(DFBitmap front, Vector2 grip, float scale, bool buckler)
        {
            int w = front.Width, h = front.Height;
            DFBitmap straps = new DFBitmap(w, h) { Palette = front.Palette };
            byte leather = Nearest(front.Palette, new Color32(70, 46, 28, 255));
            float halfWidth = 0.015f / scale;
            var bands = new List<Rect>();
            if (buckler)
                bands.Add(Rect.MinMaxRect(grip.x - 0.06f / scale, grip.y - halfWidth, grip.x + 0.06f / scale, grip.y + halfWidth));
            else
            {
                float halfLength = 0.07f / scale, elbow = grip.x + 0.22f / scale;
                bands.Add(Rect.MinMaxRect(grip.x - halfWidth, grip.y - halfLength, grip.x + halfWidth, grip.y + halfLength));
                bands.Add(Rect.MinMaxRect(elbow - halfWidth, grip.y - halfLength, elbow + halfWidth, grip.y + halfLength));
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (front.Data[y * w + x] == 0)
                        continue;
                    Vector2 centre = new Vector2(x + 0.5f, y + 0.5f);
                    foreach (Rect band in bands)
                        if (band.Contains(centre))
                            straps.Data[y * w + x] = leather;
                }
            return straps;
        }

        // Steps from each opaque pixel to the nearest transparent one or the picture's edge (4-neighbour)
        static int[] EdgeDistance(DFBitmap bitmap)
        {
            int w = bitmap.Width, h = bitmap.Height;
            int[] distance = new int[w * h];
            var queue = new Queue<int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    bool edge = bitmap.Data[i] != 0 && (!Opaque(bitmap, x - 1, y) || !Opaque(bitmap, x + 1, y) || !Opaque(bitmap, x, y - 1) || !Opaque(bitmap, x, y + 1));
                    distance[i] = bitmap.Data[i] == 0 ? 0 : edge ? 1 : int.MaxValue;
                    if (edge)
                        queue.Enqueue(i);
                }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                int[] next = { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 };
                foreach (int n in next)
                    if (n >= 0 && distance[n] == int.MaxValue)
                    {
                        distance[n] = distance[i] + 1;
                        queue.Enqueue(n);
                    }
            }
            return distance;
        }

        // The closest palette colour outside the dyed range (and not the transparent or 255 entries)
        static byte Nearest(DFPalette palette, Color32 c)
        {
            int best = int.MaxValue;
            byte index = 1;
            for (int i = 1; i < 255; i++)
            {
                if (i >= DyeStart && i <= DyeEnd)
                    continue;
                int dr = palette.GetRed(i) - c.r, dg = palette.GetGreen(i) - c.g, db = palette.GetBlue(i) - c.b;
                int d = dr * dr + dg * dg + db * db;
                if (d < best) { best = d; index = (byte)i; }
            }
            return index;
        }

        static int Hash(int a, int b)
        {
            unchecked
            {
                int x = a * 73856093 ^ b * 19349663;
                x ^= x >> 13;
                x *= 0x5bd1e995;
                return (x ^ (x >> 15)) & 0x7fffffff;
            }
        }
    }
}
