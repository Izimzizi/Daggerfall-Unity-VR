using UnityEngine;

namespace DFUVR
{
    // The front surface of a menu's solid box, for PanelContact
    public interface IPanelSurface
    {
        // How far in front of the face the surface is at a point on it (along the face's right and up axes from its
        // bottom left corner): world metres, like everything here
        float HeightAt(float x, float y);
    }

    // Where a hand's pose is in a box's frame: x along its right, y up, z out of its face, from the face's bottom
    // left corner. The axes carry the hand's scale.
    public struct PanelPose
    {
        public Vector3 origin, x, y, z;

        public Vector3 Turn(Vector3 p) { return x * p.x + y * p.y + z * p.z; }
        public Vector3 Point(Vector3 p) { return origin + Turn(p); }
    }

    // One hand against one menu: the hand's own shape (HandShape's points, at whatever angle it's held) kept out of
    // the menu's box, front, sides, edges and back.
    //   Each point goes from where it was drawn last frame, in the box's frame, to where the tracked hand puts it
    // now, so which face it meets is known however fast it moves and however thin the box is:
    //   - first the hand's turn (or its new pose) at last frame's place, pushed straight back out of any face its
    //     points went in through,
    //   - then its move towards the tracked hand, up to the first face a point meets, and on along that face.
    // The front isn't flat (plate, keys, wells, scroll thumbs): the hand moves over it at the height its lowest
    // point rests at (level), which eases to the height under it, so sliding between heights is smooth.
    // A hand that's inside a menu that has just appeared, or pushed more than limit into one, isn't held until
    // it's out of it again.
    // Solve can run more than once a frame (two menus side by side); Commit keeps what it found.
    // Only managed maths here, so the offline checks can run it.
    public class PanelContact
    {
        public struct Box
        {
            // The face's width and height, the block's depth behind the face, how high the box's sides reach in
            // front of it (the plate), and the highest anything on the face stands
            public float width, height, depth, rim, highest;
            public IPanelSurface surface;
        }

        // Drawn skin rests this far off a surface (metres), so it counts as outside it
        const float Skin = 0.0003f;
        // The level eases to the height under the hand over this many seconds
        const float LevelEase = 0.06f;

        enum Face { None, Left, Right, Bottom, Top, Front, Back }

        // Last frame's drawn hand, in the box's frame
        HandShape lastShape;
        PanelPose lastPose;
        Vector3 lastMiddle;   // the middle of the hand then: which side of the box it was on
        int lastFrame = -10;
        float level = float.NaN;
        bool touching, free;
        // Found by Solve, kept by Commit
        float nextLevel;
        bool nextTouching, nextFree;

        // The hand is held by this menu
        public bool Touching { get { return nextTouching; } }
        // The faces' outward directions it's held along, in the box's frame (front or back, and a side)
        public Vector3 Normal { get; private set; }

        // The hand's points that can reach the box this frame: turned as the hand is now, where they were drawn
        // last frame, and whether they're the pointing finger's
        Vector3[] turned = new Vector3[0], last = new Vector3[0];
        bool[] finger = new bool[0];
        float w, h, d, rim, front, eps;

