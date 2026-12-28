using System;
using System.Collections.Generic;
using System.IO;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // The meshes and pictures of the potion maker's cauldron (PotionCauldron), in the player's metres: the iron pot (its
    // space: the middle of its rim, y up), the brew in it and its bubbles, the ladle, the fire's and the ingredients'
    // pictures as voxels, and the shelves, bent round the player (their space: the eyes, z ahead). Drawn with
    // DFUVR/ConsoleStone: a vertex colour's alpha is how much of the brew's light reaches it.
    static class CauldronModel
    {
        // The pot: how wide it is inside at its rim, how far down the brew is, and where its two rings hang (x to either side)
        public const float Rim = 0.128f, BrewDown = 0.022f, Bottom = 0.19f;
        public static readonly Vector3 Ring = new Vector3(0.170f, -0.058f, 0f);
        // How far under the rim the fire burns, how far round its middle its flames stand, and how high a picture of one is
        public const float FireDown = 0.305f, FireRing = 0.088f, FireHigh = 0.165f;

        class Maker
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> t = new List<int>();

            // Corners in order round it, seen from `outward`
            public void Quad(Vector3 outward, float shade, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector2 ua, Vector2 ub, Vector2 ud, Vector2 ue)
            {
                int f = v.Count;
                v.Add(a); v.Add(b); v.Add(d); v.Add(e);
                uv.Add(ua); uv.Add(ub); uv.Add(ud); uv.Add(ue);
                for (int i = 0; i < 4; i++) { n.Add(outward); c.Add(new Color(shade, shade, shade, 0f)); }
                bool turned = Vector3.Dot(Vector3.Cross(b - a, d - a), outward) < 0f;
                t.Add(f); t.Add(f + (turned ? 2 : 1)); t.Add(f + (turned ? 1 : 2));
                t.Add(f); t.Add(f + (turned ? 3 : 2)); t.Add(f + (turned ? 2 : 3));
            }

            // Another mesh with it, its colours times tint
            public void Add(Mesh mesh, Vector3 at, Quaternion turn, Vector3 size, float tint)
            {
                Matrix4x4 to = Matrix4x4.TRS(at, turn, size);
                int first = v.Count;
                Vector3[] vertices = mesh.vertices, normals = mesh.normals;
                Vector2[] uvs = mesh.uv;
                Color[] colours = mesh.colors;
                for (int i = 0; i < vertices.Length; i++)
                {
                    v.Add(to.MultiplyPoint3x4(vertices[i]));
                    n.Add(turn * normals[i]);
                    uv.Add(i < uvs.Length ? uvs[i] : Vector2.zero);
                    Color own = i < colours.Length ? colours[i] : new Color(1f, 1f, 1f, 0f);
                    c.Add(new Color(own.r * tint, own.g * tint, own.b * tint, own.a));
                }
                foreach (int i in mesh.triangles) t.Add(first + i);
                UnityEngine.Object.Destroy(mesh);
            }

            public Mesh Finish(string name)
            {
                var m = new Mesh { name = "DFUVR Cauldron " + name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetColors(c);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static readonly Quaternion Up = Quaternion.Euler(90f, 0f, 0f);

        // ---- The pot ----

        // Its outline outside from the rim down (radius, height), rounded through these points
        static readonly Vector2[] side = Bent(new[]
        {
            new Vector2(0.150f, 0.004f), new Vector2(0.152f, -0.006f), new Vector2(0.139f, -0.016f), new Vector2(0.150f, -0.050f), new Vector2(0.160f, -0.090f),
            new Vector2(0.150f, -0.135f), new Vector2(0.115f, -0.170f), new Vector2(0.06f, -0.188f), new Vector2(0f, -Bottom),
        }, 4);

        // How far out its side is at a height
        public static float SideAt(float y)
        {
            for (int i = 1; i < side.Length; i++)
                if (y >= side[i].y && y <= side[i - 1].y) return Mathf.Lerp(side[i].x, side[i - 1].x, Mathf.InverseLerp(side[i].y, side[i - 1].y, y));
            return 0f;
        }

        static Vector2[] Bent(Vector2[] points, int steps)
        {
            var r = new List<Vector2>();
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vector2 a = points[Mathf.Max(0, i - 1)], b = points[i], c = points[i + 1], d = points[Mathf.Min(points.Length - 1, i + 2)];
                for (int k = 0; k < steps; k++)
                {
                    float t = (float)k / steps;
                    r.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t));
                }
            }
            r.Add(points[points.Length - 1]);
            return r.ToArray();
        }

        static Mesh Lathe(Vector2[] outline, float shine)
        {
            var shines = new float[outline.Length];
            for (int i = 0; i < shines.Length; i++) shines[i] = shine;
            return AltarModel.Round(40, outline, shines);
        }

        // All of its iron: the pot, a band with rivets, its feet, and the rings it's carried by
        public static Mesh Pot()
        {
            var m = new Maker();
            m.Add(Lathe(side, 0f), Vector3.zero, Up, Vector3.one, 0.8f);
            m.Add(Lathe(Bent(new[]
            {
                new Vector2(Rim - 0.012f, -0.05f), new Vector2(Rim, -0.02f), new Vector2(Rim, 0f), new Vector2(0.134f, 0.008f), new Vector2(0.144f, 0.0085f), new Vector2(0.150f, 0.004f),
            }, 4), 0.55f), Vector3.zero, Up, Vector3.one, 1f);
            m.Add(Lathe(new[] { new Vector2(0.155f, -0.074f), new Vector2(0.1632f, -0.076f), new Vector2(0.1642f, -0.092f), new Vector2(0.158f, -0.0935f) }, 0f), Vector3.zero, Up, Vector3.one, 1.15f);
            for (int i = 0; i < 18; i++) m.Add(Ball(8, 6), Around(i * 20f + 10f, 0.1632f, -0.084f), Quaternion.identity, Vector3.one * 0.0045f, 1.45f);
            foreach (float a in new[] { 60f, 180f, 300f })
                m.Add(Tube(new[] { Around(a, 0.10f, -0.165f), Around(a, 0.125f, -0.19f), Around(a, 0.122f, -0.215f), Around(a, 0.14f, -0.232f) }, k => 0.013f - 0.004f * k, false, 12f), Vector3.zero, Quaternion.identity, Vector3.one, 0.8f);
            for (int s = -1; s <= 1; s += 2)
            {
                var ring = new Vector3[28];
                for (int i = 0; i < ring.Length; i++)
                {
                    float a = i * Mathf.PI * 2f / ring.Length;
                    ring[i] = new Vector3(0f, Mathf.Cos(a) * 0.034f, Mathf.Sin(a) * 0.042f);
                }
                m.Add(Tube(ring, k => 0.0058f, true, 12f), new Vector3(s * Ring.x, Ring.y, Ring.z), Quaternion.Euler(0f, 0f, s * 12f), Vector3.one, 1.25f);
                m.Add(AltarModel.Block(0.02f, 0.022f, 0.026f, 0.004f), new Vector3(s * 0.156f, -0.026f, -0.013f), Quaternion.identity, Vector3.one, 1.2f);
            }
            return m.Finish("Pot");
        }

        // The stones round the fire, its middle at the origin
        public static Mesh Hearth()
        {
            var m = new Maker();
            for (int i = 0; i < 13; i++)
            {
                float own = Mathf.Repeat(i * 0.618f, 1f), other = Mathf.Repeat(i * 0.377f + 0.2f, 1f);
                m.Add(Ball(7, 5), Around(i * 360f / 13f + own * 9f, 0.128f + 0.008f * other, 0.004f), Quaternion.Euler(own * 40f, other * 360f, own * 25f), new Vector3(0.024f + 0.007f * own, 0.016f + 0.007f * other, 0.021f + 0.006f * other), 0.75f + 0.5f * own);
            }
            return m.Finish("Hearth");
        }

        // The brew's face
        public static Mesh Brew()
        {
            var m = new Maker();
            const int Sides = 48;
            m.v.Add(Vector3.zero);
            m.n.Add(Vector3.up);
            m.uv.Add(Vector2.one * 0.5f);
            m.c.Add(Color.white);
            for (int i = 0; i <= Sides; i++)
            {
                Vector3 way = Around(i * 360f / Sides, 1f, 0f);
                m.v.Add(way * Rim);
                m.n.Add(Vector3.up);
                m.uv.Add(new Vector2(0.5f + way.x * 0.5f, 0.5f + way.z * 0.5f));
                m.c.Add(new Color(0.8f, 0.8f, 0.8f, 0.6f));
                if (i < Sides) { m.t.Add(0); m.t.Add(i + 1); m.t.Add(i + 2); }
            }
            return m.Finish("Brew");
        }

        // How much lighter than its colour the brew's lightest swirls are: its picture is grey, darker by this
        public const float Lightest = 1.6f;

        // Swirls in a few steps of grey, as Daggerfall's palette would have them
        public static Texture2D Swirl()
        {
            const int N = 128;
            var p = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx) + 3.4f * (1f - r) * (1f - r) + r * 0.8f, qx = Mathf.Cos(a) * r, qy = Mathf.Sin(a) * r;
                    float n = 0.6f * Mathf.PerlinNoise(qx * 2.2f + 12f, qy * 2.2f + 20f) + 0.4f * Mathf.PerlinNoise(qx * 5.5f + 30f, qy * 5.5f + 42f);
                    float k = Mathf.Floor(Mathf.Clamp01((n - 0.25f) * 2f) * 6f + ((x + y) % 2 == 0 ? 0.2f : 0.7f)) / 6f;
                    k = k < 0.55f ? Mathf.Lerp(0.4f, 1f, k / 0.55f) : Mathf.Lerp(1f, Lightest, (k - 0.55f) / 0.45f);
                    if (r > 0.9f) k *= 0.7f;
                    byte g = (byte)(k / Lightest * 255f);
                    p[x + y * N] = new Color32(g, g, g, 255);
                }
            return DFArt.SmoothCopy(p, N, N, "DFUVR Cauldron Brew", TextureWrapMode.Clamp);
        }

        // ---- The ladle ----

        public const float LadleLength = 0.292f;

        // Its bowl's middle at the origin, the handle up along y
        public static Mesh Ladle()
        {
            var m = new Maker();
            m.Add(Tube(new[] { Vector3.zero, Vector3.up * 0.08f, Vector3.up * 0.17f, Vector3.up * (LadleLength - 0.012f), Vector3.up * LadleLength }, k => k > 0.98f ? 0.004f : 0.0068f + 0.003f * k, false, 12f), Vector3.zero, Quaternion.identity, Vector3.one, 1f);
            m.Add(Ball(14, 8), Vector3.zero, Quaternion.identity, new Vector3(0.021f, 0.013f, 0.021f), 0.95f);
            return m.Finish("Ladle");
        }

        // ---- The shelves ----

        // Round the player: how far away what's on them stands, how many degrees they reach to either side, and the height of
        // each one's board; ShelfBack is how far behind the things the boards at the back are, on which their names are chalked
        public const float ShelfAway = 0.63f, ShelfReach = 44f, ShelfBack = 0.05f, ShelfTop = 0.139f, ShelfBottom = -0.17f;
        public static readonly float[] ShelfAt = { 0.012f, -0.125f };

        public static Vector3 Around(float degrees, float radius, float y)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * radius, y, Mathf.Cos(a) * radius);
        }

        // How thick the shelves are, and the nail in the front of the post at each end, near its foot
        public const float ShelfThick = 0.013f, NailAway = ShelfAway - 0.0555f, NailUp = ShelfBottom + 0.010f, NailAt = ShelfReach + 1f;

        // At the left end's side, a nook for the book of recipes: from the post to its own side (degrees), the board it stands
        // on, and how high there's room for it
        const float NookFrom = -ShelfReach - 1.9f, NookTo = NookFrom - 5.6f, NookBack = 0.128f;
        public const float NookAt = (NookFrom + NookTo) / 2f, NookNear = ShelfAway - 0.045f, NookFloor = -0.125f, NookHigh = 0.213f;

        // Boards of wood: the shelves, the back behind them, a post at each end, and the nook
        public static Mesh Shelves()
        {
            var m = new Maker();
            foreach (float y in ShelfAt) Board(m, -ShelfReach, ShelfReach, ShelfAway - 0.035f, ShelfAway + ShelfBack, y, y - ShelfThick, 1.2f);
            Board(m, -ShelfReach - 0.6f, ShelfReach + 0.6f, ShelfAway + ShelfBack, ShelfAway + ShelfBack + 0.008f, ShelfTop, ShelfBottom, 0.62f);
            for (int s = -1; s <= 1; s += 2) Board(m, s * (ShelfReach + 1f) - 0.9f, s * (ShelfReach + 1f) + 0.9f, ShelfAway - 0.04f, ShelfAway + ShelfBack + 0.01f, ShelfTop + 0.01f, ShelfBottom - 0.01f, 1.2f);
            const float Near = NookNear, Far = ShelfAway + NookBack, Roof = NookFloor + NookHigh;
            Board(m, NookTo, NookFrom, Near, Far, NookFloor, NookFloor - ShelfThick, 1.2f);
            Board(m, NookTo, NookFrom, Near, Far, Roof + ShelfThick, Roof, 1.2f);
            Board(m, NookTo - 0.9f, NookTo, Near - 0.004f, Far + 0.008f, Roof + ShelfThick + 0.004f, NookFloor - ShelfThick - 0.004f, 1.2f);
            Board(m, NookTo, NookFrom, Far, Far + 0.008f, Roof + ShelfThick, NookFloor - ShelfThick, 0.62f);
            Board(m, NookFrom, NookFrom + 0.9f, ShelfAway + ShelfBack + 0.01f, Far + 0.008f, Roof + ShelfThick, NookFloor - ShelfThick, 0.8f);
            return m.Finish("Shelves");
        }

        // The brass knobs on the posts
        public static Mesh Knobs()
        {
            var m = new Maker();
            for (int s = -1; s <= 1; s += 2) m.Add(Ball(16, 10), Around(s * (ShelfReach + 1f), ShelfAway - 0.03f, ShelfTop + 0.021f), Quaternion.identity, Vector3.one * 0.0125f, 1f);
            return m.Finish("Knobs");
        }

        static void Board(Maker m, float from, float to, float near, float far, float top, float bottom, float shade)
        {
            // (the wood's grain runs along v)
            const float Tiles = 9.8f, start = 0.03f;
            int steps = Mathf.Max(6, (int)((to - from) / 2f));
            float deep = (far - near) * Tiles, high = (top - bottom) * Tiles;
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps), b = Mathf.Lerp(from, to, (i + 1f) / steps), u0 = a * Mathf.Deg2Rad * near * Tiles, u1 = b * Mathf.Deg2Rad * near * Tiles;
                Vector3 way = Around((a + b) / 2f, 1f, 0f);
                Vector3[] p = { Around(a, near, top), Around(b, near, top), Around(b, far, top), Around(a, far, top), Around(a, near, bottom), Around(b, near, bottom), Around(b, far, bottom), Around(a, far, bottom) };
                m.Quad(Vector3.up, shade, p[0], p[1], p[2], p[3], new Vector2(0.02f, u0), new Vector2(0.02f, u1), new Vector2(0.02f + deep, u1), new Vector2(0.02f + deep, u0));
                m.Quad(Vector3.down, shade, p[4], p[5], p[6], p[7], new Vector2(0.02f, u0), new Vector2(0.02f, u1), new Vector2(0.02f + deep, u1), new Vector2(0.02f + deep, u0));
                m.Quad(-way, shade, p[0], p[1], p[5], p[4], new Vector2(start, u0), new Vector2(start, u1), new Vector2(start + high, u1), new Vector2(start + high, u0));
                m.Quad(way, shade, p[3], p[2], p[6], p[7], new Vector2(start, u0), new Vector2(start, u1), new Vector2(start + high, u1), new Vector2(start + high, u0));
            }
            for (int k = 0; k < 2; k++)
            {
                float a = k == 0 ? from : to;
                m.Quad(Quaternion.Euler(0f, a, 0f) * (k == 0 ? Vector3.left : Vector3.right), shade, Around(a, near, top), Around(a, far, top), Around(a, far, bottom), Around(a, near, bottom),
                    new Vector2(0.03f, 0f), new Vector2(0.03f, deep), new Vector2(0.03f + high, deep), new Vector2(0.03f + high, 0f));
            }
        }

        // A picture lying on something that's bent: rise is how far behind its middle that is
        public static Mesh Sheet(float w, float h, Func<float, float> rise)
        {
            const int Steps = 12;
            var m = new Maker();
            for (int i = 0; i < Steps; i++)
            {
                float u0 = (float)i / Steps, u1 = (i + 1f) / Steps, x0 = (u0 - 0.5f) * w, x1 = (u1 - 0.5f) * w;
                m.Quad(Vector3.back, 1f, new Vector3(x0, h / 2f, rise(x0)), new Vector3(x1, h / 2f, rise(x1)), new Vector3(x1, -h / 2f, rise(x1)), new Vector3(x0, -h / 2f, rise(x0)),
                    new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f), new Vector2(u0, 0f));
            }
            for (int i = 0; i < m.c.Count; i++) m.c[i] = Color.white;
            return m.Finish("Sheet");
        }

        // Boards of brown wood at Daggerfall's pixels
        public static Texture2D Wood()
        {
            const int N = 64, Wide = 16;
            var pixels = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int board = x / Wide, at = x % Wide;
                    float along = Mathf.Abs(y - N / 2f) * 0.055f + board * 5.3f;
                    float n = 0.65f * Mathf.PerlinNoise(at * 0.55f + board * 11f, along) + 0.35f * Mathf.PerlinNoise(at * 1.7f + board * 7f, along * 3f), k = 0.62f + 0.62f * Mathf.Floor(n * 7f) / 7f;
                    if (at == 0) k *= 0.45f;
                    else if (at == 1) k *= 1.25f;
                    pixels[x + y * N] = new Color32((byte)Mathf.Min(255f, 128f * k), (byte)Mathf.Min(255f, 84f * k), (byte)Mathf.Min(255f, 46f * k), 255);
                }
            return DFArt.SmoothCopy(pixels, N, N, "DFUVR Cauldron Wood", TextureWrapMode.Repeat);
        }

        // ---- The slate's frame ----

        // How wide the bars round a slate are (pixels), and how far they stand in front of it and reach behind it
        public const int FrameBar = 8;
        public const float FrameFront = 0.005f, FrameBack = 0.0085f;
        const float FramePixel = 0.0016f;

        // A bar of wood, corners in the slate's pixels (its picture's top left at 0, 0). `along`: its grain runs across, else
        // down; `board`: where on the wood's own boards it's cut from; cut: which front edges are cut off (left, right, top,
        // bottom)
        static void Bar(Maker m, int w, int h, RectInt r, float front, float back, bool along, int board, string cut, float shade)
        {
            const float Cut = 0.0011f;
            float x0 = (r.xMin - w / 2f) * FramePixel, x1 = (r.xMax - w / 2f) * FramePixel, y1 = (h / 2f - r.yMin) * FramePixel, y0 = (h / 2f - r.yMax) * FramePixel;
            float left = cut.Contains("l") ? Cut : 0f, right = cut.Contains("r") ? Cut : 0f, top = cut.Contains("t") ? Cut : 0f, bottom = cut.Contains("b") ? Cut : 0f;
            Vector3[] face = { new Vector3(x0 + left, y1 - top, -front), new Vector3(x1 - right, y1 - top, -front), new Vector3(x1 - right, y0 + bottom, -front), new Vector3(x0 + left, y0 + bottom, -front) };
            Vector3[] near = { new Vector3(x0, y1, -front + Cut), new Vector3(x1, y1, -front + Cut), new Vector3(x1, y0, -front + Cut), new Vector3(x0, y0, -front + Cut) };
            Vector3[] outward = { Vector3.up, Vector3.right, Vector3.down, Vector3.left };
            Vector3 deep = Vector3.forward * (back + front - Cut);
            // (what's further back is further round the bar, whichever side it's on)
            Func<Vector3, Vector2> uv = p =>
            {
                float across = (along ? y1 - p.y : p.x - x0) / FramePixel + board, down = (along ? p.x : p.y) / FramePixel, behind = (p.z + front) / FramePixel;
                return new Vector2((across + behind * 0.5f) / 64f, (down + behind * 0.5f) / 64f);
            };
            m.Quad(Vector3.back, shade, face[0], face[1], face[2], face[3], uv(face[0]), uv(face[1]), uv(face[2]), uv(face[3]));
            for (int i = 0; i < 4; i++)
            {
                int k = (i + 1) % 4;
                bool cutOff = (i == 0 ? top : i == 1 ? right : i == 2 ? bottom : left) > 0f;
                m.Quad(cutOff ? (outward[i] + Vector3.back).normalized : outward[i], shade * (cutOff ? 1.12f : 1f), face[i], face[k], near[k], near[i], uv(face[i]), uv(face[k]), uv(near[k]), uv(near[i]));
                m.Quad(outward[i], shade * 0.9f, near[i], near[k], near[k] + deep, near[i] + deep, uv(near[i]), uv(near[k]), uv(near[k] + deep), uv(near[i] + deep));
            }
            m.Quad(Vector3.forward, shade * 0.7f, near[0] + deep, near[1] + deep, near[2] + deep, near[3] + deep, uv(near[0]), uv(near[1]), uv(near[2]), uv(near[3]));
        }

        // A slate w by h pixels large with its picture on its face
        public static Mesh Slate(int w, int h)
        {
            var m = new Maker();
            Vector3 r = Vector3.right * (w / 2f * FramePixel), u = Vector3.up * (h / 2f * FramePixel);
            m.Quad(Vector3.back, 1f, u - r, u + r, r - u, -r - u, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f));
            for (int k = 0; k < m.c.Count; k++) m.c[k] = Color.white;
            return m.Finish("Slate");
        }

        // The oak frame round it
        public static Mesh Frame(int w, int h)
        {
            var m = new Maker();
            const int B = FrameBar;
            Bar(m, w, h, new RectInt(-B, -B, w + 2 * B, B), FrameFront, FrameBack, true, 4, "lrtb", 1f);
            Bar(m, w, h, new RectInt(-B, 0, B, h), FrameFront, FrameBack, false, 20, "lr", 1f);
            Bar(m, w, h, new RectInt(w, 0, B, h), FrameFront, FrameBack, false, 36, "lr", 1f);
            Bar(m, w, h, new RectInt(-B, h, w + 2 * B, B), FrameFront, FrameBack, true, 38, "lrtb", 1f);
            return m.Finish("Frame");
        }

        // The nail in the post it hangs on, where the rope lies on it at the origin
        public static Mesh Nail()
        {
            var m = new Maker();
            m.Add(Tube(new[] { new Vector3(0f, -0.003f, 0.022f), new Vector3(0f, -0.0027f, -0.0055f) }, k => 0.0026f, false, 12f), Vector3.zero, Quaternion.identity, Vector3.one, 0.7f);
            m.Add(Ball(14, 8), new Vector3(0f, -0.002f, -0.0055f), Quaternion.identity, new Vector3(0.0062f, 0.0062f, 0.0045f), 1f);
            return m.Finish("Nail");
        }

        // The rope over it (the origin) to a knot at each end of the frame's top
        public static Mesh Rope(Vector3 left, Vector3 right)
        {
            const float Thick = 0.0019f, Tiles = 95f;
            var m = new Maker();
            // (it hangs a little between, and goes round the nail)
            Vector3 over = Vector3.right * 0.003f, sags = Vector3.down * 0.0012f;
            m.Add(Tube(new[] { left, (left - over) / 2f + sags, -over + Vector3.down * 0.0004f, Vector3.up * 0.0016f, over + Vector3.down * 0.0004f, (right + over) / 2f + sags, right }, k => Thick, false, Tiles), Vector3.zero, Quaternion.identity, Vector3.one, 1f);
            foreach (Vector3 knot in new[] { left, right })
            {
                m.Add(Ball(10, 8), knot, Quaternion.Euler(0f, 0f, 30f), Vector3.one * 0.0042f, 1f);
                m.Add(Tube(new[] { knot, knot + new Vector3(0.001f, -0.006f, -0.0006f), knot + new Vector3(0.0004f, -0.0105f, 0f) }, k => 0.0016f, false, Tiles), Vector3.zero, Quaternion.identity, Vector3.one, 1f);
            }
            return m.Finish("Rope");
        }

        // Twisted hemp
        public static Texture2D Hemp()
        {
            const int N = 16;
            var p = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int k = (x + y) % 8;
                    float v = (k == 0 ? 0.42f : k == 1 || k == 7 ? 0.72f : k == 4 ? 1.12f : 1f) * (0.94f + 0.1f * ((x * 7 + y * 13) % 5) / 4f);
                    p[x + y * N] = new Color32((byte)Mathf.Min(255f, 196f * v), (byte)Mathf.Min(255f, 158f * v), (byte)Mathf.Min(255f, 104f * v), 255);
                }
            return DFArt.SmoothCopy(p, N, N, "DFUVR Cauldron Hemp", TextureWrapMode.Repeat);
        }

        // ---- The book of recipes ----

        // Its pages (pixels), how far its covers stand out beyond them, how far behind the page's plane those are, and how
        // thick they are
        public const int BookPageWide = 96, BookPageHigh = 110;
        public const float BookWide = BookPageWide * FramePixel, BookHigh = BookPageHigh * FramePixel, BookOver = 7f * FramePixel, BookCover = 0.0095f, BookLeather = 0.0045f;
        // Shut, each half of it is so far from its middle, and so thick is the book then
        public const float BookGap = 0.004f, BookThick = 2f * (BookCover + BookLeather + BookGap);
        public const float BookTall = BookHigh + 9f * FramePixel;

        // How far behind the open book's plane a page is so far from its fold: it rises out of that, and lies down again
        public static float BookPageZ(float from)
        {
            float u = Mathf.Abs(from) / BookWide;
            return 0.006f - 0.011f * Mathf.Sin(Mathf.Clamp01(u * 2.1f) * Mathf.PI / 2f) + 0.004f * Mathf.Max(0f, u - 0.35f) / 0.65f;
        }

        // One of its covers (side: -1 the left one), from the fold at the origin, and the gold on it: corners, and on the front
        // cover, the left one, its title
        public static Mesh BookBoard(int side) { return AltarModel.Block(BookWide + BookOver, BookTall, BookLeather, 0.0012f); }
        public static Vector3 BookBoardAt(int side) { return new Vector3(side * (BookWide + BookOver) / 2f, 0f, BookCover); }

        public static Mesh BookGold(int side)
        {
            var m = new Maker();
            for (int up = -1; up <= 1; up += 2)
                m.Add(AltarModel.Block(0.016f, 0.016f, BookLeather + 0.0016f, 0.0008f), new Vector3(side * (BookWide + BookOver - 0.0074f), up * (BookTall / 2f - 0.0074f), BookCover - 0.0008f), Quaternion.identity, Vector3.one, 1f);
            return m.Finish("Book Gold");
        }

        public static Mesh BookSpine() { return AltarModel.Block(BookThick + 0.0004f, BookTall, 0.0062f, 0.001f); }

        // The bands round its spine, whose outside is at z 0 there, looking to z
        public static Mesh BookBands()
        {
            var m = new Maker();
            foreach (float y in new[] { 0.055f, 0.10f, 0.655f, 0.70f, 0.945f }) m.Add(AltarModel.Block(BookThick + 0.0022f, 0.0042f, 0.0042f, 0.0012f), new Vector3(0f, (y - 0.5f) * BookTall, 0.0014f), Quaternion.Euler(0f, 180f, 0f), Vector3.one, 1f);
            return m.Finish("Book Bands");
        }

        static readonly string[] flask = { "...#####...", "....#.#....", "....#.#....", "....#.#....", "...#...#...", "..#.....#..", ".#.......#.", "#.#.##.##.#", "#.#######.#", "#.#######.#", ".#.#####.#.", "..#######.." };
        static readonly Color32 gilt = new Color32(236, 190, 82, 255);

        // What's stamped on it in gold: down its spine its title and a flask, facing z at z 0
        public static Mesh BookTitle()
        {
            const string Title = "RECIPES";
            const float Large = 0.00265f;
            var c = new PixelCanvas(13, Mathf.FloorToInt(BookTall / Large));
            System.Action<int, int> dot = (x, y) => Gild(c, x, y);
            // (read downwards, the letters' feet to the left)
            int from = Mathf.RoundToInt(c.height * 0.378f) - PixelCanvas.Width(Title) / 2;
            foreach (Vector2Int p in PixelCanvas.Letters(0, 0, Title)) dot(c.width - 4 - p.y, from + p.x);
            int top = Mathf.RoundToInt(c.height * 0.82f) - flask.Length / 2;
            for (int j = 0; j < flask.Length; j++)
                for (int i = 0; i < flask[j].Length; i++)
                    if (flask[j][i] == '#') dot(1 + i, top + j);
            return Turned(AltarModel.Letters(c, Large, 0.0009f), "Book Title");
        }

        // On its front cover, facing z at z 0
        public static Mesh BookStamp()
        {
            const string Title = "RECIPES";
            var c = new PixelCanvas(80, 100);
            for (int x = 6; x < 74; x++) foreach (int y in new[] { 6, 8, 91, 93 }) Gild(c, x, y);
            for (int y = 6; y < 94; y++) foreach (int x in new[] { 6, 8, 71, 73 }) Gild(c, x, y);
            foreach (Vector2Int p in PixelCanvas.Letters(40 - PixelCanvas.Width(Title) / 2, 26, Title)) Gild(c, p.x, p.y);
            for (int j = 0; j < flask.Length * 2; j++)
                for (int i = 0; i < flask[0].Length * 2; i++)
                    if (flask[j / 2][i / 2] == '#') Gild(c, 29 + i, 46 + j);
            return Turned(AltarModel.Letters(c, FramePixel, 0.0007f), "Book Stamp");
        }

        static void Gild(PixelCanvas c, int x, int y) { c.Mark(x, y, gilt); }

        static Mesh Turned(Mesh mesh, string name)
        {
            var m = new Maker();
            m.Add(mesh, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), Vector3.one, 1f);
            return m.Finish(name);
        }

        // ---- Round things ----

        // A ball of radius 1
        static Mesh Ball(int around, int up)
        {
            var m = new Maker();
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around, b = Mathf.PI * j / up;
                    Vector3 p = new Vector3(Mathf.Sin(b) * Mathf.Sin(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Cos(a));
                    m.v.Add(p);
                    m.n.Add(p);
                    m.uv.Add(new Vector2((float)i / around, (float)j / up));
                    m.c.Add(new Color(1f, 1f, 1f, 0f));
                    if (i == around || j == up) continue;
                    int q = j * (around + 1) + i;
                    m.t.Add(q); m.t.Add(q + around + 1); m.t.Add(q + 1);
                    m.t.Add(q + 1); m.t.Add(q + around + 1); m.t.Add(q + around + 2);
                }
            return m.Finish("Ball");
        }

        // A bar along points, `thick` at each share of the way (its radius)
        static Mesh Tube(Vector3[] p, Func<float, float> thick, bool closed, float tiles)
        {
            const int Sides = 8;
            var m = new Maker();
            Vector3 across = Vector3.zero;
            float along = 0f;
            int rings = closed ? p.Length + 1 : p.Length;
            for (int i = 0; i < rings; i++)
            {
                Vector3 at = p[i % p.Length], next = p[closed ? (i + 1) % p.Length : Mathf.Min(p.Length - 1, i + 1)], before = p[closed ? (i + p.Length - 1) % p.Length : Mathf.Max(0, i - 1)], way = (next - before).normalized;
                if (i > 0) along += (at - p[(i - 1) % p.Length]).magnitude;
                across = (across == Vector3.zero ? Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up) : Vector3.ProjectOnPlane(across, way)).normalized;
                Vector3 other = Vector3.Cross(way, across);
                float r = thick((float)i / (rings - 1));
                for (int k = 0; k <= Sides; k++)
                {
                    float a = k * Mathf.PI * 2f / Sides;
                    Vector3 o = across * Mathf.Cos(a) + other * Mathf.Sin(a);
                    m.v.Add(at + o * r);
                    m.n.Add(o);
                    m.uv.Add(new Vector2((float)k / Sides * 0.5f, along * tiles));
                    m.c.Add(new Color(1f, 1f, 1f, 0f));
                    if (i == rings - 1 || k == Sides) continue;
                    int q = i * (Sides + 1) + k;
                    m.t.Add(q); m.t.Add(q + 1); m.t.Add(q + Sides + 2);
                    m.t.Add(q); m.t.Add(q + Sides + 2); m.t.Add(q + Sides + 1);
                }
            }
            return m.Finish("Bar");
        }

        // Balls that come and go by themselves, one mesh for all of them: the brew's bubbles (their upper half, each with a
        // glint at its top left) and smoke
        public class Balls
        {
            public readonly Mesh mesh = new Mesh { name = "DFUVR Cauldron Balls" };
            readonly Vector3[] vertices, one;

            public Balls(int count, bool bubbles)
            {
                const int Sides = 10;
                int up = bubbles ? 4 : 7;
                var shape = new List<Vector3>();
                var faces = new List<int>();
                for (int j = 0; j <= up; j++)
                    for (int i = 0; i <= Sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / Sides, b = (bubbles ? Mathf.PI / 2f : Mathf.PI) * j / up;
                        shape.Add(new Vector3(Mathf.Sin(b) * Mathf.Sin(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Cos(a)));
                        if (i == Sides || j == up) continue;
                        int q = j * (Sides + 1) + i;
                        faces.AddRange(new[] { q, q + Sides + 1, q + 1, q + 1, q + Sides + 1, q + Sides + 2 });
                    }
                one = shape.ToArray();
                int n = one.Length;
                vertices = new Vector3[count * n];
                var normals = new Vector3[count * n];
                var colours = new Color[count * n];
                var triangles = new int[count * faces.Count];
                Vector3 light = new Vector3(-0.45f, 0.75f, -0.5f).normalized;
                for (int k = 0; k < count; k++)
                {
                    float own = 0.85f + 0.3f * Mathf.Repeat(k * 0.618f, 1f);
                    for (int i = 0; i < n; i++)
                    {
                        normals[k * n + i] = one[i];
                        float shade = own * (bubbles && Vector3.Dot(one[i], light) > 0.93f ? 2.6f : 1f);
                        colours[k * n + i] = new Color(shade, shade, shade, bubbles ? 0.6f : 0f);
                    }
                    for (int i = 0; i < faces.Count; i++) triangles[k * faces.Count + i] = k * n + faces[i];
                }
                mesh.MarkDynamic();
                mesh.vertices = vertices;
                mesh.normals = normals;
                var uv = new Vector2[count * n];
                // (each shows the picture turned its own way)
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(0.5f, 0.5f) + (Vector2)(Quaternion.Euler(0f, 0f, i / n * 77f) * new Vector3(one[i % n].x, one[i % n].y, 0f)) * 0.42f;
                mesh.uv = uv;
                mesh.colors = colours;
                mesh.triangles = triangles;
            }

            public void Set(int k, Vector3 at, float radius, float flat = 1f)
            {
                for (int i = 0; i < one.Length; i++) vertices[k * one.Length + i] = new Vector3(at.x + one[i].x * radius, at.y + one[i].y * radius * flat, at.z + one[i].z * radius);
            }

            public void Done()
            {
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
            }
        }

        // ---- Daggerfall's pictures as things ----

        // A picture standing up as voxels, its middle at the origin, a pixel large as one; with its pixels for painting it
        // small, and what colour it is on the whole
        public class Art
        {
            public Mesh mesh;
            public Material material, lit;
            public int w, h;
            public Color32[] pixels;
            public Color colour;
            // Its size (metres of its larger side) and what one of its pixels is then
            public float Size { get { return Mathf.Lerp(0.050f, 0.064f, Mathf.InverseLerp(9f, 24f, Mathf.Max(w, h))); } }
            public float Scale { get { return Size / Mathf.Max(w, h); } }
        }

        const int MostPixels = 48;
        static readonly Dictionary<long, Art> arts = new Dictionary<long, Art>();

        // One of Daggerfall's own pictures; other: where it isn't one (a mod's item), the picture that's used for it
        public static Art Picture(int archive, int record, int frame = 0, Func<Texture2D> other = null)
        {
            // (an ingredient that's blood is a stain on the ground there: a flask of red instead)
            if (archive == 206 && (record == 33 || record == 34)) { archive = 254; record = 34; }
            long key = (archive * 1000L + record) * 100L + frame;
            Art a;
            if (arts.TryGetValue(key, out a) && a.mesh != null) return a;
            Color32[] pixels = null;
            int w = 0, h = 0;
            try
            {
                Texture2D t = ImageReader.GetTexture(TextureFile.IndexToFileName(archive), record, frame, true);
                if (t != null) { pixels = Panel3D.ReadPixels(t); w = t.width; h = t.height; }
            }
            catch (Exception e) { if (other == null) Plugin.LoggerInstance.LogWarning("Cauldron: no picture " + archive + "/" + record + ": " + e.Message); }
            if (pixels == null && other != null)
                try
                {
                    Texture2D t = other();
                    if (t != null) { pixels = Panel3D.ReadPixels(t); w = t.width; h = t.height; }
                }
                catch (Exception e) { Plugin.LoggerInstance.LogWarning("Cauldron: no picture " + archive + "/" + record + ": " + e.Message); }
            a = Build(pixels, w, h);
            arts[key] = a;
            return a;
        }

        // The flames of a picture of a fire, without the stones it burns between
        public static Art Flame(int archive, int record, int frame)
        {
            long key = -((archive * 1000L + record) * 100L + frame) - 1;
            Art a;
            if (arts.TryGetValue(key, out a) && a.mesh != null) return a;
            Color32[] pixels = null;
            int w = 0, h = 0;
            try
            {
                Texture2D t = ImageReader.GetTexture(TextureFile.IndexToFileName(archive), record, frame, true);
                pixels = Panel3D.ReadPixels(t);
                w = t.width;
                h = t.height;
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 p = pixels[i];
                    float x = (i % w + 0.5f) / w, y = (i / w + 0.5f) / h;
                    // (the embers among the stones are left out, and the sparks high over it)
                    bool flame = p.a > 127 && p.r > 140 && p.r > p.b * 1.35f && y > 0.17f && y < 0.86f && Mathf.Abs(x - 0.54f) < (y < 0.32f ? 0.2f : 0.3f);
                    if (!flame) pixels[i] = new Color32(0, 0, 0, 0);
                }
            }
            catch (Exception e) { Plugin.LoggerInstance.LogWarning("Cauldron: no fire " + archive + "/" + record + ": " + e.Message); }
            return arts[key] = Build(pixels, w, h);
        }

        public static int Frames(int archive, int record)
        {
            try { return Mathf.Max(1, new TextureFile(Path.Combine(DaggerfallUnity.Instance.Arena2Path, TextureFile.IndexToFileName(archive)), FileUsage.UseMemory, true).GetFrameCount(record)); }
            catch (Exception) { return 1; }
        }

        static Art Build(Color32[] pixels, int w, int h)
        {
            // Only what's drawn of it, and no more pixels than Daggerfall's pictures have (a mod's can be large)
            int x0 = w, x1 = -1, y0 = h, y1 = -1;
            for (int i = 0; pixels != null && i < w * h; i++)
            {
                if (pixels[i].a <= 127) continue;
                x0 = Mathf.Min(x0, i % w); x1 = Mathf.Max(x1, i % w);
                y0 = Mathf.Min(y0, i / w); y1 = Mathf.Max(y1, i / w);
            }
            if (x1 < 0)
            {
                pixels = new Color32[36];
                for (int i = 0; i < 36; i++) pixels[i] = new Color32(120, 84, 48, 255);
                w = h = 6;
                x0 = y0 = 0;
                x1 = y1 = 5;
            }
            float step = Mathf.Max(1f, Mathf.Max(x1 - x0 + 1, y1 - y0 + 1) / (float)MostPixels);
            int cw = Mathf.Max(1, Mathf.FloorToInt((x1 - x0 + 1) / step)), ch = Mathf.Max(1, Mathf.FloorToInt((y1 - y0 + 1) / step));
            var p = new Color32[cw * ch];
            Vector3 sum = Vector3.zero;
            float weight = 0f;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    Color32 c = pixels[x0 + (int)((x + 0.5f) * step) + (y0 + (int)((y + 0.5f) * step)) * w];
                    p[x + y * cw] = c;
                    if (c.a <= 127) { p[x + y * cw] = new Color32(0, 0, 0, 0); continue; }
                    // Its strong colours count for more than its greys
                    float most = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), much = 0.05f + (most - Mathf.Min(c.r, Mathf.Min(c.g, c.b))) / 255f;
                    sum += new Vector3(c.r, c.g, c.b) / 255f * much;
                    weight += much;
                }
            sum /= weight;
            var a = new Art { w = cw, h = ch, pixels = p, colour = new Color(sum.x, sum.y, sum.z), mesh = Voxels(p, cw, ch) };
            Texture2D picture = DFArt.SmoothCopy(p, cw, ch, "DFUVR Cauldron Picture", TextureWrapMode.Clamp);
            a.material = new Material(VRShaders.ConsoleStone) { name = "DFUVR Cauldron Picture", mainTexture = picture, renderQueue = StoneBlock.OpaqueQueue, color = Color.white * 1.35f };
            a.lit = new Material(a.material) { color = Color.white * 1.72f };
            return a;
        }

        // The picture three pixels thick, runs of a row joined on its front and back
        static Mesh Voxels(Color32[] p, int w, int h)
        {
            const float Half = 1.5f;
            var m = new Maker();
            Func<int, int, bool> solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && p[y * w + x].a > 127;
            for (int y = 0; y < h; y++)
            {
                float b = y - h / 2f, e = b + 1f, v0 = (float)y / h, v1 = (y + 1f) / h, vm = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    if (!solid(x, y)) continue;
                    float l = x - w / 2f, r = l + 1f;
                    Vector2 u = new Vector2((x + 0.5f) / w, vm);
                    if (!solid(x - 1, y))
                    {
                        int end = x + 1;
                        while (solid(end, y)) end++;
                        float far = end - w / 2f, u0 = (float)x / w, u1 = (float)end / w;
                        m.Quad(Vector3.back, 1.12f, new Vector3(l, b, -Half), new Vector3(l, e, -Half), new Vector3(far, e, -Half), new Vector3(far, b, -Half), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                        m.Quad(Vector3.forward, 1f, new Vector3(l, b, Half), new Vector3(l, e, Half), new Vector3(far, e, Half), new Vector3(far, b, Half), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                        m.Quad(Vector3.left, 0.8f, new Vector3(l, b, -Half), new Vector3(l, e, -Half), new Vector3(l, e, Half), new Vector3(l, b, Half), u, u, u, u);
                    }
                    if (!solid(x + 1, y)) m.Quad(Vector3.right, 0.7f, new Vector3(r, b, -Half), new Vector3(r, e, -Half), new Vector3(r, e, Half), new Vector3(r, b, Half), u, u, u, u);
                    if (!solid(x, y + 1)) m.Quad(Vector3.up, 1f, new Vector3(l, e, -Half), new Vector3(r, e, -Half), new Vector3(r, e, Half), new Vector3(l, e, Half), u, u, u, u);
                    if (!solid(x, y - 1)) m.Quad(Vector3.down, 0.7f, new Vector3(l, b, -Half), new Vector3(r, b, -Half), new Vector3(r, b, Half), new Vector3(l, b, Half), u, u, u, u);
                }
            }
            return m.Finish("Picture");
        }

        // Painted small on a slate, fitted into a box
        public static void Small(PixelCanvas c, int x, int y, int box, Art a, bool faint, bool ink = false)
        {
            float k = Mathf.Max(1f, Mathf.Max(a.w, a.h) / (float)box);
            int w = Mathf.Max(1, Mathf.RoundToInt(a.w / k)), h = Mathf.Max(1, Mathf.RoundToInt(a.h / k)), left = x + (box - w) / 2, top = y + (box - h) / 2;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    Color32 p = a.pixels[Mathf.Min(a.w - 1, (int)((i + 0.5f) * k)) + (a.h - 1 - Mathf.Min(a.h - 1, (int)((j + 0.5f) * k))) * a.w];
                    if (p.a <= 127) continue;
                    // (one that's missing is only sketched, in chalk or in ink)
                    float light = (p.r + p.g + p.b) / 765f;
                    c.Set(left + i, top + j, faint ? Color32.Lerp(c.Get(left + i, top + j), ink ? BookArt.Soft : ChalkArt.Dim, ink ? 0.75f - 0.6f * light : 0.15f + 0.6f * light) : p);
                }
        }
    }
}
