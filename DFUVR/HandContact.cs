using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using UnityEngine;

namespace DFUVR
{
    // Solid hands: the drawn hand (and what it holds) stops at walls, doors and other solid world geometry while
    // the tracked controller goes on. Nothing physical is added: each hand has an anchor (a child of the tracked
    // controller) that everything drawn on the hand hangs from (the hand model, the controller model, held
    // weapons and shields, the watch), and each frame the anchor is moved back out of the world.
    //   - the hand: a capsule round the pose it shows (HandSkeleton.TryGetPoseCapsule; a sphere round the palm
    //     without the hand model) is swept from where the drawn hand was last frame (its offset from the tracked
    //     hand, kept in VRParent's space, so walking and turning carry it) to the tracked hand, sliding along what
    //     it hits. If it starts inside something (the hand turned into a wall, or a door swung into it) it is
    //     swept from the head instead, so it can't stay on the far side.
    //   - what it holds: a ray from the drawn palm to each corner of the weapon's or shield's collider; a corner
    //     past a surface pushes the hand back out along that surface's normal. Rays from the palm catch thin doors
    //     a blade is pushed through, which pushing out by overlap wouldn't.
    // Everything that reads the tracked controller (climbing, the laser, weapon fitting, body slots) still gets
    // the controller, because the controller transforms themselves never move. Enemies, people, loose objects
    // and triggers (other than open doors) aren't solid, so weapons still reach enemies.
    // Off while a menu, world menu or the VR settings window is open (the panel may sit inside a wall) and while
    // adjusting weapon fit.
    //
    // The contact is also what the touch-to-activate push reads (HandTouch): how far the tracked hand has gone
    // past the drawn one into the surface.
    public class HandContact : MonoBehaviour
    {
        const float Radius = 0.04f;          // the hand's sphere without the hand model
        const float Skin = 0.004f;
        const float ResetDistance = 0.6f;     // drawn hand this far from the tracked one: start again from the head
        const float MaxHeldPush = 0.6f;
        const float TouchSpeed = 0.4f;        // m/s into a surface for a haptic tick

        static HandContact instance;
        static readonly Transform[] anchors = new Transform[2];
        static readonly Vector3[] lastOffset = new Vector3[2];     // drawn minus tracked, VRParent space
        static readonly bool[] hasLast = new bool[2];
        static readonly bool[] blocked = new bool[2];
        static readonly RaycastHit[] contacts = new RaycastHit[2];
        static readonly float[] depth = new float[2];
        static readonly float[] nextTick = new float[2];
        static readonly RaycastHit[] castBuffer = new RaycastHit[32];
        static readonly Collider[] overlapBuffer = new Collider[32];
        static readonly Vector3[] corners = new Vector3[8];

        // The hand's anchor: parent of everything drawn on it. The controller's transform when there is none.
        public static Transform Holder(VRHand hand)
        {
            Transform anchor = anchors[(int)hand];
            if (anchor != null) return anchor;
            GameObject go = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            return go != null ? go.transform : null;
        }

        // The drawn hand is held back by a solid surface (Contact is what it touches)
        public static bool Blocked(VRHand hand) { return blocked[(int)hand]; }
        public static RaycastHit Contact(VRHand hand) { return contacts[(int)hand]; }
        // How far the tracked hand is past the drawn hand, into the surface, in metres
        public static float Depth(VRHand hand) { return blocked[(int)hand] ? depth[(int)hand] : 0f; }

        public static void Create(Transform leftHand, Transform rightHand)
        {
            anchors[0] = MakeAnchor(leftHand, VRHand.Left);
            anchors[1] = MakeAnchor(rightHand, VRHand.Right);
            if (instance == null)
            {
                GameObject go = new GameObject("HandContact");
                go.transform.SetParent(leftHand.parent, false);
                instance = go.AddComponent<HandContact>();
            }
        }

