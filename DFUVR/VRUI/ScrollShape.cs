using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // The quest log's parchment scroll (LGBK00I0.IMG) as a solid thing, worked out from its picture: a sheet of paper
    // with the picture's torn edges, a pixel thick, rolled up at the top and the bottom, each roll as round as it's
    // painted with the ends of its rod sticking out, and holes in the lower roll that its keys fill. Heights are
    // metres in front of the panel's face, places art pixels (y down). Managed maths and a Unity mesh only, so it can
    // be tried outside the game.
    public class ScrollShape
    {
        // The paper, just in front of the panel's face, so a fingertip presses as it touches it
        public const float PaperFront = 0.001f, PaperBack = -0.0015f;
        // The rolls and their rods; a key's top stands a chamfer over its roll
        public const float RollFront = 0.015f, RollBack = -0.015f, RodFront = 0.006f, RodBack = -0.006f;
        public static float KeyTop { get { return RollFront + Surface3D.ButtonChamfer; } }

        const byte None = 0, Paper = 1, Roll = 2, Rod = 3;

        // A roll's rows, and its rod's; the rod's ends are left of RodLeft and right of RodRight
        struct RollRows { public int top, bottom, rodTop, rodBottom; }
        static readonly RollRows[] Rolls =
        {
            new RollRows { top = 2, bottom = 17, rodTop = 8, rodBottom = 13 },
            new RollRows { top = 184, bottom = 200, rodTop = 190, rodBottom = 195 },
        };
        const int RodLeft = 3, RodRight = 318;
        // A roll's curve is this many steps an art row
        public const int Steps = 4;

        readonly int width, height;
        readonly byte[] cells;
        readonly bool[] holes;

        // pixels: the picture, bottom row first; keys: the pixels its keys fill (x + y * width, y down)
        public ScrollShape(Color32[] pixels, int width, int height, bool[] keys)
        {
            this.width = width;
            this.height = height;
            cells = new byte[width * height];
            holes = keys;
            for (int y = 0; y < height; y++)
            {
                // A roll is whole from end to end: see-through pixels in it are black paint, not holes
                int first = width, last = -1;
                bool roll = false;
                foreach (RollRows r in Rolls) roll |= y >= r.top && y < r.bottom;
                if (roll)
                    for (int x = 0; x < width; x++)
                        if (pixels[x + (height - 1 - y) * width].a != 0) { first = Mathf.Min(first, x); last = x; }
                for (int x = 0; x < width; x++)
                {
                    if (pixels[x + (height - 1 - y) * width].a == 0 && (x < first || x > last)) continue;
                    byte cell = Paper;
                    foreach (RollRows r in Rolls)
                        if (y >= r.top && y < r.bottom)
                            cell = y >= r.rodTop && y < r.rodBottom && (x < RodLeft || x >= RodRight) ? Rod : Roll;
                    cells[x + y * width] = cell;
                }
            }
        }

        byte Cell(int x, int y)
        {
            return x >= 0 && y >= 0 && x < width && y < height ? cells[x + y * width] : None;
        }

        bool Hole(int x, int y)
        {
            return x >= 0 && y >= 0 && x < width && y < height && holes[x + y * width];
        }

        public bool On(Vector2 art) { return Cell(Mathf.FloorToInt(art.x), Mathf.FloorToInt(art.y)) != None; }

        public bool InHole(Vector2 art) { return Hole(Mathf.FloorToInt(art.x), Mathf.FloorToInt(art.y)); }

        // How far in front of the panel's face the scroll is there (its holes filled), 0 beside it
        public float Front(Vector2 art)
        {
            float front, back;
            Range(Cell(Mathf.FloorToInt(art.x), Mathf.FloorToInt(art.y)), art.y, out front, out back);
            return front;
        }

        // How a cell's front and back lie at a row (whole numbers are the rows' edges)
        static void Range(byte cell, float y, out float front, out float back)
        {
            front = back = 0f;
            if (cell == None) return;
            front = PaperFront;
            back = PaperBack;
            if (cell == Paper) return;
            RollRows r = y <= (Rolls[0].bottom + Rolls[1].top) / 2f ? Rolls[0] : Rolls[1];
            float top = cell == Rod ? r.rodTop : r.top, bottom = cell == Rod ? r.rodBottom : r.bottom;
            float t = Mathf.Clamp((y - (top + bottom) / 2f) / ((bottom - top) / 2f), -1f, 1f), round = Mathf.Sqrt(1f - t * t);
            front = Mathf.Max(front, (cell == Rod ? RodFront : RollFront) * round);
            back = Mathf.Min(back, (cell == Rod ? RodBack : RollBack) * round);
        }

        // Submeshes: the front (the UI texture), the back and edges (the picture alone), the rolls' ends
        public const int FrontFaces = 0, BodyFaces = 1, EndFaces = 2;
        static readonly Color Lit = new Color(0.85f, 0.85f, 0.85f, 1f), Side = new Color(0.72f, 0.72f, 0.72f, 1f),
            Shaded = new Color(0.55f, 0.55f, 0.55f, 1f), Behind = new Color(0.8f, 0.8f, 0.8f, 1f);

        struct Run { public int from, to; public byte cell; public bool hole; }

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };
        Vector3 origin;
        Vector2 pixel, uvOrigin, uvPixel;

        // Builds the scroll. origin: the picture's top left corner on the panel's face; pixel: an art pixel's step
        // right and down from there (y up, so down is less); uvs the same way in the UI texture
        public void Build(Mesh mesh, Vector3 origin, Vector2 pixel, Vector2 uvOrigin, Vector2 uvPixel)
        {
            this.origin = origin;
            this.pixel = pixel;
            this.uvOrigin = uvOrigin;
            this.uvPixel = uvPixel;
            vertices.Clear(); uvs.Clear(); colors.Clear();
            foreach (List<int> list in triangles) list.Clear();

            List<Run> above = new List<Run>();
            for (int y = 0; y <= height; y++)
            {
                List<Run> runs = Runs(y);
                Ledges(above, runs, y);
                above = runs;
                bool curved = false;
                foreach (Run r in runs) curved |= r.cell == Roll || r.cell == Rod;
                int steps = curved ? Steps : 1;
                for (int s = 0; s < steps; s++)
                    Row(runs, y + s / (float)steps, y + (s + 1) / (float)steps);
            }

            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++) mesh.SetTriangles(triangles[i], i, false);
            mesh.RecalculateBounds();
        }

        // A row's stretches of one kind, the empty ones too
        List<Run> Runs(int y)
        {
            var runs = new List<Run>();
            for (int x = 0; x < width;)
            {
                Run r = new Run { from = x, cell = Cell(x, y), hole = Hole(x, y) };
                while (x < width && Cell(x, y) == r.cell && Hole(x, y) == r.hole) x++;
                r.to = x;
                runs.Add(r);
            }
            return runs;
        }

        // A run's front and back at a row's edge: a hole's front is the panel's face, where its key bottoms out
        static void RunRange(Run r, float y, out float front, out float back)
        {
            Range(r.cell, y, out front, out back);
            if (r.hole) front = 0f;
        }

        void Row(List<Run> runs, float y0, float y1)
        {
            float f0, b0, f1, b1;
            for (int i = 0; i < runs.Count; i++)
            {
                Run r = runs[i];
                if (r.cell != None)
                {
                    RunRange(r, y0, out f0, out b0);
                    RunRange(r, y1, out f1, out b1);
                    if (!r.hole)
                        Quad(FrontFaces, At(r.from, y0, f0), At(r.to, y0, f0), At(r.to, y1, f1), At(r.from, y1, f1), Color.white,
                            UI(r.from, y0), UI(r.to, y0), UI(r.to, y1), UI(r.from, y1), Vector3.back);
                    Quad(BodyFaces, At(r.from, y0, b0), At(r.to, y0, b0), At(r.to, y1, b1), At(r.from, y1, b1), Behind,
                        Body(r.from, y0), Body(r.to, y0), Body(r.to, y1), Body(r.from, y1), Vector3.forward);
                }
                Run next = i + 1 < runs.Count ? runs[i + 1] : new Run { from = width, to = width };
                if (i == 0) Walls(new Run(), r, r.from, y0, y1);
                Walls(r, next, r.to, y0, y1);
            }
        }

        // The upright edges between two runs beside each other, where one stands out past the other
        void Walls(Run left, Run right, int x, float y0, float y1)
        {
            float lf0, lb0, lf1, lb1, rf0, rb0, rf1, rb1;
            RunRange(left, y0, out lf0, out lb0); RunRange(left, y1, out lf1, out lb1);
            RunRange(right, y0, out rf0, out rb0); RunRange(right, y1, out rf1, out rb1);
            if (left.cell == None && right.cell == None) return;
            if (left.cell == None) { Wall(right, x, false, y0, y1, rb0, rf0, rb1, rf1); return; }
            if (right.cell == None) { Wall(left, x, true, y0, y1, lb0, lf0, lb1, lf1); return; }
            if (lf0 + lf1 > rf0 + rf1 + 1e-6f) Wall(left, x, true, y0, y1, Mathf.Min(rf0, lf0), lf0, Mathf.Min(rf1, lf1), lf1);
            else if (rf0 + rf1 > lf0 + lf1 + 1e-6f) Wall(right, x, false, y0, y1, Mathf.Min(lf0, rf0), rf0, Mathf.Min(lf1, rf1), rf1);
            if (lb0 + lb1 < rb0 + rb1 - 1e-6f) Wall(left, x, true, y0, y1, lb0, Mathf.Max(rb0, lb0), lb1, Mathf.Max(rb1, lb1));
            else if (rb0 + rb1 < lb0 + lb1 - 1e-6f) Wall(right, x, false, y0, y1, rb0, Mathf.Max(lb0, rb0), rb1, Mathf.Max(lb1, rb1));
        }

        // Part of a run's end at x, from behind to in front at each edge: a roll's shows its coiled paper
        void Wall(Run of, int x, bool right, float y0, float y1, float back0, float front0, float back1, float front1)
        {
            Vector3 outward = right ? Vector3.right : Vector3.left;
            Vector3 a = At(x, y0, back0), b = At(x, y0, front0), c = At(x, y1, front1), d = At(x, y1, back1);
            Color shade = right ? Lit : Side;
            if (of.cell == Roll && !of.hole)
                Quad(EndFaces, a, b, c, d, shade, End(y0, back0), End(y0, front0), End(y1, front1), End(y1, back1), outward);
            else
            {
                float inside = right ? x - 0.5f : x + 0.5f;
                Quad(BodyFaces, a, b, c, d, shade, Body(inside, y0), Body(inside, y0), Body(inside, y1), Body(inside, y1), outward);
            }
        }

        // The level edges between two rows, where a run of one stands out past what's in the other
        void Ledges(List<Run> above, List<Run> below, int y)
        {
            int i = 0, j = 0;
            for (int x = 0; x < width;)
            {
                while (i < above.Count && above[i].to <= x) i++;
                while (j < below.Count && below[j].to <= x) j++;
                Run up = i < above.Count ? above[i] : new Run { from = x, to = width }, down = j < below.Count ? below[j] : new Run { from = x, to = width };
                int to = Mathf.Min(up.to, down.to);
                float uf, ub, df, db;
                RunRange(up, y, out uf, out ub);
                RunRange(down, y, out df, out db);
                if (up.cell == None && down.cell != None) Ledge(x, to, y, true, db, df);
                else if (down.cell == None && up.cell != None) Ledge(x, to, y, false, ub, uf);
                else if (up.cell != None)
                {
                    if (uf > df + 1e-6f) Ledge(x, to, y, false, Mathf.Max(ub, df), uf);
                    else if (df > uf + 1e-6f) Ledge(x, to, y, true, Mathf.Max(db, uf), df);
                    if (ub < db - 1e-6f) Ledge(x, to, y, false, ub, Mathf.Min(uf, db));
                    else if (db < ub - 1e-6f) Ledge(x, to, y, true, db, Mathf.Min(df, ub));
                }
                x = to;
            }
        }

        // up: the edge of the run below the line, facing up; else of the one above it, facing down
        void Ledge(int from, int to, int y, bool up, float back, float front)
        {
            float inside = up ? y + 0.5f : y - 0.5f;
            Quad(BodyFaces, At(from, y, back), At(to, y, back), At(to, y, front), At(from, y, front), up ? Lit : Shaded,
                Body(from, inside), Body(to, inside), Body(to, inside), Body(from, inside), up ? Vector3.up : Vector3.down);
        }

        Vector3 At(float x, float y, float height)
        {
            return new Vector3(origin.x + x * pixel.x, origin.y + y * pixel.y, origin.z - height);
        }

        Vector2 UI(float x, float y) { return new Vector2(uvOrigin.x + x * uvPixel.x, uvOrigin.y + y * uvPixel.y); }

        Vector2 Body(float x, float y) { return new Vector2(x / width, 1f - y / height); }

        // Across a roll's end: from its back to its front, and from its bottom to its top
        static Vector2 End(float y, float height)
        {
            RollRows r = y <= (Rolls[0].bottom + Rolls[1].top) / 2f ? Rolls[0] : Rolls[1];
            return new Vector2(Mathf.InverseLerp(RollBack, RollFront, height), 1f - Mathf.InverseLerp(r.top, r.bottom, y));
        }

        void Quad(int submesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color shade, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 outward)
        {
            int v = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
            for (int i = 0; i < 4; i++) colors.Add(shade);
            Vector3 normal = Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a);
            bool facing = Vector3.Dot(normal, outward) > 0f;
            List<int> list = triangles[submesh];
            list.Add(v); list.Add(facing ? v + 1 : v + 2); list.Add(facing ? v + 2 : v + 1);
            list.Add(v); list.Add(facing ? v + 2 : v + 3); list.Add(facing ? v + 3 : v + 2);
        }

        // The picture for the scroll's back and edges (bottom row first): its writing and buttons aren't on the back, so
        // the lower roll there is the upper one's paper, upside down
        public static Color32[] BodyPicture(Color32[] pixels, int width, int height)
        {
            Color32[] body = (Color32[])pixels.Clone();
            RollRows upper = Rolls[0], lower = Rolls[1];
            for (int y = lower.top; y < lower.bottom; y++)
            {
                int from = Mathf.RoundToInt(Mathf.Lerp(upper.bottom - 1, upper.top, (y - lower.top) / (float)(lower.bottom - 1 - lower.top)));
                int first = 0, last = width - 1;
                while (first < last && pixels[first + (height - 1 - from) * width].a == 0) first++;
                while (last > first && pixels[last + (height - 1 - from) * width].a == 0) last--;
                for (int x = 0; x < width; x++)
                    body[x + (height - 1 - y) * width] = pixels[Mathf.Clamp(x, first, last) + (height - 1 - from) * width];
            }
            return body;
        }

        // A roll's end: its paper coiled round the rod, in the parchment's colours
        public const int EndSize = 24;
        public static Color32[] EndPicture()
        {
            Color32 light = new Color32(160, 118, 74, 255), mid = new Color32(129, 79, 48, 255), dark = new Color32(74, 50, 30, 255), rod = new Color32(74, 39, 27, 255);
            Color32[] pixels = new Color32[EndSize * EndSize];
            for (int y = 0; y < EndSize; y++)
                for (int x = 0; x < EndSize; x++)
                {
                    float dx = (x + 0.5f) / EndSize * 2f - 1f, dy = (y + 0.5f) / EndSize * 2f - 1f;
                    float out_ = Mathf.Sqrt(dx * dx + dy * dy), turn = Mathf.Atan2(dy, dx) / (2f * Mathf.PI);
                    float coil = Mathf.Repeat(out_ * 4.5f - turn, 1f);
                    pixels[x + y * EndSize] = out_ < 0.3f ? rod : coil < 0.35f ? dark : coil < 0.6f ? mid : light;
                }
            return pixels;
        }
    }
}
