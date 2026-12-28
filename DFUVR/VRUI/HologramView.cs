using System.Globalization;
using UnityEngine;

namespace DFUVR
{
    // How the automap's hologram stands in its globe of glass over the console (AutomapVR). Two spaces: the map's
    // (Daggerfall's metres, Y up) and the root's (the player's metres, from the middle of the map's own level in the globe:
    // y up out of that, z away from the player; leaned towards their eyes, GlobePose). No DFU or VR in here, so it can be
    // tried outside the game.
    public struct HologramView
    {
        // The map point (x, z) in the middle of the level
        public Vector2 focus;
        // Which way on the map is away from the player (degrees, like a camera's)
        public float yaw;
        // Root metres per map metre
        public float scale;
        // The height at the globe's level, in map metres over the base floor: raising it sinks the map
        public float level;

        public Quaternion Rotation { get { return Quaternion.Euler(0f, -yaw, 0f); } }

        // Between two views (a button's jump is eased, AutomapVR.Place)
        public static HologramView Lerp(HologramView a, HologramView b, float t)
        {
            HologramView v;
            v.focus = Vector2.Lerp(a.focus, b.focus, t);
            v.yaw = Mathf.LerpAngle(a.yaw, b.yaw, t);
            v.scale = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(a.scale, 1e-6f)), Mathf.Log(Mathf.Max(b.scale, 1e-6f)), t));
            v.level = Mathf.Lerp(a.level, b.level, t);
            return v;
        }
    }

    // Where the console comes out and how the globe goes with it: only from how the console is turned now, so the globe is
    // always over it, and level again once the console is (rotations in the player's space, VRParent's). The numbers are set
    // on the settings window's Automap page and saved (Options, Settings.txt line 19)
    public static class ConsolePose
    {
        // Degrees and centimetres:
        //   GlobeAngle: which way its light shines: straight out of its face, or leaning towards its top
        //   GlobeHeight, GlobeSize: how far over the light the globe floats, and how wide it is
        //   RestTilt: how far it leans towards the eyes while nobody holds it; held like that, the globe is level
        //   Below, Ahead: where it comes out, from the eyes
        //   MapAngle: how steeply the eyes look down on the map in the globe, at least (GlobePose)
        public enum Value { GlobeAngle, GlobeHeight, GlobeSize, RestTilt, Below, Ahead, MapAngle }

        static readonly float[] usual = { 40f, 10f, 40f, 40f, 42f, 52f, 25f };
        static readonly float[] least = { -60f, 2f, 20f, -20f, 10f, 30f, 5f };
        static readonly float[] most = { 60f, 30f, 60f, 70f, 90f, 70f, 90f };
        static readonly float[] now = (float[])usual.Clone();

        public static float Get(Value value) { return now[(int)value]; }

        public static void Step(Value value, float by) { Set((int)value, now[(int)value] + by); }

        static void Set(int i, float to) { now[i] = Mathf.Clamp(to, least[i], most[i]); }

        public static void Reset() { usual.CopyTo(now, 0); }

        // All of them in their order, comma separated; one that's missing or isn't a number is left as it is (and all of them
        // are when there are too many: a build before this one's, with others among them)
        public static string Options
        {
            get
            {
                var parts = new string[now.Length];
                for (int i = 0; i < parts.Length; i++) parts[i] = now[i].ToString("0.##", CultureInfo.InvariantCulture);
                return string.Join(",", parts);
            }
            set
            {
                string[] parts = value.Split(',');
                if (parts.Length > now.Length) return;
                float to;
                for (int i = 0; i < parts.Length && i < now.Length; i++)
                    if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out to) && !float.IsNaN(to)) Set(i, to);
            }
        }

        public static float GlobeRadius { get { return Get(Value.GlobeSize) * 0.005f; } }

        // From the light to the globe's middle, in the console's own space (y out of its face, z towards its top)
        public static Vector3 ToGlobe
        {
            get { return Quaternion.AngleAxis(Get(Value.GlobeAngle), Vector3.right) * Vector3.up * (Get(Value.GlobeHeight) * 0.01f + GlobeRadius); }
        }

        // A hand never holds it quite straight: the globe hardly tilts for the first few degrees
        const float Slack = 9f;

        static Quaternion Lean { get { return Quaternion.Euler(-Get(Value.RestTilt), 0f, 0f); } }

        // Which way it faces away from the player (degrees), however it's tilted
        public static float Heading(Quaternion console) { return Twist(console * Quaternion.Inverse(Lean)); }

        public static Quaternion AtRest(float heading) { return Quaternion.Euler(0f, heading, 0f) * Lean; }

        public static Quaternion Globe(Quaternion console)
        {
            Quaternion stands = console * Quaternion.Inverse(Lean), turn = Quaternion.Euler(0f, Twist(stands), 0f);
            Quaternion tilt = stands * Quaternion.Inverse(turn);
            if (tilt.w < 0f) tilt = new Quaternion(-tilt.x, -tilt.y, -tilt.z, -tilt.w);
            Vector3 axis = new Vector3(tilt.x, tilt.y, tilt.z);
            float sin = axis.magnitude;
            if (sin < 1e-5f) return turn;
            float angle = 2f * Mathf.Atan2(sin, tilt.w) * Mathf.Rad2Deg;
            return Quaternion.AngleAxis(angle - Slack * (1f - Mathf.Exp(-angle / Slack)), axis / sin) * turn;
        }

        // How far a rotation turns about the upright
        static float Twist(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            return Mathf.Atan2(q.y, q.w) * 2f * Mathf.Rad2Deg;
        }

        // Which way a head looks (degrees): looking steeply down or up, by where its top points
        public static float Yaw(Vector3 forward, Vector3 up)
        {
            if (new Vector2(forward.x, forward.z).magnitude < 0.2f) forward = forward.y < 0f ? up : -up;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }
    }

    // How the map lies in the globe, and how the glass round it is turned (the player's space). The glass tilts and turns
    // with the console. The map turns with it, but its level faces the eyes: it's leaned towards them until they look down
    // on it at ConsolePose's MapAngle, or more steeply as the console is leaned towards them, wherever the globe is held; so
    // it's never seen from below, or lying on its side. It comes after the eyes softly.
    public class GlobePose
    {
        // Seconds: after the console's turning, and the map's level after the eyes
        const float TurnTime = 0.05f, LeanTime = 0.22f;
        // Nearer to being right over it than this (metres) the eyes don't say which way to lean
        const float Under = 0.1f;

        float yaw;
        Quaternion tilt = Quaternion.identity;
        // Which way the map's level leans, as long as how far (degrees): now, and as it would with the console at rest
        Vector3 lean, restLean;

        public Quaternion Map { get { return Leaned(lean) * Quaternion.Euler(0f, yaw, 0f); } }

        // The glass's, on top of the map's
        public Quaternion Glass { get { return Quaternion.Inverse(Map) * tilt * Leaned(restLean) * Quaternion.Euler(0f, yaw, 0f); } }

        // At once
        public void Reset(Quaternion console, Vector3 toEyes) { Follow(console, toEyes, false, float.PositiveInfinity); }

        // toEyes: from the globe's middle; still: a hand has the globe, so the map only turns with the console
        public void Follow(Quaternion console, Vector3 toEyes, bool still, float dt)
        {
            float heading = ConsolePose.Heading(console), soon = 1f - Mathf.Exp(-dt / TurnTime), later = 1f - Mathf.Exp(-dt / LeanTime);
            Quaternion tilted = ConsolePose.Globe(console) * Quaternion.Euler(0f, -heading, 0f);
            yaw = Mathf.LerpAngle(yaw, heading, soon);
            tilt = Quaternion.Slerp(tilt, tilted, soon);
            if (still) return;
            Vector3 way = new Vector3(toEyes.x, 0f, toEyes.z);
            float far = way.magnitude, height = Mathf.Atan2(toEyes.y, far) * Mathf.Rad2Deg;
            way = (way + Quaternion.Euler(0f, heading, 0f) * Vector3.back * Mathf.Max(0f, Under - far)).normalized;
            // How far the console leans it towards the eyes (nothing, lying on its side)
            Vector3 up = tilted * Vector3.up;
            float towards = Vector3.Dot(up, way), by = Mathf.Atan2(towards, up.y) * Mathf.Rad2Deg * Mathf.Min(1f, Mathf.Sqrt(towards * towards + up.y * up.y));
            lean = Vector3.Lerp(lean, way * Seen(by, height), later);
            restLean = Vector3.Lerp(restLean, way * Seen(0f, height), later);
        }

        // Leaned so far towards eyes this high over it (degrees) that they see it from above at MapAngle, or up to straight on
        static float Seen(float by, float height) { return Mathf.Clamp(by, ConsolePose.Get(ConsolePose.Value.MapAngle) - height, 90f - height); }

        static Quaternion Leaned(Vector3 lean) { return Quaternion.AngleAxis(lean.magnitude, Vector3.Cross(Vector3.up, lean)); }
    }

    public class HologramFrame
    {
        // The globe's radius
        public static float FullRadius { get { return ConsolePose.GlobeRadius; } }
        // How much of it the hologram fills, and how far its middle is over the map's level (a share of the radius)
        public const float Within = 0.985f, Lift = 0.26f;

        // The radius now (it opens up from nothing)
        public float radius = FullRadius;

        // The globe's middle (root space)
        public Vector3 Centre { get { return new Vector3(0f, radius * Lift, 0f); } }
        // The radius of the circle the map's own level makes in it
        public float LevelRadius { get { return radius * Mathf.Sqrt(1f - Lift * Lift); } }

        // The base floor's height on the map (the player's floor, or the town's ground)
        public float baseY;
        // Whether heights are stretched when small (the town, whose houses are millimetres high from far away)
        public bool stretch;

        public float Stretch(float scale)
        {
            return stretch ? Mathf.Lerp(1.8f, 1f, Mathf.InverseLerp(0.0008f, 0.003f, scale)) : 1f;
        }

        // The map in the root's space, sunk metres under its level (while it rises on opening)
        public Matrix4x4 MapToRoot(HologramView v, float sunk)
        {
            return Matrix4x4.TRS(new Vector3(0f, -sunk, 0f), v.Rotation, new Vector3(v.scale, v.scale * Stretch(v.scale), v.scale)) *
                Matrix4x4.Translate(new Vector3(-v.focus.x, -(baseY + v.level), -v.focus.y));
        }

        // Two hands holding the map: the view after their places moved from (a, b) to (a2, b2): spread or closed zooms
        // it, the line between them turns it
        public static HologramView TwoHands(HologramView from, Vector3 a, Vector3 b, Vector3 a2, Vector3 b2, float minScale, float maxScale)
        {
            HologramView v = from;
            float before = (b - a).magnitude, now = (b2 - a2).magnitude;
            if (before > 0.02f) v.scale = Mathf.Clamp(from.scale * now / before, minScale, maxScale);
            Vector3 was = b - a, is2 = b2 - a2;
            was.y = is2.y = 0f;
            if (was.magnitude > 0.03f && is2.magnitude > 0.03f)
                v.yaw = from.yaw - Vector3.SignedAngle(was, is2, Vector3.up);
            return v;
        }

        // How far the globe turns about an axis (degrees) when a place on it is moved
        public float Rolled(Vector3 place, Vector3 moved, Vector3 axis)
        {
            Vector3 across = Vector3.Cross(axis, place - Centre);
            float least = radius * 0.6f;
            return Vector3.Dot(moved, across) / Mathf.Max(across.sqrMagnitude, least * least) * Mathf.Rad2Deg;
        }

        // Where a ray first meets the globe, or passing it, the place on it that it comes nearest to. False: it passes it
        public bool OnBall(Vector3 origin, Vector3 direction, out Vector3 place)
        {
            float from = 0f, to = 100f;
            bool met = Ball(origin, direction, radius, ref from, ref to);
            place = origin + direction * (met ? from : Mathf.Max(0f, Vector3.Dot(Centre - origin, direction)));
            if (!met) place = Centre + (place - Centre).normalized * radius;
            return met;
        }

        // Keeps the part of the ray in a ball about the middle
        bool Ball(Vector3 o, Vector3 d, float r, ref float from, ref float to)
        {
            Vector3 c = o - Centre;
            float b = Vector3.Dot(c, d), root = b * b - c.sqrMagnitude + r * r;
            if (root <= 0f) return false;
            root = Mathf.Sqrt(root);
            from = Mathf.Max(from, -b - root);
            to = Mathf.Min(to, -b + root);
            return from < to;
        }

        // The circle the console's light widens to: where it touches the globe. x and z: the ring's sides
        public void LightReaches(Vector3 source, Vector3 x, Vector3 z, out Vector3 top, out Vector3 topX, out Vector3 topZ)
        {
            Vector3 down = source - Centre;
            float far = Mathf.Max(down.magnitude, radius * 1.02f), share = radius / far, wide = radius * Mathf.Sqrt(1f - share * share);
            down.Normalize();
            top = Centre + down * radius * share;
            topX = Vector3.ProjectOnPlane(x, down).normalized;
            topZ = (z - down * Vector3.Dot(z, down) - topX * Vector3.Dot(z, topX)).normalized * wide;
            topX *= wide;
        }

        // How far inside the globe a point is (negative outside), as the shader has it (HoloInside)
        public float Inside(Vector3 p) { return radius * Within - (p - Centre).magnitude; }

        // The part of a ray inside the globe (distances along it); false when it misses
        public bool Clip(Vector3 origin, Vector3 direction, out float from, out float to)
        {
            from = 0f;
            to = 100f;
            return radius > 1e-4f && Ball(origin, direction, radius * Within, ref from, ref to);
        }

        // Keeps the part of the ray where start + rate * t >= 0
        public static bool Half(float start, float rate, ref float from, ref float to)
        {
            if (Mathf.Abs(rate) < 1e-7f) return start >= 0f;
            float t = -start / rate;
            if (rate > 0f) from = Mathf.Max(from, t);
            else to = Mathf.Min(to, t);
            return from < to;
        }
    }
}