        static Transform MakeAnchor(Transform hand, VRHand which)
        {
            GameObject anchor = new GameObject(which + "HandAnchor");
            UICamera.AddHand(anchor);
            anchor.transform.SetParent(hand, false);
            hasLast[(int)which] = false;
            return anchor.transform;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void LateUpdate()
        {
            bool off = Var.VRCamera == null || Var.VRParent == null || WeaponFit.Adjusting;
            // With a menu up the world isn't solid (the panel may sit inside a wall), but the menus are
            bool menus = VRUIInput.IsUIOpen() || WorldMenu.AnyOpen || VRSettingsWindow.Blocking;
            for (int h = 0; h < 2; h++)
            {
                try
                {
                    if (!off && menus) SolvePanels((VRHand)h);
                    else Solve((VRHand)h, off);
                }
                catch (System.Exception e)
                {
                    Plugin.LoggerInstance.LogError("HandContact: " + e);
                    Clear(h);
                }
            }
        }

        static void Clear(int h)
        {
            if (anchors[h] != null) anchors[h].localPosition = Vector3.zero;
            blocked[h] = false;
            hasLast[h] = false;
            depth[h] = 0f;
        }

        static void Solve(VRHand hand, bool off)
        {
            int h = (int)hand;
            Transform anchor = anchors[h];
            GameObject handObject = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            if (anchor == null || handObject == null || off)
            {
                Clear(h);
                return;
            }

            // The tracked hand's capsule
            Transform tracked = handObject.transform;
            Vector3 a, b;
            float radius;
            Vector3 localA, localB;
            if (HandSkeleton.TryGetPoseCapsule(hand, out localA, out localB, out radius))
            {
                a = tracked.TransformPoint(localA);
                b = tracked.TransformPoint(localB);
                radius *= tracked.lossyScale.x;
            }
            else
            {
                a = b = PhysicalClimbing.PalmPoint(hand);
                radius = Radius;
            }
            Vector3 centre = (a + b) * 0.5f;

            Transform space = Var.VRParent.transform;
            Vector3 head = Var.VRCamera.transform.position;
            Vector3 fromHead = head - centre;
            Vector3 offset = hasLast[h] ? space.TransformVector(lastOffset[h]) : Vector3.zero;
            bool clear = hasLast[h] && offset.sqrMagnitude <= ResetDistance * ResetDistance && !Overlapping(a + offset, b + offset, radius);
            if (!clear)
                clear = FromHead(a, b, radius, centre, head, out offset);
            Vector3 start = centre + offset;

            // Sweep the hand from where it was towards the tracked hand, sliding along what it meets
            bool hitSomething = false;
            RaycastHit contact = default(RaycastHit);
            for (int i = 0; i < 3; i++)
            {
                Vector3 move = -offset;
                if (hitSomething)
                    move = Vector3.ProjectOnPlane(move, contact.normal);
                float distance = move.magnitude;
                if (distance < 1e-5f) break;
                Vector3 dir = move / distance;
                RaycastHit hit;
                bool touching;
                if (!Cast(a + offset, b + offset, radius, dir, distance, clear, out hit, out touching))
                {
                    offset += move;
                    break;
                }
                if (touching)
                {
                    // Started touching it (no usable normal): stay put rather than slip through
                    if (!hitSomething) { contact = hit; contact.normal = -dir; hitSomething = true; }
                    break;
                }
                // Back off along the surface's normal too, so a slanting approach still leaves a gap the next
                // frame's sweep can see
                offset += dir * Mathf.Max(0f, hit.distance - Skin) + hit.normal * Skin;
                contact = hit;
                hitSomething = true;
            }

            bool wasBlocked = blocked[h];
            blocked[h] = hitSomething && offset.sqrMagnitude > 1e-6f;
            contacts[h] = contact;
            depth[h] = blocked[h] ? Mathf.Max(0f, Vector3.Dot(offset, contact.normal)) : 0f;

            // What the hand holds stays out of the world too, carrying the hand with it
            offset += HeldPush(anchor, tracked, offset, centre + offset);

            anchor.position = tracked.position + offset;
            lastOffset[h] = space.InverseTransformVector(offset);
            hasLast[h] = true;

            // A light tick when the hand meets a surface with some speed
            if (blocked[h] && !wasBlocked && Time.unscaledTime >= nextTick[h])
            {
                float speed = Vector3.Dot(start - (centre + offset), contact.normal) / Mathf.Max(Time.deltaTime, 1e-3f);
                if (-speed > TouchSpeed || speed > TouchSpeed)
                {
                    VRControls.Haptic(hand, 0.02f, Mathf.Clamp(Mathf.Abs(speed) * 0.15f, 0.1f, 0.5f));
                    nextTick[h] = Time.unscaledTime + 0.15f;
                }
            }
        }

        // Solid menus: each shown menu (the game panel, the VR settings window, quick menu, keyboard) is a solid box
        // exactly its visible size: its front the 3D surface (the plate, a scroll thumb's top, 0 in a well), its
        // sides and back the stone block's (SlabDepth deep). The drawn hand is held at the face each of its points
        // came in through, while the tracked hand goes on (pokes read the tracked fingertip,
        // HandSkeleton.TryGetFingertip, so they still press), up to PanelMaxBehind past it, then let through until
        // it's out of the box again. A pointing hand is held by its fingertip, any other pose by its capsule.
        public const float PanelMaxBehind = 0.25f;   // tracked hand this far past a face: let go
        // The surface height each point last stood on eases towards the height under it, so sliding between a
        // well and the plate rises and drops smoothly (SurfaceEase seconds)
        const float SurfaceEase = 0.06f;
        enum Side { None, Front, Back, Left, Right, Bottom, Top }
        class BoxState
        {
            public readonly Side[] side = new Side[2];
            public readonly bool[] passed = new bool[2];
            public readonly bool[] hasLast = new bool[2];
            public readonly Vector3[] last = new Vector3[2];
            public readonly float[] height = { float.NaN, float.NaN };
        }
        static readonly System.Collections.Generic.Dictionary<Object, BoxState>[] boxes =
            { new System.Collections.Generic.Dictionary<Object, BoxState>(), new System.Collections.Generic.Dictionary<Object, BoxState>() };
        static readonly System.Collections.Generic.List<Vector3> points = new System.Collections.Generic.List<Vector3>();
        static readonly System.Collections.Generic.List<float> radii = new System.Collections.Generic.List<float>();

        // A menu's solid box: its face's corner (bottom left, on the face), the face's right and up axes and its
        // outward normal, the face's width and height and the box's depth behind it (world metres)
        public struct SolidBox
        {
            public Vector3 corner, right, up, normal;
            public float width, height, depth;
        }

        static void SolvePanels(VRHand hand)
        {
            int h = (int)hand;
            blocked[h] = false;
            hasLast[h] = false;   // the world sweep starts afresh when the menus close
            depth[h] = 0f;
            Transform anchor = anchors[h];
            GameObject handObject = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            if (anchor == null || handObject == null)
                return;
            Transform tracked = handObject.transform;

            points.Clear();
            radii.Clear();
            Vector3 tip, la, lb;
            float r;
            if (HandSkeleton.ShowsPointing(hand) && HandSkeleton.TryGetFingertip(hand, out tip))
            {
                points.Add(tip);
                radii.Add(0f);
            }
            else if (HandSkeleton.TryGetPoseCapsule(hand, out la, out lb, out r))
            {
                r *= tracked.lossyScale.x;
                points.Add(tracked.TransformPoint(la)); radii.Add(r);
                points.Add(tracked.TransformPoint(lb)); radii.Add(r);
            }
            else
            {
                points.Add(PhysicalClimbing.PalmPoint(hand));
                radii.Add(Radius * tracked.lossyScale.x);
            }

            Vector3 push = Vector3.zero;
            SolidBox box;
            if (VRUIInput.TryGetSolidBox(out box))
                push += HoldOut(h, VRUIInput.PanelCollider, box, push, Panel3D.SurfaceAt);
            foreach (WorldMenu menu in WorldMenu.Shown())
            {
                menu.GetSolidBox(out box);
                push += HoldOut(h, menu, box, push, menu.SurfaceAt);
            }
            anchor.position = tracked.position + push;
        }

        // How far to push the hand's points back out of one menu's box, each out of the face it came in through
        static Vector3 HoldOut(int h, Object key, SolidBox box, Vector3 push, System.Func<Vector3, float> surface)
        {
            if (key == null || box.width <= 0f || box.height <= 0f) return Vector3.zero;
            BoxState st;
            if (!boxes[h].TryGetValue(key, out st))
                boxes[h][key] = st = new BoxState();
            float ease = 1f - Mathf.Exp(-Time.unscaledDeltaTime / SurfaceEase);
            float limit = PanelMaxBehind * Var.worldScale;
            // The push along each axis (normal, right, up): the largest any point needs
            float pn = 0f, pr = 0f, pu = 0f;
            for (int i = 0; i < points.Count && i < 2; i++)
            {
                float rad = radii[i];
                Vector3 p = points[i] + push;
                Vector3 d = p - box.corner;
                float x = Vector3.Dot(d, box.right), y = Vector3.Dot(d, box.up), z = Vector3.Dot(d, box.normal);
                Vector3 onFace = box.corner + box.right * x + box.up * y;
                float target = surface(onFace);
                float height = st.height[i];
                // Away from the surface (or new) it takes the height at once; touching it, it eases there
                if (float.IsNaN(height) || z - rad > Mathf.Max(height, target) + 0.02f * Var.worldScale)
                    height = target;
                else
                    height += (target - height) * ease;
                st.height[i] = height;

                float front = height + rad - z, back = z + box.depth + rad;
                float left = x + rad, right = box.width + rad - x, bottom = y + rad, top = box.height + rad - y;
                bool inFace = left > 0f && right > 0f && bottom > 0f && top > 0f;
                bool inDepth = front > 0f && back > 0f;
                bool inside = inFace && inDepth;
                Side side = st.side[i];
                if (side == Side.None && inside && !st.passed[i])
                {
                    // The face it came in through: the one last frame's point was outside of, else the nearest
                    Vector3 last = st.last[i];
                    if (st.hasLast[i] && last.z > height + rad) side = Side.Front;
                    else if (st.hasLast[i] && last.z < -box.depth - rad) side = Side.Back;
                    else if (st.hasLast[i] && last.x < -rad) side = Side.Left;
                    else if (st.hasLast[i] && last.x > box.width + rad) side = Side.Right;
                    else if (st.hasLast[i] && last.y < -rad) side = Side.Bottom;
                    else if (st.hasLast[i] && last.y > box.height + rad) side = Side.Top;
                    else
                    {
                        float least = Mathf.Min(front, back, Mathf.Min(left, right, Mathf.Min(bottom, top)));
                        side = least == front ? Side.Front : least == back ? Side.Back : least == left ? Side.Left :
                            least == right ? Side.Right : least == bottom ? Side.Bottom : Side.Top;
                    }
                }
                if (!inside && side == Side.None) st.passed[i] = false;
                st.last[i] = new Vector3(x, y, z);
                st.hasLast[i] = true;

                // Held while still over (or beside, for a side) the face it came through, up to limit past it
                float pen = 0f;
                bool held = false;
                switch (side)
                {
                    case Side.Front: pen = front; held = inFace; break;
                    case Side.Back: pen = back; held = inFace; break;
                    case Side.Left: pen = left; held = bottom > 0f && top > 0f && inDepth; break;
                    case Side.Right: pen = right; held = bottom > 0f && top > 0f && inDepth; break;
                    case Side.Bottom: pen = bottom; held = left > 0f && right > 0f && inDepth; break;
                    case Side.Top: pen = top; held = left > 0f && right > 0f && inDepth; break;
                }
                if (side == Side.None || pen <= 0f || !held)
                {
                    st.side[i] = Side.None;
                    continue;
                }
                if (pen > limit)
                {
                    // Pushed through: let it go until it's out of the box
                    st.side[i] = Side.None;
                    st.passed[i] = true;
                    continue;
                }
                st.side[i] = side;
                switch (side)
                {
                    case Side.Front: pn = Mathf.Max(pn, pen); break;
                    case Side.Back: pn = Mathf.Min(pn, -pen); break;
                    case Side.Left: pr = Mathf.Min(pr, -pen); break;
                    case Side.Right: pr = Mathf.Max(pr, pen); break;
                    case Side.Bottom: pu = Mathf.Min(pu, -pen); break;
                    case Side.Top: pu = Mathf.Max(pu, pen); break;
                }
            }
            return box.normal * pn + box.right * pr + box.up * pu;
        }

        public static bool IsAnchor(Transform t)
        {
            return t != null && (t == anchors[0] || t == anchors[1]);
        }

        // Pushes the hand's held weapon or shield out of solid geometry, as an extra offset for the whole hand:
        // a ray from the drawn palm to each corner of its collider, and a corner past a surface pushes back along
        // that surface's normal (a few passes, deepest corner first)
        static Vector3 HeldPush(Transform anchor, Transform tracked, Vector3 offset, Vector3 palm)
        {
            Vector3 total = Vector3.zero;
            Vector3 current = anchor.position - tracked.position;   // the offset the held object has now
            foreach (GameObject held in new[] { Var.weaponObject, Var.offHandWeaponObject })
            {
                if (held == null || !held.activeInHierarchy || !held.transform.IsChildOf(anchor))
                    continue;
                if (held.GetComponent<BowDraw>() != null)
                    continue;   // a bow pivots while drawn; leave it
                foreach (Collider own in held.GetComponents<Collider>())
                {
                    if (own == null || !own.enabled || !Corners(own))
                        continue;
                    for (int pass = 0; pass < 3; pass++)
                    {
                        Vector3 shift = offset + total - current;
                        Vector3 origin = palm + total;
                        float deepest = 0f;
                        Vector3 normal = Vector3.zero;
                        foreach (Vector3 corner in corners)
                        {
                            Vector3 point = corner + shift;
                            RaycastHit hit;
                            if (!Ray(origin, point, out hit))
                                continue;
                            float d = Vector3.Dot(hit.point - point, hit.normal);
                            if (d > deepest)
                            {
                                deepest = d;
                                normal = hit.normal;
                            }
                        }
                        if (deepest <= 0f)
                            break;
                        total += normal * (deepest + Skin);
                    }
                }
            }
            return Vector3.ClampMagnitude(total, MaxHeldPush);
        }

        // The collider's box corners, in world space as it is now
        static bool Corners(Collider c)
        {
            Vector3 centre, size;
            BoxCollider box = c as BoxCollider;
            MeshCollider mesh = c as MeshCollider;
            if (box != null)
            {
                centre = box.center;
                size = box.size;
            }
            else if (mesh != null && mesh.sharedMesh != null)
            {
                centre = mesh.sharedMesh.bounds.center;
                size = mesh.sharedMesh.bounds.size;
            }
            else
                return false;   // the fist's sphere: the hand covers it
            Transform t = c.transform;
            Vector3 half = size * 0.5f;
            int i = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        corners[i++] = t.TransformPoint(centre + Vector3.Scale(half, new Vector3(x, y, z)));
            return true;
        }

        // Nearest solid hit on the way from origin to point
        static bool Ray(Vector3 origin, Vector3 point, out RaycastHit nearest)
        {
            nearest = default(RaycastHit);
            Vector3 dir = point - origin;
            float distance = dir.magnitude;
            if (distance < 1e-4f)
                return false;
            int count = Physics.RaycastNonAlloc(origin, dir / distance, castBuffer, distance, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = castBuffer[i];
                if (hit.distance >= best || !Solid(hit.collider)) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.MaxValue;
        }

        static bool Overlapping(Vector3 a, Vector3 b, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (Solid(overlapBuffer[i]))
                    return true;
            return false;
        }

        // Nearest solid hit of the capsule moving along dir. A hit at distance 0 means it starts touching or inside
        // something: when the start is known to be clear (only touching) that blocks (touching = true); when it
        // isn't (it starts inside) it's ignored, or the hand could never leave.
        static bool Cast(Vector3 a, Vector3 b, float radius, Vector3 dir, float distance, bool startClear, out RaycastHit nearest, out bool touching)
        {
            nearest = default(RaycastHit);
            touching = false;
            int count = Physics.CapsuleCastNonAlloc(a, b, radius, dir, castBuffer, distance + Skin, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = castBuffer[i];
                if (hit.distance >= best || !Solid(hit.collider)) continue;
                if (hit.distance <= 0f)
                {
                    if (!startClear) continue;
                    touching = true;
                }
                best = hit.distance;
                nearest = hit;
            }
            if (best > 0f) touching = false;
            return best < float.MaxValue;
        }

        // A clear place to start the sweep from when the last one is lost or inside something: along the line from
        // the head to the tracked hand, as far out as a small sphere gets, then back towards the head until the
        // hand's capsule fits. False (start inside) if it fits nowhere.
        static bool FromHead(Vector3 a, Vector3 b, float radius, Vector3 centre, Vector3 head, out Vector3 offset)
        {
            Vector3 dir = centre - head;
            float distance = dir.magnitude;
            Vector3 free = centre;
            if (distance > 1e-4f)
            {
                dir /= distance;
                int count = Physics.SphereCastNonAlloc(head, 0.02f, dir, castBuffer, distance, ~0, QueryTriggerInteraction.Collide);
                float best = distance;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = castBuffer[i];
                    if (hit.distance > 0f && hit.distance < best && Solid(hit.collider))
                        best = hit.distance;
                }
                free = head + dir * Mathf.Max(0f, best - Skin);
            }
            for (int k = 0; k <= 5; k++)
            {
                Vector3 p = Vector3.Lerp(free, head, k / 5f);
                offset = p - centre;
                if (!Overlapping(a + offset, b + offset, radius))
                    return true;
            }
            offset = free - centre;
            return false;
        }

        // World geometry the hand can't go through: not a trigger, not the player's own, not a character or a
        // loose object. Open action doors count: DFU makes them triggers so they can't push or trap the player's
        // body, but hands stop at them (and pushing one closes it, HandTouch).
        public static bool Solid(Collider c)
        {
            if (c == null || !c.enabled) return false;
            if (c.isTrigger) return c.GetComponent<DaggerfallActionDoor>() != null && !PhysicalClimbing.IsOwn(c.transform);
            if (c is CharacterController) return false;
            if (PhysicalClimbing.IsOwn(c.transform)) return false;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return false;
            if (c.GetComponentInParent<DaggerfallEntityBehaviour>() != null) return false;
            if (c.GetComponentInParent<MobilePersonNPC>() != null) return false;
            return true;
        }
    }
}
