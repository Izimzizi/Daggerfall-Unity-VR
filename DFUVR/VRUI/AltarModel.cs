using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // The meshes of the spell maker's altar (SpellAltar), in the player's metres: stones with a picture painted at
    // Daggerfall's pixels on their face (PixelCanvas), their raised writing, the bowl its light comes from, the orb over it
    // and its light. A stone's own space is the console keys' (ConsoleModel.Key): its face at z 0 looking towards -z, its
    // middle at x and y 0. Drawn with DFUVR/ConsoleStone and DFUVR/HologramBeam.
    static class AltarModel
    {
        class Maker
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color> c = new List<Color>();
            readonly List<int> t = new List<int>();

            public void Triangle(Vector3 outward, Color colour, Vector3 p, Vector3 q, Vector3 r, Vector2 up, Vector2 uq, Vector2 ur)
            {
                Vector3 normal = Vector3.Cross(q - p, r - p);
                if (normal.sqrMagnitude < 1e-19f) return;
                bool flip = Vector3.Dot(normal, outward) < 0f;
                normal = (flip ? -normal : normal) / normal.magnitude;
                int first = v.Count;
                v.Add(p); v.Add(q); v.Add(r);
                uv.Add(up); uv.Add(uq); uv.Add(ur);
                for (int i = 0; i < 3; i++) { n.Add(normal); c.Add(colour); }
                t.Add(first);
                t.Add(first + (flip ? 2 : 1));
                t.Add(first + (flip ? 1 : 2));
            }

            // Corners in order round it
            public void Quad(Vector3 outward, Color colour, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector2 ua, Vector2 ub, Vector2 ud, Vector2 ue)
            {
                Triangle(outward, colour, a, b, d, ua, ub, ud);
                Triangle(outward, colour, a, d, e, ua, ud, ue);
            }

            public void Quad(Vector3 outward, Color colour, Vector3 a, Vector3 b, Vector3 d, Vector3 e) { Quad(outward, colour, a, b, d, e, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero); }

            public Mesh Finish(string name)
            {
                Mesh mesh = new Mesh { name = name };
                if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetColors(c);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // A stone key with its picture on it: the pixels round the picture's edge, its painted bevel, lie on its chamfer
        public static Mesh Key(int w, int h, float pixel, float depth)
        {
            var m = new Maker();
            float cut = 0.8f * pixel;
            Vector2Int[] corners = { new Vector2Int(0, 0), new Vector2Int(w, 0), new Vector2Int(w, h), new Vector2Int(0, h) };
            Vector3[] outward = { Vector3.up, Vector3.right, Vector3.down, Vector3.left };
            var face = new Vector3[4];
            var near = new Vector3[4];
            var faceUv = new Vector2[4];
            var edgeUv = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                float x = corners[i].x, y = corners[i].y, ix = x + (x > 0f ? -1f : 1f), iy = y + (y > 0f ? -1f : 1f);
                face[i] = new Vector3((ix - w / 2f) * pixel, (h / 2f - iy) * pixel, 0f);
                near[i] = new Vector3((x - w / 2f) * pixel, (h / 2f - y) * pixel, cut);
                faceUv[i] = new Vector2(ix / w, 1f - iy / h);
                edgeUv[i] = new Vector2(x / w, 1f - y / h);
            }
            Color side = new Color(0.72f, 0.72f, 0.72f, 0.4f);
            Vector3 back = Vector3.forward * (depth - cut);
            m.Quad(Vector3.back, Color.white, face[0], face[1], face[2], face[3], faceUv[0], faceUv[1], faceUv[2], faceUv[3]);
            for (int i = 0; i < 4; i++)
            {
                int k = (i + 1) % 4;
                m.Quad(outward[i] + Vector3.back, Color.white, face[i], face[k], near[k], near[i], faceUv[i], faceUv[k], edgeUv[k], edgeUv[i]);
                Vector2 a = Vector2.Lerp(faceUv[i], edgeUv[i], 0.5f), b = Vector2.Lerp(faceUv[k], edgeUv[k], 0.5f);
                m.Quad(outward[i], side, near[i], near[k], near[k] + back, near[i] + back, a, b, b, a);
            }
            return m.Finish("DFUVR Altar Key");
        }

        // A canvas's writing standing on the face, a block for each of its pixels in its own colour, darker at the sides
        public static Mesh Letters(PixelCanvas canvas, float pixel, float height)
        {
            var m = new Maker();
            int w = canvas.width, h = canvas.height;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!canvas.IsText(x, y)) continue;
                    const float back = 0f;
                    float front = back - height, x0 = (x - w / 2f) * pixel, x1 = x0 + pixel, y0 = (h / 2f - y) * pixel, y1 = y0 - pixel;
                    Color top = canvas.original[x + (h - 1 - y) * w];
                    top.a = 0.35f;
                    Color side = new Color(top.r * 0.55f, top.g * 0.5f, top.b * 0.5f, 0.1f);
                    m.Quad(Vector3.back, top, new Vector3(x0, y0, front), new Vector3(x1, y0, front), new Vector3(x1, y1, front), new Vector3(x0, y1, front));
                    if (!canvas.IsText(x - 1, y)) m.Quad(Vector3.left, side, new Vector3(x0, y0, front), new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front));
                    if (!canvas.IsText(x + 1, y)) m.Quad(Vector3.right, side, new Vector3(x1, y0, front), new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front));
                    if (!canvas.IsText(x, y - 1)) m.Quad(Vector3.up, side, new Vector3(x0, y0, front), new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front));
                    if (!canvas.IsText(x, y + 1)) m.Quad(Vector3.down, side, new Vector3(x0, y1, front), new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front));
                }
            return m.Finish("DFUVR Altar Writing");
        }

        // A flat picture facing -z
        public static Mesh Picture(float size)
        {
            var m = new Maker();
            float r = size / 2f;
            m.Quad(Vector3.back, Color.white, new Vector3(-r, r, 0f), new Vector3(r, r, 0f), new Vector3(r, -r, 0f), new Vector3(-r, -r, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f));
            return m.Finish("DFUVR Altar Picture");
        }

        static Vector2 Slab(float x, float y) { return new Vector2(x / (0.0016f * StoneBlock.TextureWidth), y / (0.0016f * StoneBlock.TextureHeight)); }

        // Something round standing on the face, from its outline (radius, how far out of the face; from the middle outwards).
        // shine: how much of the light reaches each point
        public static Mesh Round(int sides, Vector2[] outline, float[] shine)
        {
            var m = new Maker();
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides, b = (s + 1) * Mathf.PI * 2f / sides;
                Vector3 p = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f), q = new Vector3(Mathf.Sin(b), Mathf.Cos(b), 0f);
                for (int i = 0; i + 1 < outline.Length; i++)
                {
                    Vector2 o = outline[i], e = outline[i + 1], along = e - o;
                    Vector3 outward = (p + q).normalized * -along.y + Vector3.back * along.x;
                    Color c = new Color(1f, 1f, 1f, (shine[i] + shine[i + 1]) / 2f);
                    Vector3 po = p * o.x + Vector3.back * o.y, qo = q * o.x + Vector3.back * o.y, pe = p * e.x + Vector3.back * e.y, qe = q * e.x + Vector3.back * e.y;
                    m.Quad(outward, c, po, qo, qe, pe, Slab(po.x, po.y), Slab(qo.x, qo.y), Slab(qe.x, qe.y), Slab(pe.x, pe.y));
                }
            }
            return m.Finish("DFUVR Altar Bowl");
        }

        // A dial's ring, round a face of radius `inner`: teeth to get hold of, high and low out of the face, the first one,
        // at the top, gold
        public static Mesh Ring(float inner, float outer, float high, float low, float back, int teeth)
        {
            var m = new Maker();
            System.Func<float, Vector3> way = a => new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            for (int s = 0; s < teeth * 2; s++)
            {
                bool tooth = s % 2 == 0;
                float a = (s - 0.5f) * Mathf.PI / teeth, b = (s + 0.5f) * Mathf.PI / teeth, o = tooth ? outer : outer - 0.0028f;
                Vector3 p = way(a), q = way(b), mid = way((a + b) / 2f), z = Vector3.back * (tooth ? high : low), down = Vector3.forward * back, floor = Vector3.back * low;
                Color c = s == 0 ? new Color(2.1f, 1.8f, 0.35f, 0.2f) : tooth ? new Color(1.3f, 1.3f, 1.3f, 0.1f) : new Color(0.85f, 0.85f, 0.85f, 0.1f);
                System.Action<Vector3, Vector3, Vector3, Vector3, Vector3> quad = (outward, i, j, k, l) =>
                    m.Quad(outward, c, i, j, k, l, Slab(i.x + i.z, i.y), Slab(j.x + j.z, j.y), Slab(k.x + k.z, k.y), Slab(l.x + l.z, l.y));
                quad(Vector3.back, p * inner + z, q * inner + z, q * o + z, p * o + z);
                quad(mid, p * o + z, q * o + z, q * o + down, p * o + down);
                quad(-mid, p * inner + z, q * inner + z, q * inner + down, p * inner + down);
                quad(Vector3.forward, p * inner + down, q * inner + down, q * o + down, p * o + down);
                if (!tooth) continue;
                // Its two ends, over the low parts beside it
                quad(way(a - Mathf.PI / 2f), p * inner + z, p * o + z, p * o + floor, p * inner + floor);
                quad(way(b + Mathf.PI / 2f), q * inner + z, q * o + z, q * o + floor, q * inner + floor);
                quad(way(a - Mathf.PI / 2f), p * (o - 0.0028f) + floor, p * o + floor, p * o + down, p * (o - 0.0028f) + down);
                quad(way(b + Mathf.PI / 2f), q * (o - 0.0028f) + floor, q * o + floor, q * o + down, q * (o - 0.0028f) + down);
            }
            return m.Finish("DFUVR Altar Dial");
        }

        // ---- The spellbook ----

        // A sheet of parchment w by h pixels with its picture on its face, bent about its long way up: rise is how far its
        // face is behind z 0 so far right of its middle (metres). mask: 0 where it's torn off (x + y * w, y down; null:
        // nowhere)
        public static Mesh Sheet(int w, int h, float pixel, float depth, int[] mask, System.Func<float, float> rise)
        {
            var m = new Maker();
            System.Func<int, int, bool> there = (x, y) => x >= 0 && y >= 0 && x < w && y < h && (mask == null || mask[x + y * w] > 0);
            // Where it's bent
            int bends = Mathf.Clamp(w / 6, 2, 20);
            var bent = new List<int>();
            for (int i = 0; i <= bends; i++) bent.Add(Mathf.RoundToInt((float)i * w / bends));
            System.Func<float, float, float, Vector3> at = (x, y, back) => { float px = (x - w / 2f) * pixel; return new Vector3(px, (h / 2f - y) * pixel, rise(px) + back); };
            System.Func<float, float, Vector2> uv = (x, y) => new Vector2(x / w, 1f - y / h);
            Color face = Color.white, side = new Color(0.8f, 0.8f, 0.8f, 0.4f), behind = new Color(0.6f, 0.6f, 0.6f, 0.2f);
            // A run of a row, cut where it's bent
            System.Action<int, int, System.Action<int, int>> cut = (from, to, piece) =>
            {
                int x = from;
                foreach (int b in bent)
                    if (b > x) { piece(x, Mathf.Min(b, to)); x = Mathf.Min(b, to); if (x >= to) return; }
            };
            for (int y0 = 0; y0 < h;)
            {
                // Rows torn alike are one
                int y1 = y0 + 1;
                while (y1 < h && Alike(there, w, y0, y1)) y1++;
                for (int x = 0; x < w; x++)
                {
                    if (!there(x, y0) || there(x - 1, y0)) continue;
                    int end = x;
                    while (there(end, y0)) end++;
                    int top = y0, bottom = y1;
                    cut(x, end, (a, b) =>
                    {
                        m.Quad(Vector3.back, face, at(a, top, 0f), at(b, top, 0f), at(b, bottom, 0f), at(a, bottom, 0f), uv(a, top), uv(b, top), uv(b, bottom), uv(a, bottom));
                        m.Quad(Vector3.forward, behind, at(a, top, depth), at(b, top, depth), at(b, bottom, depth), at(a, bottom, depth), uv(a, top), uv(b, top), uv(b, bottom), uv(a, bottom));
                    });
                    Vector2 l0 = uv(x + 0.5f, top + 0.5f), l1 = uv(x + 0.5f, bottom - 0.5f), r0 = uv(end - 0.5f, top + 0.5f), r1 = uv(end - 0.5f, bottom - 0.5f);
                    m.Quad(Vector3.left, side, at(x, top, 0f), at(x, bottom, 0f), at(x, bottom, depth), at(x, top, depth), l0, l1, l1, l0);
                    m.Quad(Vector3.right, side, at(end, top, 0f), at(end, bottom, 0f), at(end, bottom, depth), at(end, top, depth), r0, r1, r1, r0);
                }
                y0 = y1;
            }
            // Its upper and lower edges, where a row has something the next one hasn't
            for (int y = 0; y <= h; y++)
                foreach (bool up in new[] { true, false })
                    for (int x = 0; x < w; x++)
                    {
                        System.Func<int, bool> edge = i => up ? there(i, y) && !there(i, y - 1) : there(i, y - 1) && !there(i, y);
                        if (!edge(x)) continue;
                        int end = x;
                        while (end < w && edge(end)) end++;
                        float inside = up ? y + 0.5f : y - 0.5f;
                        int row = y;
                        cut(x, end, (a, b) => m.Quad(up ? Vector3.up : Vector3.down, side, at(a, row, 0f), at(b, row, 0f), at(b, row, depth), at(a, row, depth), uv(a, inside), uv(b, inside), uv(b, inside), uv(a, inside)));
                        x = end;
                    }
            return m.Finish("DFUVR Altar Sheet");
        }

        static bool Alike(System.Func<int, int, bool> there, int w, int a, int b)
        {
            for (int x = 0; x < w; x++) if (there(x, a) != there(x, b)) return false;
            return true;
        }

        // An open page of w by h pixels, darker by the book's middle, where light (its place on the page in metres) reaches
        // it. rise as a sheet's; side: -1 the left page, 1 the right one
        public static Mesh Page(int w, int h, float pixel, int side, System.Func<float, float> rise, Vector2 light, float reach)
        {
            const int Across = 28, Down = 32;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int j = 0; j <= Down; j++)
                for (int i = 0; i <= Across; i++)
                {
                    float u = (float)i / Across, d = (float)j / Down, x = (u - 0.5f) * w * pixel, y = (0.5f - d) * h * pixel;
                    float dim = Mathf.Lerp(0.6f, 1f, Mathf.Sqrt(Mathf.Clamp01((side > 0 ? u : 1f - u) * 7f)));
                    float near = Mathf.Clamp01(1f - (new Vector2(x, y) - light).magnitude / reach);
                    v.Add(new Vector3(x, y, rise(x)));
                    n.Add(new Vector3(rise(x + 0.001f) - rise(x - 0.001f), 0f, -0.002f).normalized);
                    uv.Add(new Vector2(u, 1f - d));
                    c.Add(new Color(dim, dim, dim, near * near * (3f - 2f * near)));
                    if (i == Across || j == Down) continue;
                    int a = j * (Across + 1) + i, b = a + Across + 1;
                    t.AddRange(new[] { a, a + 1, b + 1, a, b + 1, b });
                }
            var page = new Mesh { name = "DFUVR Altar Page" };
            page.SetVertices(v);
            page.SetNormals(n);
            page.SetUVs(0, uv);
            page.SetColors(c);
            page.SetTriangles(t, 0);
            page.RecalculateBounds();
            return page;
        }

        // The rest of the pages under one: their edges, in layers, down to z `back`
        public static Mesh Pages(int w, int h, float pixel, int side, System.Func<float, float> rise, float back)
        {
            var m = new Maker();
            const int Across = 24, Layers = 6;
            float half = h * pixel / 2f, outer = side * w * pixel / 2f;
            for (int k = 0; k < Layers; k++)
            {
                float a = (float)k / Layers, b = (k + 1f) / Layers, light = k % 2 == 0 ? 1f : 0.7f;
                var c = new Color(light, light, light, 0.05f);
                for (int i = 0; i < Across; i++)
                {
                    float x0 = ((float)i / Across - 0.5f) * w * pixel, x1 = ((i + 1f) / Across - 0.5f) * w * pixel;
                    foreach (float y in new[] { half, -half })
                        m.Quad(new Vector3(0f, y, 0f), c, new Vector3(x0, y, Mathf.Lerp(rise(x0), back, a)), new Vector3(x1, y, Mathf.Lerp(rise(x1), back, a)), new Vector3(x1, y, Mathf.Lerp(rise(x1), back, b)), new Vector3(x0, y, Mathf.Lerp(rise(x0), back, b)));
                }
                float z0 = Mathf.Lerp(rise(outer), back, a), z1 = Mathf.Lerp(rise(outer), back, b);
                m.Quad(new Vector3(side, 0f, 0f), c, new Vector3(outer, half, z0), new Vector3(outer, -half, z0), new Vector3(outer, -half, z1), new Vector3(outer, half, z1));
            }
            return m.Finish("DFUVR Altar Pages");
        }

        // A page turning over the middle, x 0: its own mesh for each side, bent anew every frame
        public class Leaf
        {
            const int Across = 20;
            public readonly Mesh front = new Mesh { name = "DFUVR Altar Leaf" }, back = new Mesh { name = "DFUVR Altar Leaf" };
            readonly Vector3[] v = new Vector3[(Across + 1) * 2], n = new Vector3[(Across + 1) * 2], away = new Vector3[(Across + 1) * 2];
            readonly float width, half;
            readonly System.Func<float, float> page;

            // page: how far a page's face is behind z 0 so far from the middle
            public Leaf(float width, float height, System.Func<float, float> page)
            {
                this.width = width;
                this.page = page;
                half = height / 2f;
                var uv = new Vector2[v.Length];
                var other = new Vector2[v.Length];
                var c = new Color[v.Length];
                var t = new List<int>();
                var u = new List<int>();
                for (int i = 0; i <= Across; i++)
                    for (int k = 0; k < 2; k++)
                    {
                        float x = (float)i / Across, y = k == 0 ? 1f : 0f;
                        uv[i * 2 + k] = new Vector2(x, y);
                        other[i * 2 + k] = new Vector2(1f - x, y);
                        c[i * 2 + k] = new Color(1f, 1f, 1f, 0.1f);
                        if (i == Across || k == 1) continue;
                        int a = i * 2;
                        t.AddRange(new[] { a, a + 2, a + 3, a, a + 3, a + 1 });
                        u.AddRange(new[] { a, a + 3, a + 2, a, a + 1, a + 3 });
                    }
                foreach (Mesh m in new[] { front, back })
                {
                    m.MarkDynamic();
                    m.vertices = v;
                    m.normals = n;
                    m.uv = m == front ? uv : other;
                    m.colors = c;
                    m.SetTriangles(m == front ? t : u, 0);
                }
            }

            // at: 0 lying on the right page, 1 on the left one. Its outer edge comes after
            public void Turn(float at)
            {
                Vector2 p = new Vector2(0f, page(0f) - 0.0005f);
                for (int i = 0; i <= Across; i++)
                {
                    float x = (float)i / Across * width, step = width / Across;
                    // Which way it goes here: as the right page lies, or as the left one does
                    float slope = Mathf.Atan((page(Mathf.Min(width, x + step)) - page(x)) / step), turned = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(at * 1.45f - 0.45f * i / Across));
                    float angle = Mathf.Lerp(-slope, Mathf.PI + slope, turned), next = step / Mathf.Cos(slope);
                    var out1 = new Vector3(-Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
                    for (int k = 0; k < 2; k++)
                    {
                        v[i * 2 + k] = new Vector3(p.x, k == 0 ? half : -half, p.y);
                        n[i * 2 + k] = out1;
                        away[i * 2 + k] = -out1;
                    }
                    p += new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)) * next;
                }
                front.vertices = back.vertices = v;
                front.normals = n;
                back.normals = away;
                front.RecalculateBounds();
                back.RecalculateBounds();
            }
        }

        // A wax seal: its pressed middle at z 0, the rim round that, and what ran out from under the stamp
        public static Mesh Seal(float radius, int seed)
        {
            var m = new Maker();
            const int Sides = 22;
            float[] share = { 0f, 0.8f, 0.85f, 0.93f, 1f, 1.02f }, z = { 0f, 0f, -0.0021f, -0.002f, 0.0008f, 0.0065f };
            System.Func<int, int, Vector3> at = (s, i) =>
            {
                float a = s % Sides * Mathf.PI * 2f / Sides, blob = i < 3 ? 1f : 1f + 0.035f * Mathf.Sin(a * 3f + seed) + 0.03f * Mathf.Sin(a * 5f + seed * 2.3f);
                return new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * radius * share[i] * blob + Vector3.forward * z[i];
            };
            for (int s = 0; s < Sides; s++)
                for (int i = 0; i + 1 < share.Length; i++)
                {
                    Vector3 p = at(s, i), q = at(s + 1, i), r = at(s + 1, i + 1), o = at(s, i + 1), mid = (r + o) / 2f;
                    float along = z[i + 1] - z[i];
                    Vector3 outward = new Vector3(mid.x, mid.y, 0f).normalized * along + Vector3.back * (share[i + 1] - share[i]) * radius;
                    m.Quad(outward, new Color(1f, 1f, 1f, 0.12f), p, q, r, o, Slab(p.x, p.y), Slab(q.x, q.y), Slab(r.x, r.y), Slab(o.x, o.y));
                }
            return m.Finish("DFUVR Altar Seal");
        }

        // ---- What the altar stands on ----

        // A block, its face at z 0, with its edges cut off; its texture a slab lying on it, `across` and `up` metres large
        public static Mesh Block(float w, float h, float depth, float cut, float across, float up, float light = 1f)
        {
            var m = new Maker();
            float r = w / 2f, u = h / 2f;
            Vector3[] face = { new Vector3(-r + cut, u - cut, 0f), new Vector3(r - cut, u - cut, 0f), new Vector3(r - cut, -u + cut, 0f), new Vector3(-r + cut, -u + cut, 0f) };
            Vector3[] near = { new Vector3(-r, u, cut), new Vector3(r, u, cut), new Vector3(r, -u, cut), new Vector3(-r, -u, cut) };
            Vector3[] outward = { Vector3.up, Vector3.right, Vector3.down, Vector3.left };
            Vector3 back = Vector3.forward * (depth - cut);
            System.Func<Vector3, bool, Vector2> uv = (p, sideways) => new Vector2((p.x + (sideways ? p.z : 0f)) / across, (p.y + (sideways ? 0f : p.z)) / up);
            Color c = new Color(light, light, light, 0.12f), edge = new Color(light * 1.15f, light * 1.15f, light * 1.15f, 0.12f);
            m.Quad(Vector3.back, c, face[0], face[1], face[2], face[3], uv(face[0], false), uv(face[1], false), uv(face[2], false), uv(face[3], false));
            for (int i = 0; i < 4; i++)
            {
                int k = (i + 1) % 4;
                bool sideways = i % 2 == 1;
                m.Quad(outward[i] + Vector3.back, edge, face[i], face[k], near[k], near[i], uv(face[i], sideways), uv(face[k], sideways), uv(near[k], sideways), uv(near[i], sideways));
                m.Quad(outward[i], c, near[i], near[k], near[k] + back, near[i] + back, uv(near[i], sideways), uv(near[k], sideways), uv(near[k] + back, sideways), uv(near[i] + back, sideways));
            }
            m.Quad(Vector3.forward, c, near[0] + back, near[1] + back, near[2] + back, near[3] + back, uv(near[0], false), uv(near[1], false), uv(near[2], false), uv(near[3], false));
            return m.Finish("DFUVR Altar Block");
        }

        // A block of the menus' stone (or metal with its grain)
        public static Mesh Block(float w, float h, float depth, float cut) { return Block(w, h, depth, cut, 0.0016f * StoneBlock.TextureWidth, 0.0016f * StoneBlock.TextureHeight); }

        // Runes of light, a small cube for each of their pixels, round a ring of that radius facing -z
        static readonly string[] runes =
        {
            "10001|11011|10101|10001|10001|01010|00100", "11111|00001|01101|00101|10001|10001|01110", "00100|01110|10101|00100|00100|01010|10001",
            "11100|10010|10010|11100|10000|10111|10000", "10001|01010|00100|11111|00100|01010|10001", "01110|10001|10000|10110|10010|10001|01110",
            "11111|10001|01010|00100|01010|10001|11111", "00100|00100|11111|10101|10101|00100|00100", "10010|10010|11110|00010|01111|01000|01000",
        };

        public static Mesh Runes(float radius, int count, float pixel)
        {
            var cubes = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                string[] rows = runes[i * 5 % runes.Length].Split('|');
                Quaternion turn = Quaternion.Euler(0f, 0f, -i * 360f / count);
                for (int y = 0; y < rows.Length; y++)
                    for (int x = 0; x < rows[y].Length; x++)
                        if (rows[y][x] == '1') cubes.Add(turn * new Vector3((x - 2f) * pixel, radius + (3f - y) * pixel, 0f));
            }
            var made = new Sparks(cubes.Count);
            for (int i = 0; i < cubes.Count; i++) made.Set(i, cubes[i], pixel * 0.42f);
            made.Done();
            made.mesh.name = "DFUVR Altar Runes";
            return made.mesh;
        }

        // Small cubes that move by themselves, one mesh for all of them
        public class Sparks
        {
            static readonly Vector3[] Faces = { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down };
            public readonly Mesh mesh = new Mesh { name = "DFUVR Altar Sparks" };
            readonly Vector3[] vertices, corners = new Vector3[24];

            public Sparks(int count)
            {
                vertices = new Vector3[count * 24];
                var normals = new Vector3[count * 24];
                var colours = new Color[count * 24];
                var triangles = new int[count * 36];
                for (int f = 0; f < 6; f++)
                {
                    Vector3 n = Faces[f], u = new Vector3(n.y, n.z, n.x), v = Vector3.Cross(n, u);
                    corners[f * 4] = n - u - v;
                    corners[f * 4 + 1] = n + u - v;
                    corners[f * 4 + 2] = n + u + v;
                    corners[f * 4 + 3] = n - u + v;
                }
                for (int i = 0; i < count * 6; i++)
                {
                    // (clockwise seen from outside: the way Unity's faces are seen)
                    int[] quad = { 0, 2, 1, 0, 3, 2 };
                    for (int k = 0; k < 6; k++) triangles[i * 6 + k] = i * 4 + quad[k];
                    for (int k = 0; k < 4; k++) { normals[i * 4 + k] = Faces[i % 6]; colours[i * 4 + k] = Color.white; }
                }
                mesh.MarkDynamic();
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.uv = new Vector2[count * 24];
                mesh.colors = colours;
                mesh.triangles = triangles;
            }

            // half: half its edge; 0: it isn't there
            public void Set(int i, Vector3 at, float half)
            {
                for (int k = 0; k < 24; k++) vertices[i * 24 + k] = at + corners[k] * half;
            }

            public void Done()
            {
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
            }
        }

        // The orb: a ball of radius 1 with its picture round it
        public static Mesh Orb()
        {
            const int Rows = 20, Around = 40;
            var m = new Mesh { name = "DFUVR Altar Orb" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int r = 0; r <= Rows; r++)
                for (int a = 0; a <= Around; a++)
                {
                    float down = r * Mathf.PI / Rows, round = a * Mathf.PI * 2f / Around;
                    v.Add(new Vector3(Mathf.Sin(down) * Mathf.Sin(round), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Cos(round)));
                    uv.Add(new Vector2((float)a / Around, 1f - (float)r / Rows));
                    c.Add(Color.white);
                    if (r == Rows || a == Around) continue;
                    int i = r * (Around + 1) + a, below = i + Around + 1;
                    if (r > 0) t.AddRange(new[] { i, below + 1, i + 1 });
                    if (r < Rows - 1) t.AddRange(new[] { i, below, below + 1 });
                }
            m.SetVertices(v);
            m.SetNormals(v);
            m.SetUVs(0, uv);
            m.SetColors(c);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        public const int OrbWidth = 96, OrbHeight = 48;

        // The orb's picture in shades of a colour: clouds, in a few flat steps like Daggerfall's palette
        public static Color32[] OrbPicture(Color colour, int seed)
        {
            var pixels = new Color32[OrbWidth * OrbHeight];
            const int Steps = 7;
            for (int y = 0; y < OrbHeight; y++)
                for (int x = 0; x < OrbWidth; x++)
                {
                    // On a cylinder in the noise, so it meets itself; swept along, more so higher up
                    float round = ((float)x / OrbWidth + 0.12f * Mathf.Sin(y * 0.22f + seed)) * Mathf.PI * 2f, up = (float)y / OrbHeight * 3.4f;
                    float n = 0f, weight = 0.55f, scale = 1f;
                    for (int o = 0; o < 3; o++)
                    {
                        float a = Mathf.PerlinNoise(40f + seed * 7f + (Mathf.Sin(round) + 1.3f) * scale, 20f + up * scale), b = Mathf.PerlinNoise(80f + seed * 5f + (Mathf.Cos(round) + 1.3f) * scale, 60f + up * scale);
                        n += (a + b) / 2f * weight;
                        weight *= 0.5f;
                        scale *= 2.3f;
                    }
                    float k = Mathf.Clamp01((n - 0.3f) / 0.36f) * Steps;
                    // Between two steps a checkerboard of both
                    k = Mathf.Floor(k + ((x + y) % 2 == 0 ? 0.25f : 0.75f)) / Steps;
                    Color c = k < 0.6f ? Color.Lerp(colour * 0.32f, colour, k / 0.6f) : Color.Lerp(colour, Color.Lerp(colour, Color.white, 0.75f), (k - 0.6f) / 0.4f);
                    c.a = 1f;
                    pixels[x + y * OrbWidth] = c;
                }
            return pixels;
        }

        // The orb's glow: a disc of radius 1 facing -z, fading outwards
        public static Mesh Halo()
        {
            const int Sides = 48;
            float[] rings = { 0f, 0.42f, 0.55f, 0.72f, 1f }, alpha = { 0.55f, 0.5f, 0.3f, 0.12f, 0f };
            return Rings(Sides, rings, alpha, "DFUVR Altar Halo");
        }

        // The path the effects' stones stand on: a thin ring of radius 1 facing -z
        public static Mesh Orbit(float half)
        {
            return Rings(96, new[] { 1f - half, 1f, 1f + half }, new[] { 0f, 1f, 0f }, "DFUVR Altar Orbit");
        }

        static Mesh Rings(int sides, float[] radius, float[] alpha, string name)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            int k = radius.Length;
            for (int s = 0; s <= sides; s++)
                for (int r = 0; r < k; r++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    v.Add(new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * radius[r]);
                    n.Add(Vector3.back);
                    uv.Add(new Vector2((float)s / sides, 0f));
                    c.Add(new Color(1f, 1f, 1f, alpha[r]));
                    if (s == sides || r == k - 1) continue;
                    int i = s * k + r;
                    t.AddRange(new[] { i, i + 1, i + k + 1, i, i + k + 1, i + k });
                }
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // A thread of light of radius 1 along z from 0 to 1, fading towards its far end
        public static Mesh Thread()
        {
            const int Sides = 8;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int s = 0; s <= Sides; s++)
            {
                float a = s * Mathf.PI * 2f / Sides;
                Vector3 round = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                for (int k = 0; k < 2; k++) { v.Add(round + Vector3.forward * k); n.Add(round); uv.Add(Vector2.zero); c.Add(new Color(1f, 1f, 1f, k == 0 ? 1f : 0.45f)); }
                if (s < Sides) t.AddRange(new[] { s * 2, s * 2 + 1, s * 2 + 3, s * 2, s * 2 + 3, s * 2 + 2 });
            }
            Mesh mesh = new Mesh { name = "DFUVR Altar Thread" };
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
