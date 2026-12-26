using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // The meshes of the automap's console (AutomapConsole), in the player's metres: a slab of stone held by its short
    // sides like a Steam Deck, with a thumbstick at the top of each end, the light of the hologram in its middle, a row of
    // keys under that, and a leaf with the town's legend that slides out of its lower side; and the light and the globe's
    // glass over it. Flat shaded, textured with the menus' stone at their pixel size. No DFU or VR in here, so it can be
    // tried outside the game.
    //
    // The console's own space: the middle of its face at the origin, y up out of the face, x right, z towards its top.
    public static class ConsoleModel
    {
        public const float Width = 0.22f, Height = 0.108f, Thickness = 0.018f;
        const float Corner = 0.03f, Chamfer = 0.0035f;
        // The sticks: in from the short sides, up from the middle, where they turn (over the face) and their tops (over
        // that)
        public const float StickInset = 0.036f, StickUp = 0.02f, StickPivot = -0.002f, StickTop = 0.0135f;
        // The light: its middle, the ring that shines, how high over the face it lies
        public const float LightUp = 0.013f, RingInner = 0.0165f, RingOuter = 0.0265f, RingOver = 0.0012f;
        // The keys' row
        public const float KeysUp = -0.0335f, KeyHeight = 0.018f, KeyRise = 0.0046f;
        // Up, Down, the player in the middle, Exit: their widths, 3 mm apart
        public static readonly float[] KeyWidths = { 0.029f, 0.029f, 0.029f, 0.040f };
        const float KeyGap = 0.003f;
        // The town's legend: its leaf lies in the slab, this far under the face, until it slides out
        public const float LegendWidth = 0.098f, LegendHeight = 0.05f, LegendUnder = 0.005f, LegendThickness = 0.007f;
        // A stone pixel, as on the menus' tablets, and the stone picture's size
        const float StonePixel = 0.002f;
        const float TextureWidth = 512f, TextureHeight = 256f;

        // Where a stick is on the console
        public static Vector3 StickAt(bool right) { return new Vector3((Width / 2f - StickInset) * (right ? 1f : -1f), StickPivot, StickUp); }

        static float KeysWidth()
        {
            float width = -KeyGap;
            foreach (float w in KeyWidths) width += w + KeyGap;
            return width;
        }

        // The middle of a key's face as it stands
        public static Vector3 KeyAt(int key)
        {
            float x = -KeysWidth() / 2f;
            for (int i = 0; i < key; i++) x += KeyWidths[i] + KeyGap;
            return new Vector3(x + KeyWidths[key] / 2f, KeyRise, KeysUp);
        }

        class Builder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color> c = new List<Color>();
            readonly List<int> t = new List<int>();
            public Vector2 offset;
            // Moves what's added
            public Vector3 at;

            // A flat face from its corners in order round it (either way), facing `outward`. shine: how much of the ring's
            // light reaches each corner
            public void Face(Vector3 outward, Color tint, float[] shine, params Vector3[] corners)
            {
                Vector3 normal = Vector3.zero;
                for (int i = 2; i < corners.Length && normal.sqrMagnitude < 1e-19f; i++)
                    normal = Vector3.Cross(corners[i - 1] - corners[0], corners[i] - corners[0]);
                if (normal.sqrMagnitude < 1e-19f) return;
                bool flip = Vector3.Dot(normal, outward) < 0f;
                normal = (flip ? -normal : normal) / normal.magnitude;   // (Unity doesn't normalize ones this short)
                Vector3 a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
                int first = v.Count;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 p = corners[i] + at;
                    // The stone's picture laid on along the axis the face looks most
                    Vector2 on = a.y >= a.x && a.y >= a.z ? new Vector2(p.x, p.z) : a.x > a.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                    v.Add(p);
                    n.Add(normal);
                    uv.Add(new Vector2(on.x / (StonePixel * TextureWidth), on.y / (StonePixel * TextureHeight)) + offset);
                    c.Add(new Color(tint.r, tint.g, tint.b, shine != null ? shine[i] : 0f));
                }
                for (int i = 2; i < corners.Length; i++)
                {
                    t.Add(first);
                    t.Add(first + (flip ? i : i - 1));
                    t.Add(first + (flip ? i - 1 : i));
                }
            }

            public Mesh Finish(string name)
            {
                Mesh mesh = new Mesh { name = name };
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetColors(c);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // An outline (radius, height) turned round the y axis: listed from the middle of its top outwards and down to the
        // middle of its bottom. shine: how much of the ring's light reaches each point of it
        static void Lathe(Builder b, Vector2[] outline, float[] shine, int sides, Color tint)
        {
            for (int s = 0; s < sides; s++)
            {
                float from = (s - 0.5f) * Mathf.PI * 2f / sides, to = (s + 0.5f) * Mathf.PI * 2f / sides, middle = s * Mathf.PI * 2f / sides;
                Vector3 a = new Vector3(Mathf.Sin(from), 0f, Mathf.Cos(from)), c = new Vector3(Mathf.Sin(to), 0f, Mathf.Cos(to));
                Vector3 across = new Vector3(Mathf.Sin(middle), 0f, Mathf.Cos(middle));
                for (int i = 0; i + 1 < outline.Length; i++)
                {
                    Vector2 p = outline[i], q = outline[i + 1], along = q - p;
                    Vector3 outward = across * -along.y + Vector3.up * along.x;
                    float ps = shine != null ? shine[i] : 0f, qs = shine != null ? shine[i + 1] : 0f;
                    Vector3 pa = a * p.x + Vector3.up * p.y, pc = c * p.x + Vector3.up * p.y;
                    Vector3 qa = a * q.x + Vector3.up * q.y, qc = c * q.x + Vector3.up * q.y;
                    if (p.x < 1e-5f) b.Face(outward, tint, new[] { ps, qs, qs }, pa, qa, qc);
                    else if (q.x < 1e-5f) b.Face(outward, tint, new[] { ps, qs, ps }, pa, qa, pc);
                    else b.Face(outward, tint, new[] { ps, qs, qs, ps }, pa, qa, qc, pc);
                }
            }
        }

        const int Sides = 24;

        // The slab with what stands on it: the sticks' collars and the light's lens and rim
        public static Mesh Body()
        {
            var b = new Builder();
            Plate(b, Rounded(Width, Height, Corner, 5), 0f, Thickness, Chamfer, Color.white);
            for (int side = 0; side < 2; side++)
            {
                b.at = new Vector3(StickAt(side == 1).x, 0f, StickUp);
                Lathe(b, new[] { new Vector2(0f, 0.0004f), new Vector2(0.0122f, 0.0004f), new Vector2(0.0130f, 0.0028f), new Vector2(0.0162f, 0.0028f), new Vector2(0.0182f, -0.0002f) },
                    new[] { 0f, 0f, 0.05f, 0.05f, 0.02f }, 20, new Color(1.08f, 1.07f, 1.05f));
            }
            // The keys' bed, dark between them
            float w = KeysWidth() / 2f + KeyGap / 2f, h = KeyHeight / 2f + KeyGap / 2f;
            b.at = new Vector3(0f, 0.0003f, KeysUp);
            b.Face(Vector3.up, new Color(0.34f, 0.33f, 0.32f), null, new Vector3(-w, 0f, -h), new Vector3(-w, 0f, h), new Vector3(w, 0f, h), new Vector3(w, 0f, -h));
            b.at = new Vector3(0f, 0f, LightUp);
            // The lens in the ring, and the rim round it: they catch its light
            Lathe(b, new[] { new Vector2(0f, 0.0050f), new Vector2(0.0095f, 0.0036f), new Vector2(RingInner, 0.0002f) }, new[] { 0.35f, 0.5f, 0.9f }, Sides, Color.white);
            Lathe(b, new[] { new Vector2(RingOuter, 0.0002f), new Vector2(RingOuter + 0.0008f, 0.0030f), new Vector2(RingOuter + 0.0032f, 0.0030f), new Vector2(RingOuter + 0.0054f, -0.0002f) },
                new[] { 0.95f, 0.8f, 0.45f, 0.2f }, Sides, Color.white);
            // Its light on the face round it, fading out
            Lathe(b, new[] { new Vector2(RingOuter + 0.0050f, 0.0002f), new Vector2(0.0395f, 0.0002f) }, new[] { 0.16f, 0f }, Sides, Color.white);
            return b.Finish("DFUVR Console");
        }

        public static Mesh Ring()
        {
            var b = new Builder { at = new Vector3(0f, 0f, LightUp) };
            Lathe(b, new[] { new Vector2(RingInner - 0.0005f, RingOver), new Vector2(RingOuter + 0.0004f, RingOver) }, null, Sides, Color.white);
            return b.Finish("DFUVR Console Ring");
        }

        // A stick: its space is where it turns, StickPivot from the face; its top is dished like a thumbstick's
        public static Mesh Stick()
        {
            var b = new Builder { offset = new Vector2(0.31f, 0.17f) };
            Vector2[] outline =
            {
                new Vector2(0f, StickTop - 0.0004f), new Vector2(0.0060f, StickTop - 0.0001f), new Vector2(0.0088f, StickTop + 0.0014f), new Vector2(0.0107f, StickTop + 0.0008f),
                new Vector2(0.0114f, StickTop - 0.0013f), new Vector2(0.0106f, StickTop - 0.0032f), new Vector2(0.0056f, StickTop - 0.0050f), new Vector2(0.0050f, 0f),
            };
            Lathe(b, outline, null, 16, new Color(1.16f, 1.14f, 1.1f));
            return b.Finish("DFUVR Console Stick");
        }

        // The legend's leaf: its upper edge's middle at the origin, its face at y 0
        public static Mesh Legend()
        {
            var b = new Builder { offset = new Vector2(0.4f, 0.6f), at = new Vector3(0f, 0f, -LegendHeight / 2f) };
            Plate(b, Rounded(LegendWidth, LegendHeight, 0.006f, 2), 0f, LegendThickness, 0.0016f, Color.white);
            return b.Finish("DFUVR Console Legend");
        }

        // A small chamfered tile standing on y 0, for the legend's colours
        public static Mesh Tile(float size, float height)
        {
            var b = new Builder();
            Plate(b, Rounded(size, size, 0.0014f, 1), height, height, Mathf.Min(0.0008f, height * 0.45f), Color.white);
            return b.Finish("DFUVR Console Tile");
        }

        // Writing or a sign standing on y 0: a block for each pixel that's on (rows from the lowest up), its middle at
        // the origin. Its colours go from light at the top to dark, its sides darker, like the menus' raised writing
        public static Mesh Writing(bool[] on, int w, int h, float pixel, float height)
        {
            var b = new Builder();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!on[y * w + x]) continue;
                    float x0 = (x - w / 2f) * pixel, z0 = (y - h / 2f) * pixel, x1 = x0 + pixel, z1 = z0 + pixel;
                    Color top = Color.Lerp(new Color(0.93f, 0.78f, 0.30f), new Color(1f, 0.96f, 0.52f), h > 1 ? (float)y / (h - 1) : 1f), side = new Color(top.r * 0.52f, top.g * 0.46f, top.b * 0.42f);
                    b.Face(Vector3.up, top, null, new Vector3(x0, height, z0), new Vector3(x0, height, z1), new Vector3(x1, height, z1), new Vector3(x1, height, z0));
                    if (x == 0 || !on[y * w + x - 1]) Wall(b, Vector3.left, side, new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), height);
                    if (x == w - 1 || !on[y * w + x + 1]) Wall(b, Vector3.right, side, new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), height);
                    if (y == 0 || !on[(y - 1) * w + x]) Wall(b, Vector3.back, side, new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), height);
                    if (y == h - 1 || !on[(y + 1) * w + x]) Wall(b, Vector3.forward, side * 1.25f, new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), height);
                }
            return b.Finish("DFUVR Console Writing");
        }

        static void Wall(Builder b, Vector3 outward, Color tint, Vector3 p, Vector3 q, float height)
        {
            b.Face(outward, tint, null, p, p + Vector3.up * height, q + Vector3.up * height, q);
        }

        // A rectangle with round corners, going round it (x and z)
        static Vector2[] Rounded(float width, float height, float corner, int steps)
        {
            var p = new List<Vector2>();
            for (int c = 0; c < 4; c++)
            {
                Vector2 middle = new Vector2((width / 2f - corner) * (c == 0 || c == 3 ? 1f : -1f), (height / 2f - corner) * (c < 2 ? 1f : -1f));
                for (int i = 0; i <= steps; i++)
                {
                    float a = (c + (float)i / steps) * Mathf.PI / 2f;
                    p.Add(middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * corner);
                }
            }
            return p.ToArray();
        }

        // The same outline moved in by `by`
        static Vector2[] Inset(Vector2[] outline, float by)
        {
            var p = new Vector2[outline.Length];
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = (outline[i] - outline[(i + p.Length - 1) % p.Length]).normalized, c = (outline[(i + 1) % p.Length] - outline[i]).normalized;
                Vector2 na = new Vector2(-a.y, a.x), nc = new Vector2(-c.y, c.x);
                p[i] = outline[i] + (na + nc) / Mathf.Max(0.3f, 1f + Vector2.Dot(na, nc)) * by;
            }
            return p;
        }

        // A flat stone of a convex outline, its face at `top`, chamfered round both faces
        static void Plate(Builder b, Vector2[] outline, float top, float thickness, float chamfer, Color tint)
        {
            Vector2[] inner = Inset(outline, chamfer);
            Vector2[][] loops = { inner, outline, outline, inner };
            float[] heights = { top, top - chamfer, top - thickness + chamfer, top - thickness };
            b.Face(Vector3.up, tint, null, At(loops[0], heights[0]));
            b.Face(Vector3.down, tint, null, At(loops[3], heights[3]));
            for (int l = 0; l < 3; l++)
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    Vector2 along = outline[j] - outline[i];
                    Vector3 outward = new Vector3(along.y, 0f, -along.x).normalized + Vector3.up * (l == 0 ? 1f : l == 2 ? -1f : 0f);
                    // Its light edge, like the menus' keys
                    b.Face(outward, l == 0 ? tint * 1.12f : tint, null, At(loops[l][i], heights[l]), At(loops[l][j], heights[l]), At(loops[l + 1][j], heights[l + 1]), At(loops[l + 1][i], heights[l + 1]));
                }
        }

        static Vector3 At(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        static Vector3[] At(Vector2[] outline, float y)
        {
            var p = new Vector3[outline.Length];
            for (int i = 0; i < p.Length; i++) p[i] = At(outline[i], y);
            return p;
        }

        public const float KeyDepth = 0.011f, KeyChamfer = 0.0020f;

        // A key: a chamfered block, its face at z 0 towards -z (the player), its middle at x and y 0
        public static Mesh Key(float width, float height, Color tint, int number)
        {
            var b = new Builder { offset = new Vector2(0.13f * number, 0.29f * number) };
            float w = width / 2f, h = height / 2f, c = KeyChamfer;
            Vector3[][] loops =
            {
                Loop(w - c, h - c, 0f), Loop(w, h, c), Loop(w, h, KeyDepth - c), Loop(w - c, h - c, KeyDepth),
            };
            Vector3 middle = new Vector3(0f, 0f, KeyDepth / 2f);
            b.Face(Vector3.back, tint, null, loops[0]);
            b.Face(Vector3.forward, tint, null, loops[3]);
            for (int l = 0; l < 3; l++)
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    Vector3 p = loops[l][i], q = loops[l][j], r = loops[l + 1][j], s = loops[l + 1][i];
                    Vector3 outward = (p + q + r + s) / 4f - middle;
                    // Its light edge, like the menus' keys
                    b.Face(outward, l == 0 ? tint * 1.12f : tint, null, p, q, r, s);
                }
            return b.Finish("DFUVR Console Key");
        }

        static Vector3[] Loop(float w, float h, float z)
        {
            return new[] { new Vector3(-w, -h, z), new Vector3(-w, h, z), new Vector3(w, h, z), new Vector3(w, -h, z) };
        }

        // ---- The light ----

        // The cone of light from the console's ring to the globe: made anew as they move (Reach). Its uv x runs
        // round it, its colours' alpha fades it upwards
        const int LightSides = 72;
        static readonly float[] lightHeights = { 0f, 0.4f, 1f }, lightAlpha = { 1f, 0.42f, 0.13f };

        public class Light
        {
            public readonly Mesh mesh = new Mesh { name = "DFUVR Console Light" };
            readonly Vector3[] vertices = new Vector3[(LightSides + 1) * 3], normals = new Vector3[(LightSides + 1) * 3];

            public Light()
            {
                var uv = new Vector2[vertices.Length];
                var colors = new Color[vertices.Length];
                var triangles = new List<int>();
                for (int i = 0; i <= LightSides; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        int at = i * 3 + k;
                        uv[at] = new Vector2((float)i / LightSides, lightHeights[k]);
                        colors[at] = new Color(1f, 1f, 1f, lightAlpha[k]);
                        if (i < LightSides && k < 2) triangles.AddRange(new[] { at, at + 1, at + 4, at, at + 4, at + 3 });
                    }
                mesh.MarkDynamic();
                mesh.vertices = vertices;
                mesh.uv = uv;
                mesh.colors = colors;
                mesh.SetTriangles(triangles, 0);
            }

            // source: the ring's middle in the hologram's space, x and z the ring's own sides there (as long as its radius);
            // top, topX and topZ the same of the circle it reaches up to
            public void Reach(Vector3 source, Vector3 x, Vector3 z, Vector3 top, Vector3 topX, Vector3 topZ)
            {
                // Up to a point its sides go the way the ring's do (without a way they'd face, the shader draws them black)
                bool point = topX.magnitude < 0.001f;
                Vector3 alongX = (point ? x : topX).normalized, alongZ = (point ? z : topZ).normalized;
                for (int i = 0; i <= LightSides; i++)
                {
                    float angle = i * Mathf.PI * 2f / LightSides, sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                    Vector3 low = source + x * sin + z * cos, high = top + topX * sin + topZ * cos;
                    Vector3 round = alongX * cos - alongZ * sin;
                    Vector3 normal = Vector3.Cross(high - low, round).normalized;
                    for (int k = 0; k < 3; k++)
                    {
                        vertices[i * 3 + k] = Vector3.Lerp(low, high, lightHeights[k]);
                        normals[i * 3 + k] = normal;
                    }
                }
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.RecalculateBounds();
            }
        }

        // A ball of radius 1 for the globe's glass (DFUVR/HologramShell)
        public static Mesh Ball()
        {
            const int Rows = 32, Around = 64;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int r = 0; r <= Rows; r++)
                for (int a = 0; a <= Around; a++)
                {
                    float down = r * Mathf.PI / Rows, round = a * Mathf.PI * 2f / Around;
                    v.Add(new Vector3(Mathf.Sin(down) * Mathf.Sin(round), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Cos(round)));
                    if (r == Rows || a == Around) continue;
                    int i = r * (Around + 1) + a, below = i + Around + 1;
                    if (r > 0) t.AddRange(new[] { i, below + 1, i + 1 });
                    if (r < Rows - 1) t.AddRange(new[] { i, below, below + 1 });
                }
            Mesh mesh = new Mesh { name = "DFUVR Globe" };
            mesh.SetVertices(v);
            mesh.SetNormals(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // The bright edge of the map's level in the globe: a thin flat ring of radius 1 (its width is `half` each way, for a
        // level of that radius in metres)
        public static Mesh Rim(float radius, float half)
        {
            const int RimSides = 96;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int i = 0; i <= RimSides; i++)
            {
                float angle = i * Mathf.PI * 2f / RimSides;
                Vector3 across = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                v.Add(across * (radius - half) / radius);
                v.Add(across * (radius + half) / radius);
                for (int k = 0; k < 2; k++) { n.Add(Vector3.up); uv.Add(new Vector2((float)i / RimSides, k)); c.Add(Color.white); }
                if (i < RimSides) t.AddRange(new[] { i * 2, i * 2 + 1, i * 2 + 3, i * 2, i * 2 + 3, i * 2 + 2 });
            }
            Mesh mesh = new Mesh { name = "DFUVR Hologram Rim" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