        // Where to draw the hand (an offset from the tracked hand, in the box's frame), from the offset wanted.
        //   pose: the tracked hand; fingerLimit: the highest surface the pointing finger's points meet (0 over a
        //   key's well, so the finger follows the key down); sink: how far the rest of the hand may go into the
        //   front, while the finger pushes a key down; scale: world metres to one of the player's;
        //   again: run already this frame, wanted being where that and another menu put the hand
        public Vector3 Solve(HandShape shape, PanelPose pose, Vector3 wanted, Box box, float fingerLimit, float sink,
            float deltaTime, float scale, float limit, int frame, bool again = false)
        {
            Vector3 earlier = again ? Normal : Vector3.zero;
            nextLevel = float.NaN;
            nextTouching = false;
            nextFree = false;
            Normal = Vector3.zero;
            if (box.width <= 0f || box.height <= 0f) return wanted;
            w = box.width; h = box.height; d = box.depth; rim = box.rim;
            eps = Skin * scale;
            Vector3 goal = pose.origin + wanted;
            bool known = lastShape != null && frame - lastFrame <= 1;

            // Nowhere near it
            float reach = shape.radius * pose.x.magnitude + 0.005f * scale;
            Vector3 middle = pose.Point(shape.centre) + wanted;
            Vector3 was = known ? lastMiddle : middle;
            float wasReach = known ? lastShape.radius * lastPose.x.magnitude + 0.005f * scale : reach;
            if (Mathf.Max(middle.x + reach, was.x + wasReach) < 0f || Mathf.Min(middle.x - reach, was.x - wasReach) > w ||
                Mathf.Max(middle.y + reach, was.y + wasReach) < 0f || Mathf.Min(middle.y - reach, was.y - wasReach) > h ||
                Mathf.Max(middle.z + reach, was.z + wasReach) < -d || Mathf.Min(middle.z - reach, was.z - wasReach) > box.highest)
                return wanted;

            Vector3[] points = shape.points;
            if (turned.Length < points.Length)
            {
                turned = new Vector3[points.Length];
                last = new Vector3[points.Length];
                finger = new bool[points.Length];
            }
            bool same = known && lastShape == shape;
            Vector3 at = known ? lastPose.origin : goal;
            float slack = 0.02f * scale, ceiling = box.highest + slack, floor = -d - slack;
            int count = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = points[i];
                // (written out: this runs for every point)
                float x = pose.x.x * p.x + pose.y.x * p.y + pose.z.x * p.z;
                float y = pose.x.y * p.x + pose.y.y * p.y + pose.z.y * p.z;
                float z = pose.x.z * p.x + pose.y.z * p.y + pose.z.z * p.z;
                float x0 = x + at.x, x1 = x + goal.x, y0 = y + at.y, y1 = y + goal.y, z0 = z + at.z, z1 = z + goal.z;
                if ((x0 < -slack && x1 < -slack) || (x0 > w + slack && x1 > w + slack) || (y0 < -slack && y1 < -slack) ||
                    (y0 > h + slack && y1 > h + slack) || (z0 < floor && z1 < floor) || (z0 > ceiling && z1 > ceiling))
                    continue;
                turned[count].x = x; turned[count].y = y; turned[count].z = z;
                if (same) last[count] = lastPose.Point(p);
                finger[count] = shape.finger[i];
                count++;
            }
            if (count == 0)
                return wanted;

