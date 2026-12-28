using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // Closes the hand model round the edge of a menu it carries (PanelGrip), at whatever angle the hand holds it: the
    // fingers bend until they lie behind the menu and the thumb is laid along its front.
    //   It bends the model's half-closed grab pose. Nothing of the model is in here: its fingers and thumb are found by
    // how its corners hang together (Create): rings of corners across the fingers at the knuckles, the two joints and
    // the tips, four corner pairs (outer and inner skin) to a ring, and across the thumb at its root, joint and tip.
    //   On the automap's console (AutomapConsole) the thumb lies on a thumbstick instead, and goes along with it (Thumb).
    //   Everything is worked out as a right hand: fingers along -Z, thumb's side up (+Y), the palm facing +X. A left
    // hand is mirrored on the way in and out.
    public class HandGrasp
    {
        const int Knuckle = 0, Middle = 1, End = 2, Tip = 3;

        // One side of a finger: a corner pair at each ring
        class Column
        {
            public readonly int[] outer = new int[4], inner = new int[4];
            public float y;
            public readonly Vector2[] joints = new Vector2[3];   // x and z
            public readonly float[] rest = new float[3];         // how far each is bent in the grab pose (radians)
            public readonly float[] bend = new float[3];
        }

        // Finger bends tried (degrees): the knuckle, the middle joint (the end joint follows it)
        const float KnuckleFrom = -5f, KnuckleTo = 100f, KnuckleStep = 5f, MiddleFrom = 8f, MiddleTo = 110f, MiddleStep = 6f;
        // A finger's two sides bend nearly alike (degrees either way from their middle)
        const float Twist = 16f;
        // The menu's edge goes through here in the palm, and the palm may give this much round it
        static readonly Vector3 Crease = new Vector3(0f, -0.012f, -0.061f);
        const float PalmGive = 0.006f;
        // The thumb: where the ball of it turns, how far above the menu its root, joint and tip are, how far it leans
        // along the edge from straight in over the menu (degrees), and how much it stretches out
        static readonly Vector3 ThumbBall = new Vector3(0.010f, 0.014f, -0.012f);
        const float RootHeight = 0.010f, JointHeight = 0.009f, TipHeight = 0.005f, ThumbLean = 30f, ThumbReach = 1.15f;
        // How far from square to the menu's edge the hand can hold it (degrees): pitched (the fingers up or down along
        // the edge), turned about the edge, and turned in the menu's plane
        const float MaxPitch = 60f, MaxTurn = 35f, MaxRoll = 40f;

        readonly bool right;
        readonly int[] corner;        // which place each of the mesh's vertices is at
        readonly Vector3[] places;
        readonly List<int> palm = new List<int>();   // the triangles that stay put, three places each
        readonly Column[] columns = new Column[4];
        int[] root, joint, tip;       // the thumb's rings

        HandGrasp(int[] corner, Vector3[] places, bool right)
        {
            this.corner = corner;
            this.places = places;
            this.right = right;
        }

        static Vector3 Mirror(Vector3 p, bool right) { return right ? p : new Vector3(-p.x, p.y, p.z); }

        #region Finding the fingers

        // vertices: the grab pose's, three to a triangle. Null when they aren't a hand built like the one this knows.
        public static HandGrasp Create(Vector3[] vertices, bool right)
        {
            var index = new Dictionary<Vector3Int, int>();
            var places = new List<Vector3>();
            var corner = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = Mirror(vertices[i], right);
                Vector3Int key = Vector3Int.RoundToInt(p * 1e5f);
                int found;
                if (!index.TryGetValue(key, out found))
                {
                    index[key] = found = places.Count;
                    places.Add(p);
                }
                corner[i] = found;
            }
            if (places.Count == 0) return null;
            var grasp = new HandGrasp(corner, places.ToArray(), right);
            return grasp.Find() ? grasp : null;
        }

        bool Find()
        {
            var near = new HashSet<int>[places.Length];
            for (int i = 0; i < near.Length; i++) near[i] = new HashSet<int>();
            for (int i = 0; i + 2 < corner.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    near[corner[i + k]].Add(corner[i + (k + 1) % 3]);
                    near[corner[i + k]].Add(corner[i + (k + 2) % 3]);
                }

            // The thumb stands out furthest in front of the palm: that, and what hangs together with it beyond its root
            const float ThumbFrom = -0.058f;
            int start = 0;
            for (int i = 1; i < places.Length; i++)
                if (places[i].x > places[start].x) start = i;
            if (places[start].z > ThumbFrom) return false;
            var thumb = new HashSet<int> { start };
            var open = new Queue<int>(thumb);
            while (open.Count > 0)
                foreach (int n in near[open.Dequeue()])
                    if (places[n].z < ThumbFrom && thumb.Add(n)) open.Enqueue(n);
            if (thumb.Count != 8) return false;
            var order = new List<int>(thumb);
            order.Sort((a, b) => places[a].z.CompareTo(places[b].z));
            tip = order.GetRange(0, 4).ToArray();
            joint = order.GetRange(4, 4).ToArray();
            HashSet<int> roots = Beyond(near, new HashSet<int>(joint), thumb);
            if (roots.Count != 4) return false;
            root = new List<int>(roots).ToArray();

            // The fingers curl back towards the palm: their tips are in front of it, short of the rings behind them (the
            // little finger's end is nearer the wrist). From there back, ring by ring.
            var ring = new HashSet<int>();
            for (int i = 0; i < places.Length; i++)
            {
                Vector3 p = places[i];
                if (!thumb.Contains(i) && p.x > 0.018f && p.z < -0.07f && p.z + 0.14f * p.y > -0.085f) ring.Add(i);
            }
            var seen = new HashSet<int>(thumb);
            for (int c = 0; c < 4; c++) columns[c] = new Column();
            var curl = new Vector2(0.010f, -0.082f);   // what they curl round (x and z)
            for (int r = Tip; r >= Knuckle; r--)
            {
                if (ring.Count != 8) return false;
                seen.UnionWith(ring);
                var across = new List<int>(ring);
                across.Sort((a, b) => places[b].y.CompareTo(places[a].y));
                for (int c = 0; c < 4; c++)
                {
                    int a = across[c * 2], b = across[c * 2 + 1];
                    bool outer = (Flat(places[a]) - curl).sqrMagnitude > (Flat(places[b]) - curl).sqrMagnitude;
                    columns[c].outer[r] = outer ? a : b;
                    columns[c].inner[r] = outer ? b : a;
                }
                if (r > Knuckle) ring = Beyond(near, ring, seen);
            }
            foreach (Column c in columns)
            {
                float before = 0f;
                for (int r = 0; r < 4; r++) c.y += (places[c.outer[r]].y + places[c.inner[r]].y) / 8f;
                for (int r = 0; r < 3; r++)
                {
                    c.joints[r] = (Flat(places[c.outer[r]]) + Flat(places[c.inner[r]])) / 2f;
                    Vector2 bone = Flat(places[c.outer[r + 1]]) - Flat(places[c.outer[r]]);
                    float angle = Mathf.Atan2(bone.x, -bone.y);
                    c.rest[r] = angle - before;
                    before = angle;
                }
            }

            // What's left is the palm
            var moving = new HashSet<int>(thumb);
            moving.UnionWith(root);
            foreach (Column c in columns)
                for (int r = Middle; r <= Tip; r++) { moving.Add(c.outer[r]); moving.Add(c.inner[r]); }
            for (int i = 0; i + 2 < corner.Length; i += 3)
                if (!moving.Contains(corner[i]) && !moving.Contains(corner[i + 1]) && !moving.Contains(corner[i + 2]))
                    for (int k = 0; k < 3; k++) palm.Add(corner[i + k]);
            return palm.Count > 0;
        }

        static HashSet<int> Beyond(HashSet<int>[] near, HashSet<int> ring, HashSet<int> seen)
        {
            var next = new HashSet<int>();
            foreach (int i in ring)
                foreach (int n in near[i])
                    if (!ring.Contains(n) && !seen.Contains(n)) next.Add(n);
            return next;
        }

        #endregion

        static Vector2 Flat(Vector3 p) { return new Vector2(p.x, p.z); }

        // The menu in the hand's space: into it, along its edge and out of its face on the thumb's side; a point on
        // its edge midway between its faces, and half its thickness
        Vector3 into, along, face, edge;
        float half;

        // The hand's vertices closed round a menu this thick (metres, like all the model's).
        //   hand: its rotation from square to the menu's edge (palm against it, thumb's side up along it, thumb in
        //   front), brought within what it can hold; at: where the edge's middle is in the hand, in the model's space
        //   console: the automap's console, whose sides can also lie along the fingers (OnConsole)
        public Vector3[] Fit(ref Quaternion hand, float thickness, out Vector3 at, bool console = false)
        {
            Quaternion turn = right ? hand : Mirror(hand);
            turn = console ? OnConsole(turn) : Within(turn);
            hand = right ? turn : Mirror(turn);
            Quaternion back = Quaternion.Inverse(turn);
            into = back * Vector3.right;
            along = back * Vector3.up;
            face = back * Vector3.forward;
            half = thickness / 2f;

            // Out from the crease of the palm until the palm only gives a little
            edge = Crease;
            // Along the fingers it lies on the index finger, under the thumb, not between the fingers
            if (console) edge.y += UnderThumb * Mathf.InverseLerp(45f, 85f, Pitch(turn));
            float reach = float.NegativeInfinity;
            const int Steps = 10;
            for (int t = 0; t < palm.Count; t += 3)
            {
                Vector3 a = places[palm[t]] - edge, ab = (places[palm[t + 1]] - places[palm[t]]) / Steps, ac = (places[palm[t + 2]] - places[palm[t]]) / Steps;
                for (int i = 0; i <= Steps; i++)
                    for (int j = 0; i + j <= Steps; j++)
                    {
                        Vector3 p = a + ab * i + ac * j;
                        if (Mathf.Abs(Vector3.Dot(p, face)) < half && Mathf.Abs(Vector3.Dot(p, along)) < 0.06f)
                            reach = Mathf.Max(reach, Vector3.Dot(p, into));
                    }
            }
            if (!float.IsNegativeInfinity(reach)) edge += into * (reach - PalmGive);

            var moved = (Vector3[])places.Clone();
            foreach (Column c in columns) Close(c);
            for (int c = 0; c < 4; c += 2)
                for (int k = 0; k < 3; k++)
                {
                    float middle = (columns[c].bend[k] + columns[c + 1].bend[k]) / 2f, twist = Twist * Mathf.Deg2Rad;
                    columns[c].bend[k] = Mathf.Clamp(columns[c].bend[k], middle - twist, middle + twist);
                    columns[c + 1].bend[k] = Mathf.Clamp(columns[c + 1].bend[k], middle - twist, middle + twist);
                }
            foreach (Column c in columns)
                for (int r = 0; r < 4; r++)
                {
                    Put(moved, c.outer[r], Bent(c, c.outer[r], r));
                    Put(moved, c.inner[r], Bent(c, c.inner[r], r));
                }
            LayThumb(moved);

            at = Mirror(edge, right);
            closed = moved;
            return Vertices(moved);
        }

        Vector3[] Vertices(Vector3[] moved)
        {
            var vertices = new Vector3[corner.Length];
            for (int i = 0; i < vertices.Length; i++) vertices[i] = Mirror(moved[corner[i]], right);
            return vertices;
        }

        static void Put(Vector3[] moved, int i, Vector2 p)
        {
            moved[i].x = p.x;
            moved[i].z = p.y;
        }

        static Quaternion Mirror(Quaternion q) { return new Quaternion(q.x, -q.y, -q.z, q.w); }

        // The nearest a hand can hold it: pitched about X, then turned about Y, then rolled about Z, each kept within its
        // limit; a hand turned far from that goes back towards square until they all are (its angles taken one by one
        // would mean little)
        static Quaternion Within(Quaternion q)
        {
            if (Quaternion.Angle(q, Limited(q)) > 35f)
            {
                float low = 0f, high = 1f;
                for (int i = 0; i < 10; i++)
                {
                    float t = (low + high) / 2f;
                    Quaternion part = Quaternion.Slerp(Quaternion.identity, q, t);
                    if (Quaternion.Angle(part, Limited(part)) < 0.1f) low = t;
                    else high = t;
                }
                q = Quaternion.Slerp(Quaternion.identity, q, low);
            }
            return Limited(q);
        }

        // How far a hand's rotation from square points its fingers up along the edge (degrees; the same for both hands)
        public static float Pitch(Quaternion q) { return Mathf.Atan2(2f * (q.y * q.z + q.w * q.x), 1f - 2f * (q.x * q.x + q.y * q.y)) * Mathf.Rad2Deg; }

        // How a hand can hold the automap's console with its thumb on the stick (degrees): its fingers pointing up along the
        // side from square to it, nearly along it at most, turned about the side, and turned in its plane
        const float LeastPitch = 25f, MostPitch = 110f, MostTurn = 32f, MostRoll = 35f;
        const float UnderThumb = 0.037f;

        // The same, but as it lies in a hand naturally, all its fingers round it (the right hand's; the left mirrors them)
        static readonly Vector3 leastEasy = new Vector3(45f, -15f, -28f), mostEasy = new Vector3(75f, 20f, 12f);

        // The nearest to this that a hand can hold the console (the same for both hands)
        public static Quaternion OnConsole(Quaternion q) { return Limited(q, LeastPitch, MostPitch, MostTurn, MostRoll); }

        // The nearest to this that a hand holds the console naturally: the least turn from it, which taking its angles into
        // their limits one by one isn't when it's far off
        public static Quaternion Easy(Quaternion hand, bool right)
        {
            Quaternion q = right ? hand : Mirror(hand);
            Vector3 best = Vector3.Max(leastEasy, Vector3.Min(mostEasy, Angles(q))), room = mostEasy - leastEasy;
            float off = Quaternion.Angle(q, Turned(best));
            // From the best of a few places all over the limits
            const int Places = 5;
            for (int i = 0; i < Places * Places * Places; i++)
            {
                Vector3 at = leastEasy + Vector3.Scale(room, new Vector3(i % Places, i / Places % Places, i / (Places * Places))) / (Places - 1);
                float angle = Quaternion.Angle(q, Turned(at));
                if (angle >= off) continue;
                off = angle;
                best = at;
            }
            for (float step = 8f; step > 0.2f; )
            {
                Vector3 from = best;
                for (int i = 0; i < 6; i++)
                {
                    Vector3 to = from;
                    to[i / 2] = Mathf.Clamp(to[i / 2] + (i % 2 == 0 ? step : -step), leastEasy[i / 2], mostEasy[i / 2]);
                    float angle = Quaternion.Angle(q, Turned(to));
                    if (angle >= off - 0.01f) continue;
                    off = angle;
                    best = to;
                }
                if (best == from) step *= 0.5f;
            }
            q = Turned(best);
            return right ? q : Mirror(q);
        }

        static Quaternion Limited(Quaternion q) { return Limited(q, -MaxPitch, MaxPitch, MaxTurn, MaxRoll); }

        // Its pitch, turn and roll (degrees)
        public static Vector3 Angles(Quaternion q)
        {
            float turn = Mathf.Asin(Mathf.Clamp(2f * (q.w * q.y - q.x * q.z), -1f, 1f)) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(2f * (q.x * q.y + q.w * q.z), 1f - 2f * (q.y * q.y + q.z * q.z)) * Mathf.Rad2Deg;
            return new Vector3(Pitch(q), turn, roll);
        }

        static Quaternion Limited(Quaternion q, float leastPitch, float mostPitch, float mostTurn, float mostRoll)
        {
            Vector3 a = Angles(q);
            return Turned(new Vector3(Mathf.Clamp(a.x, leastPitch, mostPitch), Mathf.Clamp(a.y, -mostTurn, mostTurn), Mathf.Clamp(a.z, -mostRoll, mostRoll)));
        }

        static Quaternion Turned(Vector3 angles)
        {
            return Quaternion.AngleAxis(angles.z, Vector3.forward) * Quaternion.AngleAxis(angles.y, Vector3.up) * Quaternion.AngleAxis(angles.x, Vector3.right);
        }

        #region Fingers

        // Where a corner of a ring goes with the finger's bends: all of those before it, and half its own ring's, so
        // the finger keeps its thickness round a joint
        static Vector2 Bent(Column c, Vector2 p, int ring)
        {
            for (int k = Mathf.Min(ring, End); k >= 0; k--)
            {
                float a = (c.bend[k] - c.rest[k]) * (k == ring ? 0.5f : 1f), cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                Vector2 d = p - c.joints[k];
                p = c.joints[k] + new Vector2(d.x * cos - d.y * sin, d.x * sin + d.y * cos);
            }
            return p;
        }

        Vector2 Bent(Column c, int i, int ring) { return Bent(c, Flat(places[i]), ring); }

        // Bends one side of a finger so its inner skin lies behind the menu, as near its back as it gets
        void Close(Column c)
        {
            float best = float.MaxValue, knuckle = 0f, middle = 0f;
            for (float a = KnuckleFrom; a <= KnuckleTo; a += KnuckleStep)
                for (float b = MiddleFrom; b <= MiddleTo; b += MiddleStep)
                {
                    SetBend(c, a, b);
                    float cost = Cost(c);
                    if (cost >= best) continue;
                    best = cost;
                    knuckle = a;
                    middle = b;
                }
            SetBend(c, knuckle, middle);
        }

        static void SetBend(Column c, float knuckle, float middle)
        {
            c.bend[0] = knuckle * Mathf.Deg2Rad;
            c.bend[1] = middle * Mathf.Deg2Rad;
            c.bend[2] = (8f + 0.48f * middle) * Mathf.Deg2Rad;
        }

        // The skin's points count for more towards the tip
        static readonly float[] weights = { 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.8f, 0.8f, 0.8f, 1f, 1f, 1f, 1f };
        const int HookFrom = 7;

        float Cost(Column c)
        {
            float cost = 0.004f * Mathf.Abs(c.bend[1] - 50f * Mathf.Deg2Rad) + 0.002f * Mathf.Abs(c.bend[0] - 60f * Mathf.Deg2Rad);
            Vector2 from = Bent(c, c.inner[0], 0);
            int n = 0;
            for (int r = 1; r < 4; r++)
            {
                Vector2 to = Bent(c, c.inner[r], r);
                for (int k = 1; k <= 4; k++, n++)
                    cost += SkinCost(Vector2.Lerp(from, to, k / 4f), c.y, weights[n], n >= HookFrom);
                from = to;
            }
            Vector2 end = Bent(c, c.outer[Tip], Tip);
            return cost + SkinCost((from + end) / 2f, c.y, 0f, false) + SkinCost(end, c.y, 0f, false);
        }

        // hook: part of the finger's end, which should be behind the menu and in past its edge
        float SkinCost(Vector2 skin, float y, float weight, bool hook)
        {
            float x = skin.x - edge.x, z = skin.y - edge.z;
            y -= edge.y;
            float inside = x * into.x + y * into.y + z * into.z, front = x * face.x + y * face.y + z * face.z + half;   // from its back
            float outX = Mathf.Max(0f, -inside), outZ = Mathf.Max(0f, -front);
            float cost = weight * Mathf.Sqrt(outX * outX + outZ * outZ) + 60f * Mathf.Max(0f, Mathf.Min(inside, front) - 0.0005f);
            if (hook) cost += Mathf.Max(0f, front) + Mathf.Max(0f, 0.012f - inside);
            return cost;
        }

        #endregion

        #region Thumb

        float Above(Vector3 p) { return Vector3.Dot(p - edge, face) - half; }

        Vector3 Centre(int[] ring)
        {
            Vector3 sum = Vector3.zero;
            foreach (int i in ring) sum += places[i];
            return sum / ring.Length;
        }

        // Each of the thumb's two bones turned the shortest way to lie along the menu's front, the ball of the thumb
        // giving way first when it's behind it
        void LayThumb(Vector3[] moved)
        {
            Vector3 fromRoot = Centre(root), fromJoint = Centre(joint), fromTip = Centre(tip);
            Vector3 bone = fromJoint - fromRoot, end = fromTip - fromJoint, ball = fromRoot - ThumbBall;
            Vector3 lie = into * Mathf.Cos(ThumbLean * Mathf.Deg2Rad) + along * Mathf.Sin(ThumbLean * Mathf.Deg2Rad);

            Quaternion give = Quaternion.identity;
            Vector3 toRoot = fromRoot, axis = Vector3.Cross(ball, face).normalized;
            for (float a = 0f; a <= 40f; a += 2f)
            {
                give = Quaternion.AngleAxis(a, axis);
                toRoot = ThumbBall + give * ball;
                if (Above(toRoot) > RootHeight) break;
            }
            laidRoot = toRoot;
            laidGive = give;
            Vector3 toJoint, toTip;
            Quaternion first = Lay(toRoot, bone, give, lie, JointHeight, out toJoint);
            Quaternion second = Lay(toJoint, end, first, lie, TipHeight, out toTip);
            Move(moved, root, fromRoot, toRoot, Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(give * bone, first * bone), 0.4f) * give);
            Move(moved, joint, fromJoint, toJoint, Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(first * end, second * end), 0.5f) * first);
            Move(moved, tip, fromTip, toTip, second);
        }

        // A bone starting at from, its end at this height over the menu, as it lies otherwise; before: how it's
        // already turned
        Quaternion Lay(Vector3 from, Vector3 bone, Quaternion before, Vector3 lie, float height, out Vector3 to)
        {
            float length = bone.magnitude * ThumbReach;
            float up = Mathf.Clamp((height - Above(from)) / length, -0.8f, 0.8f);
            Vector3 direction = lie * Mathf.Sqrt(1f - up * up) + face * up;
            to = from + direction * length;
            return Quaternion.FromToRotation(before * bone, direction) * before;
        }

        // The hand as Fit closed it last, and its thumb's root there
        Vector3[] closed;
        Vector3 laidRoot;
        Quaternion laidGive = Quaternion.identity;

        // The thumb lies on a thumbstick with its pad, this far before its end and this far under its middle; it bends
        // a little at a comfortable reach, and stretches out by up to this much (its bones are a low-poly hand's)
        const float PadBack = 0.007f, PadUnder = 0.0055f, Comfortable = 0.9f, MaxStretch = 1.3f;

        // After Fit, for a thumbstick this far in from the menu's edge whose top is this high over its front: how far along
        // the edge from the hand's middle (towards the thumb's side) it is when the thumb reaches it comfortably
        public float StickAlong(float inset, float height)
        {
            float bones = ((Centre(joint) - Centre(root)).magnitude + (Centre(tip) - Centre(joint)).magnitude) * ThumbReach * Comfortable;
            Vector3 from = laidRoot - edge;
            float across = inset - Vector3.Dot(from, into), up = height + PadUnder - Above(laidRoot);
            return Vector3.Dot(from, along) + Mathf.Sqrt(Mathf.Max(0f, bones * bones - across * across - up * up)) - PadBack;
        }

        // The hand as it was closed last, its thumb on the top of a thumbstick there (the model's space; up: out of it)
        public Vector3[] Thumb(Vector3 on, Vector3 up)
        {
            on = Mirror(on, right);
            up = Mirror(up, right);
            var moved = (Vector3[])closed.Clone();
            Vector3 fromRoot = Centre(root), fromJoint = Centre(joint), fromTip = Centre(tip);
            Vector3 bone = fromJoint - fromRoot, end = fromTip - fromJoint;
            Vector3 goal = on + up * PadUnder;
            goal += Vector3.ProjectOnPlane(goal - laidRoot, up).normalized * PadBack;
            Vector3 way = goal - laidRoot;
            float a = bone.magnitude, b = end.magnitude, far = way.magnitude;
            float stretch = Mathf.Clamp(far / ((a + b) * 0.97f), 1f, MaxStretch);
            a *= stretch;
            b *= stretch;
            far = Mathf.Clamp(far, Mathf.Abs(a - b) * 1.1f, (a + b) * 0.997f);
            way.Normalize();
            // Its joint stands away from the stone
            float part = (a * a - b * b + far * far) / (2f * far);
            Vector3 bent = Vector3.ProjectOnPlane(face, way).normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - part * part));
            Vector3 toJoint = laidRoot + way * part + bent, toTip = laidRoot + way * far;
            Quaternion first = Quaternion.FromToRotation(laidGive * bone, toJoint - laidRoot) * laidGive;
            Quaternion second = Quaternion.FromToRotation(first * end, toTip - toJoint) * first;
            Put(moved, root, fromRoot, laidRoot, Quaternion.Slerp(laidGive, first, 0.4f));
            Put(moved, joint, fromJoint, toJoint, Quaternion.Slerp(first, second, 0.5f));
            Put(moved, tip, fromTip, toTip, second);
            return Vertices(moved);
        }

        void Put(Vector3[] moved, int[] ring, Vector3 from, Vector3 to, Quaternion turn)
        {
            foreach (int i in ring) moved[i] = to + turn * (places[i] - from);
        }

        // A ring turned and moved, then lifted until none of it over the menu is in it
        void Move(Vector3[] moved, int[] ring, Vector3 from, Vector3 to, Quaternion turn)
        {
            const float Clear = 0.0005f;
            float low = Clear;
            foreach (int i in ring)
            {
                moved[i] = to + turn * (places[i] - from);
                if (Vector3.Dot(moved[i] - edge, into) > -0.002f) low = Mathf.Min(low, Above(moved[i]));
            }
            foreach (int i in ring) moved[i] += face * (Clear - low);
        }

        #endregion
    }
}
