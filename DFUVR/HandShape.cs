using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace DFUVR
{
    // What one pose of the drawn hand collides as (HandContact): its own mesh, in two forms worked out from the
    // model's triangles when it's loaded (HandModel), in the model's space.
    //   - points: the mesh's corners, and points spread over its faces PointSpacing apart. The menus are boxes, so
    //     these are all it takes to stop the hand where its skin meets one (PanelContact).
    //   - capsules: thin ones filling the palm and each finger to within CoverTolerance of the skin, for the
    //     world's colliders, which Physics can only sweep such shapes against. They're fitted on a worker thread
    //     (a few tenths of a second a pose); until then one capsule round the pose's bounds stands in.
    // Only managed maths here, so the worker thread and the offline checks can run it.
    public class HandShape
    {
        public struct Capsule
        {
            public Vector3 a, b;
            public float radius;
        }

        const float PointSpacing = 0.006f;
        const float CoverTolerance = 0.0025f;
        const float FitSpacing = 0.008f, CornerRadius = 0.004f;
        // Capsules filling the hand, and with the thin ones out to its corners
        const int MaxCapsules = 20, MaxWithCorners = 48;
        // The pointing finger: the part of it counted as the finger (from the tip back), and the part whose
        // lowest point is how deep a poke is
        const float FingerLength = 0.05f, FingerRadius = 0.02f, TipLength = 0.022f;

        public Vector3[] points;
        // Points on the pointing finger (only the pointing pose has any)
        public bool[] finger;
        // The fingertip's points
        public Vector3[] tipPoints = new Vector3[0];
        public volatile Capsule[] capsules;
        // The middle of the pose, inside the palm, and the radius round it that holds every point
        public Vector3 centre;
        public float radius;

        // A plain ball, for a hand without a model
        public static HandShape Ball(float radius)
        {
            var points = new List<Vector3>();
            const int Count = 200;
            for (int i = 0; i < Count; i++)
            {
                // Spread evenly along a spiral from pole to pole
                float y = 1f - 2f * (i + 0.5f) / Count, ring = Mathf.Sqrt(1f - y * y), turn = i * 2.39996323f;
                points.Add(new Vector3(Mathf.Cos(turn) * ring, y, Mathf.Sin(turn) * ring) * radius);
            }
            return new HandShape
            {
                points = points.ToArray(),
                finger = new bool[points.Count],
                centre = Vector3.zero,
                radius = radius,
                capsules = new[] { new Capsule { radius = radius } },
            };
        }

        // A mesh's shape. vertices: three to a triangle, wound as their normals face out; tip: the pointing
        // finger's tip when this is the pointing pose
        public static HandShape FromTriangles(Vector3[] vertices, Vector3? tip, bool background)
        {
            var shape = new HandShape();
            Vector3 min = vertices[0], max = vertices[0];
            foreach (Vector3 v in vertices)
            {
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
            shape.capsules = new[] { RoundBounds(min, max) };

            List<Vector3> normals;
            List<Vector3> points = Spread(vertices, out normals);
            shape.points = points.ToArray();
            shape.centre = Vector3.zero;
            foreach (Vector3 p in points) shape.centre += p;
            shape.centre /= points.Count;
            foreach (Vector3 p in points)
                shape.radius = Mathf.Max(shape.radius, (p - shape.centre).magnitude);

            shape.finger = new bool[points.Count];
            if (tip.HasValue)
                shape.FindFinger(tip.Value);

            Vector3[] outward = normals.ToArray();
            if (background)
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    // Without them the stand-in stays
                    try { shape.capsules = Fit(shape.points, outward); }
                    catch (System.Exception) { }
                });
            else
                shape.capsules = Fit(shape.points, outward);
            return shape;
        }

        static Capsule RoundBounds(Vector3 min, Vector3 max)
        {
            Vector3 centre = (min + max) * 0.5f, extents = (max - min) * 0.5f;
            int longest = extents.x >= extents.y && extents.x >= extents.z ? 0 : extents.y >= extents.z ? 1 : 2;
            float radius = Mathf.Clamp(Mathf.Max(extents[(longest + 1) % 3], extents[(longest + 2) % 3]), 0.025f, 0.05f);
            Vector3 axis = Vector3.zero;
            axis[longest] = Mathf.Max(0f, extents[longest] - radius);
            return new Capsule { a = centre - axis, b = centre + axis, radius = radius };
        }

        // The mesh's corners, then points over its faces no nearer each other than most of PointSpacing, with
        // the normal of the face each is on (zero for corners, which have several)
        static List<Vector3> Spread(Vector3[] vertices, out List<Vector3> normals)
        {
            var points = new List<Vector3>();
            var grid = new Grid(points, PointSpacing);
            normals = new List<Vector3>();
            foreach (Vector3 v in vertices)
                if (!grid.Near(v, 0.0001f))
                {
                    grid.Add(v);
                    normals.Add(Vector3.zero);
                }
            for (int t = 0; t + 2 < vertices.Length; t += 3)
            {
                Vector3 a = vertices[t], ab = vertices[t + 1] - a, ac = vertices[t + 2] - a;
                Vector3 normal = Vector3.Cross(ab, ac);
                if (normal.sqrMagnitude < 1e-14f) continue;
                normal = normal.normalized;
                float longest = Mathf.Max(ab.magnitude, Mathf.Max(ac.magnitude, (ac - ab).magnitude));
                int n = Mathf.Max(1, (int)System.Math.Ceiling(longest / (PointSpacing * 0.5f)));
                for (int i = 0; i <= n; i++)
                    for (int j = 0; i + j <= n; j++)
                    {
                        Vector3 p = a + ab * ((float)i / n) + ac * ((float)j / n);
                        if (grid.Near(p, PointSpacing * 0.8f)) continue;
                        grid.Add(p);
                        normals.Add(normal);
                    }
            }
            return points;
        }

        // Points sorted into cells, to find the ones near a place quickly
        class Grid
        {
            readonly float cell;
            readonly List<Vector3> points;
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();

            public Grid(List<Vector3> points, float cell) { this.points = points; this.cell = cell; }

            int Cell(float v) { return (int)System.Math.Floor(v / cell); }
            static long Key(int x, int y, int z) { return ((long)(x + 4096) << 40) | ((long)(y + 4096) << 20) | (long)(z + 4096); }

            public void Add(Vector3 p)
            {
                long key = Key(Cell(p.x), Cell(p.y), Cell(p.z));
                List<int> list;
                if (!cells.TryGetValue(key, out list)) cells[key] = list = new List<int>();
                list.Add(points.Count);
                points.Add(p);
            }

            // Any point nearer than distance (at most a cell)
            public bool Near(Vector3 p, float distance)
            {
                int cx = Cell(p.x), cy = Cell(p.y), cz = Cell(p.z);
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int y = cy - 1; y <= cy + 1; y++)
                        for (int z = cz - 1; z <= cz + 1; z++)
                        {
                            List<int> list;
                            if (!cells.TryGetValue(Key(x, y, z), out list)) continue;
                            foreach (int i in list)
                                if ((points[i] - p).sqrMagnitude < distance * distance) return true;
                        }
                return false;
            }
        }

        void FindFinger(Vector3 tip)
        {
            // The finger's own direction: from the middle of it back to the tip
            Vector3 forward = (tip - centre).normalized, middle = Vector3.zero;
            int count = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                middle = Vector3.zero;
                count = 0;
                foreach (Vector3 p in points)
                {
                    float back = Vector3.Dot(tip - p, forward);
                    if (back < 0.015f || back > FingerLength || (p - tip + forward * back).magnitude > FingerRadius) continue;
                    middle += p;
                    count++;
                }
                if (count > 0) forward = (tip - middle / count).normalized;
            }
            var end = new List<Vector3>();
            for (int i = 0; i < points.Length; i++)
            {
                float back = Vector3.Dot(tip - points[i], forward);
                if (back > FingerLength || (points[i] - tip + forward * back).magnitude > FingerRadius) continue;
                finger[i] = true;
                if (back <= TipLength) end.Add(points[i]);
            }
            tipPoints = end.ToArray();
        }

        // Capsules filling the mesh. First the biggest ball touching the skin from inside at each face point
        // (shrunk until no other point is in it): their middles lie along the fingers' and the palm's insides.
        // Then capsules between pairs of those, as thick as the thinner ball and nowhere sticking out of the
        // skin, the one covering the most skin not covered yet each time. Last, thin ones out to the mesh's
        // corners that still stand out of those (fingertips, knuckles).
        static Capsule[] Fit(Vector3[] all, Vector3[] allNormals)
        {
            // Coarser points do for this
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var grid = new Grid(points, FitSpacing);
            for (int i = 0; i < all.Length; i++)
            {
                if (allNormals[i] == Vector3.zero || grid.Near(all[i], FitSpacing)) continue;
                grid.Add(all[i]);
                normals.Add(allNormals[i]);
            }
            Vector3[] skin = points.ToArray();
            int count = skin.Length;
            var centres = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i < count; i++)
            {
                Vector3 n = normals[i];
                float r = 0.04f;
                for (int step = 0; step < 12; step++)
                {
                    Vector3 c = skin[i] - n * r;
                    int nearest;
                    float distance = Distance(all, c, out nearest);
                    if (distance >= r - 0.0003f) break;
                    Vector3 to = skin[i] - all[nearest];
                    float along = Vector3.Dot(n, to);
                    if (along < 1e-6f) break;
                    r = Mathf.Min(r * 0.99f, to.sqrMagnitude / (2f * along));
                }
                if (r < 0.005f || r >= 0.039f) continue;
                centres.Add(skin[i] - n * r);
                radii.Add(r);
            }
            // Thinned out, the biggest first
            int[] order = new int[centres.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort(order, (x, y) => radii[y] != radii[x] ? radii[y].CompareTo(radii[x]) : x.CompareTo(y));
            var ball = new List<Vector3>();
            var size = new List<float>();
            foreach (int i in order)
            {
                bool taken = false;
                for (int k = 0; k < ball.Count && !taken; k++)
                    taken = (ball[k] - centres[i]).sqrMagnitude < Sqr(size[k] * 0.6f);
                if (taken) continue;
                ball.Add(centres[i]);
                size.Add(radii[i]);
            }

            var candidates = new List<Capsule>();
            var covers = new List<int[]>();
            var hit = new List<int>();
            for (int i = 0; i < ball.Count; i++)
                for (int j = i; j < ball.Count; j++)
                {
                    float r = Mathf.Min(size[i], size[j]);
                    if (Mathf.Max(size[i], size[j]) > r * 1.35f || (ball[i] - ball[j]).sqrMagnitude > 0.1f * 0.1f) continue;
                    var capsule = new Capsule { a = ball[i], b = ball[j], radius = r };
                    if (i != j && (!Inside(skin, capsule) || !Inside(all, capsule))) continue;
                    hit.Clear();
                    for (int k = 0; k < count; k++)
                        if (DistanceTo(capsule, skin[k]) <= r + CoverTolerance) hit.Add(k);
                    candidates.Add(capsule);
                    covers.Add(hit.ToArray());
                }

            bool[] covered = new bool[count];
            var chosen = new List<Capsule>();
            while (chosen.Count < MaxCapsules)
            {
                int best = -1, most = count / 80;   // not worth a capsule for less skin than this
                for (int c = 0; c < candidates.Count; c++)
                {
                    if (covers[c].Length <= most) continue;
                    int fresh = 0;
                    foreach (int k in covers[c]) if (!covered[k]) fresh++;
                    if (fresh > most) { most = fresh; best = c; }
                }
                if (best < 0) break;
                chosen.Add(candidates[best]);
                foreach (int k in covers[best]) covered[k] = true;
            }
            if (chosen.Count == 0) throw new System.InvalidOperationException("no capsules fit the hand");

            int bulk = chosen.Count;
            while (chosen.Count < MaxWithCorners)
            {
                int corner = -1, from = -1;
                float furthest = CoverTolerance;
                for (int i = 0; i < all.Length; i++)
                {
                    if (allNormals[i] != Vector3.zero) continue;
                    float nearest = float.MaxValue;
                    int its = -1;
                    for (int c = 0; c < chosen.Count; c++)
                    {
                        float distance = DistanceTo(chosen[c], all[i]) - chosen[c].radius;
                        if (distance < nearest) nearest = distance;
                        if (c < bulk && (its < 0 || distance < DistanceTo(chosen[its], all[i]) - chosen[its].radius)) its = c;
                    }
                    if (nearest > furthest) { furthest = nearest; corner = i; from = its; }
                }
                if (corner < 0) break;
                Vector3 inner = Closest(chosen[from], all[corner]);
                Vector3 outward = (all[corner] - inner).normalized;
                chosen.Add(new Capsule { a = all[corner] - outward * CornerRadius, b = inner, radius = CornerRadius });
            }
            return chosen.ToArray();
        }

        static float Sqr(float v) { return v * v; }

        static float Distance(Vector3[] points, Vector3 to, out int nearest)
        {
            float best = float.MaxValue;
            nearest = -1;
            for (int i = 0; i < points.Length; i++)
            {
                float x = points[i].x - to.x, y = points[i].y - to.y, z = points[i].z - to.z;
                float d = x * x + y * y + z * z;
                if (d < best) { best = d; nearest = i; }
            }
            return Mathf.Sqrt(best);
        }

        // Nowhere does the capsule stick out of the skin more than a millimetre
        static bool Inside(Vector3[] points, Capsule c)
        {
            int nearest;
            int steps = Mathf.Max(2, (int)((c.b - c.a).magnitude / 0.012f) + 1);
            if (Distance(points, (c.a + c.b) * 0.5f, out nearest) < c.radius - 0.001f) return false;
            for (int i = 1; i < steps; i++)
                if (Distance(points, c.a + (c.b - c.a) * ((float)i / steps), out nearest) < c.radius - 0.001f) return false;
            return true;
        }

        public static float DistanceTo(Capsule c, Vector3 p)
        {
            return (p - Closest(c, p)).magnitude;
        }

        static Vector3 Closest(Capsule c, Vector3 p)
        {
            Vector3 axis = c.b - c.a;
            float length = axis.sqrMagnitude;
            return c.a + axis * (length > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - c.a, axis) / length) : 0f);
        }
    }
}