            if (!known || free)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = turned[i] + goal;
                    if (p.x > 0f && p.x < w && p.y > 0f && p.y < h && p.z > -d && p.z < rim)
                    {
                        nextFree = true;
                        break;
                    }
                }
                return wanted;
            }

            front = float.IsNaN(level) ? rim : level;
            for (int pass = 0; pass < 3; pass++)
                if (!PushOut(count, same, was, ref at)) break;

            // Towards the tracked hand, sliding along what it meets
            Vector3 move = goal - at;
            Vector3 normal = Vector3.zero;
            bool onFront = false;
            for (int pass = 0; pass < 4 && move.sqrMagnitude > 1e-14f; pass++)
            {
                float first = 1f;
                Face met = Face.None;
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = turned[i];
                    p.x += at.x; p.y += at.y; p.z += at.z;
                    float t;
                    Face face = Cross(p, move, out t);
                    if (face == Face.None || t >= first) continue;
                    first = t;
                    met = face;
                    if (t <= 0f) break;
                }
                at += move * first;
                if (met == Face.None) break;
                move *= 1f - first;
                switch (met)
                {
                    case Face.Left: move.x = 0f; normal.x = -1f; break;
                    case Face.Right: move.x = 0f; normal.x = 1f; break;
                    case Face.Bottom: move.y = 0f; normal.y = -1f; break;
                    case Face.Top: move.y = 0f; normal.y = 1f; break;
                    case Face.Front: move.z = 0f; normal.z = 1f; onFront = true; break;
                    case Face.Back: move.z = 0f; normal.z = -1f; break;
                }
            }

            Rest(count, box, goal, fingerLimit, sink, onFront, deltaTime, ref at, ref normal);

            Vector3 offset = at - pose.origin;
            if (offset.sqrMagnitude > limit * limit)
            {
                // Pushed through: let it go until it's out
                nextFree = true;
                nextLevel = float.NaN;
                nextTouching = false;
                return wanted;
            }
            for (int axis = 0; axis < 3; axis++)
                if (normal[axis] == 0f) normal[axis] = earlier[axis];
            Normal = normal;
            nextTouching = normal != Vector3.zero;
            return offset;
        }

        // Keeps this frame's result: the hand as it's drawn (offset from the tracked hand, in the box's frame)
        public void Commit(HandShape shape, PanelPose pose, Vector3 offset, int frame)
        {
            lastShape = shape;
            lastPose = pose;
            lastPose.origin += offset;
            lastMiddle = lastPose.Point(shape.centre);
            lastFrame = frame;
            level = nextLevel;
            touching = nextTouching && !float.IsNaN(nextLevel);
            free = nextFree;
        }

        // A hand closed round the box's edge, carrying it (PanelGrip): nothing holds it, but when it lets go it's
        // pushed back out on the side middle is on. pose: as it's drawn.
        public void Carry(HandShape shape, PanelPose pose, Vector3 middle, int frame)
        {
            lastShape = shape;
            lastPose = pose;
            lastMiddle = middle;
            lastFrame = frame;
            level = float.NaN;
            touching = free = false;
            nextTouching = false;
            Normal = Vector3.zero;
        }

        // The turned hand where it was: every point that went in through a face is brought back out of it, the
        // deepest on each face deciding. False if none had.
        bool PushOut(int count, bool same, Vector3 middle, ref Vector3 at)
        {
            float left = 0f, right = 0f, bottom = 0f, top = 0f, out_ = 0f, back = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = turned[i] + at;
                float t;
                Face face = same ? Cross(last[i], p - last[i], out t) : Enclosing(p, middle);
                switch (face)
                {
                    case Face.Left: left = Mathf.Max(left, p.x + eps); break;
                    case Face.Right: right = Mathf.Max(right, w + eps - p.x); break;
                    case Face.Bottom: bottom = Mathf.Max(bottom, p.y + eps); break;
                    case Face.Top: top = Mathf.Max(top, h + eps - p.y); break;
                    case Face.Front: out_ = Mathf.Max(out_, front + eps - p.z); break;
                    case Face.Back: back = Mathf.Max(back, p.z + d + eps); break;
                }
            }
            // Squeezed from both sides (a hand gripping the edge): halfway
            Vector3 push = new Vector3(Both(right, left), Both(top, bottom), Both(out_, back));
            at += push;
            return push.sqrMagnitude > 1e-12f;
        }

        static float Both(float plus, float minus)
        {
            return plus > 0f && minus > 0f ? (plus - minus) * 0.5f : plus - minus;
        }

        // The face a point meets on its way from a along move, and when (0 to 1). It starts outside the box: over
        // the face (or behind it), or beside it. Touching a face counts as meeting it at 0 when moving into it.
        Face Cross(Vector3 a, Vector3 move, out float t)
        {
            t = 0f;
            if (a.x > 0f && a.x < w && a.y > 0f && a.y < h)
            {
                bool inFront = a.z > -d * 0.5f;
                if (inFront ? move.z >= 0f : move.z <= 0f) return Face.None;
                t = inFront ? (a.z - front - eps) / -move.z : (-d - eps - a.z) / move.z;
                if (t >= 1f) return Face.None;
                if (t <= 0f) { t = 0f; return inFront ? Face.Front : Face.Back; }
                float x = a.x + move.x * t, y = a.y + move.y * t;
                if (x < -eps || x > w + eps || y < -eps || y > h + eps) return Face.None;
                return inFront ? Face.Front : Face.Back;
            }

            // Beside it: the last of the sides it's out past that it crosses is the one it meets
            Face face = Face.None;
            t = -1f;
            if (a.x <= 0f)
            {
                if (move.x <= 0f) return Face.None;
                t = (-eps - a.x) / move.x;
                face = Face.Left;
            }
            else if (a.x >= w)
            {
                if (move.x >= 0f) return Face.None;
                t = (w + eps - a.x) / move.x;
                face = Face.Right;
            }
            if (a.y <= 0f || a.y >= h)
            {
                bool below = a.y <= 0f;
                if (below ? move.y <= 0f : move.y >= 0f) return Face.None;
                float ty = ((below ? -eps : h + eps) - a.y) / move.y;
                if (face == Face.None || ty > t) { t = ty; face = below ? Face.Bottom : Face.Top; }
            }
            if (a.z >= rim || a.z <= -d)
            {
                bool over = a.z >= rim;
                if (over ? move.z >= 0f : move.z <= 0f) return Face.None;
                float tz = ((over ? Mathf.Min(a.z, front + eps) : -d - eps) - a.z) / move.z;
                if (tz > t) { t = tz; face = over ? Face.Front : Face.Back; }
            }
            if (t >= 1f) return Face.None;
            t = Mathf.Max(t, 0f);
            Vector3 p = a + move * t;
            const float Slack = 1e-6f;
            if (face != Face.Left && face != Face.Right && (p.x < -eps - Slack || p.x > w + eps + Slack)) return Face.None;
            if (face != Face.Bottom && face != Face.Top && (p.y < -eps - Slack || p.y > h + eps + Slack)) return Face.None;
            if (face != Face.Front && face != Face.Back && (p.z <= -d - Slack || p.z >= rim + Slack)) return Face.None;
            return face;
        }

        // A new pose's point in the box (there's no telling where it came from): out of the face the middle of the
        // hand is in front of, the nearest of them if it's past several
        Face Enclosing(Vector3 p, Vector3 middle)
        {
            if (p.x <= 0f || p.x >= w || p.y <= 0f || p.y >= h) return Face.None;
            bool over = middle.x > 0f && middle.x < w && middle.y > 0f && middle.y < h;
            if (over)
            {
                // However far through, not just inside
                if (middle.z > -d * 0.5f) return p.z < front ? Face.Front : Face.None;
                return p.z > -d ? Face.Back : Face.None;
            }
            if (p.z <= -d || p.z >= rim) return Face.None;
            float least = float.MaxValue;
            Face face = Face.None;
            if (middle.x <= 0f) Least(p.x, Face.Left, ref least, ref face);
            if (middle.x >= w) Least(w - p.x, Face.Right, ref least, ref face);
            if (middle.y <= 0f) Least(p.y, Face.Bottom, ref least, ref face);
            if (middle.y >= h) Least(h - p.y, Face.Top, ref least, ref face);
            if (middle.z >= rim) Least(front - p.z, Face.Front, ref least, ref face);
            if (middle.z <= -d) Least(p.z + d, Face.Back, ref least, ref face);
            return face;
        }

        static void Least(float depth, Face candidate, ref float least, ref Face face)
        {
            if (depth >= least) return;
            least = depth;
            face = candidate;
        }

        // On the front: the hand rests with its lowest point at the level its points meet what's under each of
        // them, plate, key, well or thumb
        void Rest(int count, Box box, Vector3 goal, float fingerLimit, float sink, bool onFront,
            float deltaTime, ref Vector3 at, ref Vector3 normal)
        {
            float lowest = float.MaxValue, room = float.MaxValue;
            int lowestPoint = -1;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = turned[i] + at;
                if (p.x <= 0f || p.x >= w || p.y <= 0f || p.y >= h) continue;
                if (p.z > -d * 0.5f)
                {
                    if (p.z < lowest) { lowest = p.z; lowestPoint = i; }
                }
                else
                    room = Mathf.Min(room, -d - eps - p.z);
            }
            if (lowestPoint < 0) return;

            float needed = float.MinValue;
            Meet(lowestPoint, box, fingerLimit, sink, at, ref needed);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = turned[i] + at;
                if (p.x <= 0f || p.x >= w || p.y <= 0f || p.y >= h || p.z <= -d * 0.5f) continue;
                if (box.highest - p.z <= needed) continue;   // even the highest thing there wouldn't reach it
                Meet(i, box, fingerLimit, sink, at, ref needed);
            }
            float target = needed + lowest;
            nextLevel = touching && !float.IsNaN(level) ? level + (target - level) * (1f - Mathf.Exp(-deltaTime / LevelEase)) : target;

            float lift = nextLevel + eps - lowest;
            if (lift <= 0f && !onFront) return;
            float z = Mathf.Max(goal.z, at.z + lift);
            // Fingers behind it too (a hand gripping the edge): no further than they let it, or halfway
            if (z - at.z > room) z = at.z + (z - at.z + room) * 0.5f;
            at.z = z;
            if (z > goal.z + 1e-6f) normal.z = 1f;
            else if (onFront) normal.z = 0f;
        }

        void Meet(int i, Box box, float fingerLimit, float sink, Vector3 at, ref float needed)
        {
            Vector3 p = turned[i] + at;
            float height = box.surface != null ? box.surface.HeightAt(p.x, p.y) : 0f;
            height = finger[i] ? Mathf.Min(height, fingerLimit) : height - sink;
            needed = Mathf.Max(needed, height - p.z);
        }
    }
}
