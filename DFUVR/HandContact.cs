using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // Solid hands: the drawn hand (and what it holds) stops at walls, doors and other solid world geometry while
    // the tracked controller goes on. Nothing physical is added: each hand has an anchor (a child of the tracked
    // controller) that everything drawn on the hand hangs from (the hand model, the controller model, held
    // weapons and shields, the watch), and each frame the anchor is moved back out of the world.
    //   - the hand: the shape of the pose it shows (HandShape: capsules filling its palm and fingers; a ball round
    //     the palm without the hand model) is swept from where the drawn hand was last frame (its offset from the
    //     tracked hand, kept in VRParent's space, so walking and turning carry it) to the tracked hand, sliding
    //     along what it hits. If it starts inside something (the hand turned into a wall, or a door swung into
    //     it) it's first backed out of that, or swept from the head instead, so it can't stay on the far side.
    //   - what it holds: a ray from the drawn palm to each corner of the weapon's or shield's collider; a corner
    //     past a surface pushes the hand back out along that surface's normal. Rays from the palm catch thin doors
    //     a blade is pushed through, which pushing out by overlap wouldn't.
    // Everything that reads the tracked controller (climbing, the laser, weapon fitting, body slots) still gets
    // the controller, because the controller transforms themselves never move. Enemies, people, loose objects
    // and triggers (other than open doors) aren't solid, so weapons still reach enemies.
    // While a menu, world menu or the VR settings window is open the world isn't solid (the panel may sit inside a
    // wall) but the menus are (SolvePanels), and a hand carrying one is drawn closed round its edge (HoldPanel), the
    // only time the anchor is turned as well as moved. Off while adjusting weapon fit.
    //
    // The contact is also what the touch-to-activate push reads (HandTouch): how far the tracked hand has gone
    // past the drawn one into the surface.
    public class HandContact : MonoBehaviour
    {
        const float Radius = 0.04f;          // the hand's sphere without the hand model
        const float Skin = 0.004f;           // the swept shape stops this far off a surface...
        const float Inset = 0.003f;          // ...and is this much thinner than the hand: the drawn skin meets it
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
        // The hand's shape in the world, at the tracked hand
        static HandShape ball;
        static int capsules;
        static Vector3[] capsuleA = new Vector3[0], capsuleB = new Vector3[0];
        static float[] capsuleRadius = new float[0];
        // Whether a collider is solid, as found this frame
        static readonly Dictionary<Collider, bool> solidity = new Dictionary<Collider, bool>();
        // The drawn hand's offset last frame, whatever held it (VRParent space)
        static readonly Vector3[] drawn = new Vector3[2];
        // What holds the drawn hand back this frame, for the newer tracked pose before rendering (OnBeforeRender):
        // each surface's normal and how far back it holds it, the offset, and where the tracked hand was (VRParent
        // space: the player moving in between isn't the hand moving)
        static readonly List<KeyValuePair<Vector3, float>>[] holds = { new List<KeyValuePair<Vector3, float>>(), new List<KeyValuePair<Vector3, float>>() };
        static readonly Vector3[] heldOffset = new Vector3[2], heldFrom = new Vector3[2];
        // The anchor's turn from the tracked hand: to a carried menu's edge, and back once it's let go
        static readonly Quaternion[] turns = { Quaternion.identity, Quaternion.identity };
        const float TurnBack = 540f;         // degrees a second
        // Carrying a menu: where it's drawn (world), and the hand as it was drawn when it took it (its offset in
        // VRParent's space, and its turn)
        static readonly bool[] carrying = new bool[2];
        static readonly Vector3[] carriedAt = new Vector3[2], takenOffset = new Vector3[2];
        static readonly Quaternion[] carriedTurn = new Quaternion[2], takenTurn = new Quaternion[2];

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

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        // The controllers take a newer pose just before rendering, and the drawn hands with them: a held one is kept
        // on its surface, so it neither dips into it nor lifts off while the real hand moves
        static void OnBeforeRender()
        {
            if (Var.VRParent == null) return;
            Transform space = Var.VRParent.transform;
            for (int h = 0; h < 2; h++)
            {
                if (anchors[h] == null) continue;
                if (carrying[h])
                {
                    // With the menu, which was placed for the hand's earlier pose
                    anchors[h].SetPositionAndRotation(carriedAt[h], carriedTurn[h]);
                    continue;
                }
                if (holds[h].Count == 0) continue;
                Vector3 tracked = anchors[h].parent.position, offset = heldOffset[h];
                Vector3 moved = space.TransformVector(space.InverseTransformPoint(tracked) - heldFrom[h]);
                foreach (KeyValuePair<Vector3, float> hold in holds[h])
                    offset += hold.Key * (Mathf.Max(0f, hold.Value - Vector3.Dot(moved, hold.Key)) - hold.Value);
                anchors[h].position = tracked + offset;
            }
        }

        // Draws the hand at an offset from the tracked hand
        static void Draw(int h, Transform tracked, Transform space, Vector3 offset)
        {
            anchors[h].localRotation = turns[h];
            anchors[h].position = tracked.position + offset;
            drawn[h] = space.InverseTransformVector(offset);
            heldOffset[h] = offset;
            heldFrom[h] = space.InverseTransformPoint(tracked.position);
        }

        // The shape of the pose the hand shows, and where it is in the world (the axes carry its scale). Without
        // the hand model, a ball round the palm.
        static HandShape ShapeOf(VRHand hand, Transform tracked, out PanelPose pose)
        {
            Vector3 position;
            Quaternion rotation;
            HandShape shape;
            if (HandSkeleton.TryGetShape(hand, out position, out rotation, out shape))
            {
                position = turns[(int)hand] * position;
                rotation = turns[(int)hand] * rotation;
                pose.origin = tracked.TransformPoint(position);
                pose.x = tracked.TransformVector(rotation * Vector3.right);
                pose.y = tracked.TransformVector(rotation * Vector3.up);
                pose.z = tracked.TransformVector(rotation * Vector3.forward);
                return shape;
            }
            if (ball == null) ball = HandShape.Ball(Radius);
            float scale = tracked.lossyScale.x;
            pose.origin = PhysicalClimbing.PalmPoint(hand);
            pose.x = Vector3.right * scale;
            pose.y = Vector3.up * scale;
            pose.z = Vector3.forward * scale;
            return ball;
        }

        void LateUpdate()
        {
            bool off = Var.VRCamera == null || Var.VRParent == null || WeaponFit.Adjusting;
            // With a menu up the world isn't solid (the panel may sit inside a wall), but the menus are
            bool menus = VRUIInput.IsUIOpen() || WorldMenu.AnyOpen || VRSettingsWindow.Blocking;
            solidity.Clear();
            if (!off && menus) FindMenus();
            for (int h = 0; h < 2; h++)
            {
                holds[h].Clear();
                try
                {
                    if (!off && menus && HoldPanel((VRHand)h)) continue;
                    carrying[h] = false;
                    if (!off && menus && TurnHand((VRHand)h)) continue;
                    turns[h] = Quaternion.RotateTowards(turns[h], Quaternion.identity, TurnBack * Time.unscaledDeltaTime);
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
            if (anchors[h] != null)
            {
                anchors[h].localPosition = Vector3.zero;
                anchors[h].localRotation = Quaternion.identity;
            }
            turns[h] = Quaternion.identity;
            carrying[h] = false;
            blocked[h] = false;
            hasLast[h] = false;
            depth[h] = 0f;
            drawn[h] = Vector3.zero;
            holds[h].Clear();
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

            // The tracked hand's shape
            Transform tracked = handObject.transform;
            PanelPose pose;
            HandShape shape = ShapeOf(hand, tracked, out pose);
            float scale = pose.x.magnitude;
            Vector3 centre = pose.Point(shape.centre);

            Transform space = Var.VRParent.transform;
            Vector3 offset = hasLast[h] ? space.TransformVector(lastOffset[h]) : Vector3.zero;
            Vector3 start = centre + offset;
            bool near = hasLast[h] && offset.sqrMagnitude <= ResetDistance * ResetDistance;
            bool hitSomething = false;
            RaycastHit contact = default(RaycastHit);
            if (near && !AnySolid(centre + offset * 0.5f, shape.radius * scale + offset.magnitude * 0.5f + Skin * 2f))
                offset = Vector3.zero;   // nothing round the hand, from where it was drawn to where it is
            else
            {
                PlaceCapsules(shape, pose, scale);
                Vector3 head = Var.VRCamera.transform.position;
                bool clear = near && !Overlapping(offset);
                // Turned into what it was touching: back out of it a little
                if (!clear && near)
                    clear = BackOut(blocked[h] ? contacts[h].normal : Vector3.zero, (head - centre).normalized, ref offset);
                if (!clear)
                    clear = FromHead(centre, head, out offset);
                start = centre + offset;

                // Sweep the hand from where it was towards the tracked hand, sliding along what it meets
                for (int i = 0; i < 4; i++)
                {
                    Vector3 move = -offset;
                    if (hitSomething)
                        move = Vector3.ProjectOnPlane(move, contact.normal);
                    float distance = move.magnitude;
                    if (distance < 1e-5f) break;
                    Vector3 dir = move / distance;
                    RaycastHit hit;
                    bool touching;
                    if (!Cast(offset, dir, distance, clear, out hit, out touching))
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
                    // Up to it, then back off along its normal, so however slanting the approach there's a gap the
                    // next frame's sweep can see
                    float along = Mathf.Min(hit.distance, distance);
                    float gap = (hit.distance - along) * -Vector3.Dot(dir, hit.normal);
                    offset += dir * along + hit.normal * Mathf.Max(0f, Skin - gap);
                    contact = hit;
                    hitSomething = true;
                }
            }

            bool wasBlocked = blocked[h];
            blocked[h] = hitSomething && offset.sqrMagnitude > 1e-6f;
            contacts[h] = contact;
            depth[h] = blocked[h] ? Mathf.Max(0f, Vector3.Dot(offset, contact.normal)) : 0f;

            if (blocked[h]) holds[h].Add(new KeyValuePair<Vector3, float>(contact.normal, depth[h]));

            // What the hand holds stays out of the world too, carrying the hand with it
            Vector3 held = HeldPush(anchor, tracked, offset, centre + offset);
            offset += held;
            if (held.sqrMagnitude > 1e-8f) holds[h].Add(new KeyValuePair<Vector3, float>(held.normalized, held.magnitude));

            Draw(h, tracked, space, offset);
            lastOffset[h] = drawn[h];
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
        // exactly its visible size: its front the 3D surface (the plate, a key, a scroll thumb's top, the floor of a
        // well), its sides and back the stone block's. The drawn hand, in its own shape at whatever angle it's
        // held, stops where its skin meets one (PanelContact), while the tracked hand goes on (pokes read the
        // tracked fingertip, HandSkeleton.TryGetPokePoint, so they still press), up to PanelMaxBehind past it; then
        // it's let through until it's out of the box again. A pointing finger goes down into a key's well with the
        // key, and the rest of the hand follows it as far.
        public const float PanelMaxBehind = 0.25f;   // tracked hand this far past a face: let go
        // A hand that slips off a menu, or is let through, goes back to the tracked one this fast (m/s)
        const float CatchUp = 3f;

        // A menu's solid box: its face's corner (bottom left, on the face), the face's right and up axes and its
        // outward normal, the face's width and height, the box's depth behind it, how far its sides reach in front of
        // it (rim) and the most anything on the face stands out (world metres)
        public struct SolidBox
        {
            public Vector3 corner, right, up, normal;
            public float width, height, depth, rim, highest;

            public Vector3 Axes(Vector3 v) { return new Vector3(Vector3.Dot(v, right), Vector3.Dot(v, up), Vector3.Dot(v, normal)); }
            public Vector3 World(Vector3 v) { return right * v.x + up * v.y + normal * v.z; }
        }

        // One of a menu's boxes, with each hand's contact with it
        class MenuBox : IPanelSurface
        {
            public WorldMenu menu;   // null: the game panel, or what's there in its place:
            public bool book;        // the spell maker's (SpellAltar)
            public SolidBox box;
            public readonly PanelContact[] hands = { new PanelContact(), new PanelContact() };

            public float Surface(Vector3 world, bool keys)
            {
                return book ? SpellAltar.SurfaceAt(world) : menu != null ? menu.SurfaceAt(world, keys) : Panel3D.SurfaceAt(world, keys);
            }

            public float HeightAt(float x, float y) { return Surface(box.corner + box.right * x + box.up * y, true); }
        }

        static readonly Dictionary<Object, List<MenuBox>> menuBoxes = new Dictionary<Object, List<MenuBox>>();
        static readonly List<MenuBox> shown = new List<MenuBox>();
        static readonly List<SolidBox> parts = new List<SolidBox>();

        // This frame's shown menus
        static void FindMenus()
        {
            shown.Clear();
            SolidBox box;
            parts.Clear();
            if (VRUIInput.TryGetSolidBox(out box))
            {
                parts.Add(box);
                Show(VRUIInput.PanelCollider, null);
            }
            if (SpellAltar.TryGetBox(out box))
            {
                parts.Clear();
                parts.Add(box);
                Show(SpellAltar.SolidKey, null, true);
            }
            foreach (WorldMenu menu in WorldMenu.Shown())
            {
                parts.Clear();
                menu.AddSolidBoxes(parts);
                Show(menu, menu);
            }
        }

        static void Show(Object key, WorldMenu menu, bool book = false)
        {
            List<MenuBox> boxes;
            if (!menuBoxes.TryGetValue(key, out boxes)) menuBoxes[key] = boxes = new List<MenuBox>();
            for (int i = 0; i < parts.Count; i++)
            {
                if (i == boxes.Count) boxes.Add(new MenuBox { menu = menu, book = book });
                boxes[i].box = parts[i];
                shown.Add(boxes[i]);
            }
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
            Transform tracked = handObject.transform, space = Var.VRParent.transform;
            PanelPose pose;
            HandShape shape = ShapeOf(hand, tracked, out pose);
            float scale = Mathf.Max(0.01f, Var.worldScale), dt = Time.unscaledDeltaTime;
            bool pointing = HandSkeleton.ShowsPointing(hand);

            // From last frame's offset, back towards the tracked hand
            Vector3 offset = Vector3.MoveTowards(space.TransformVector(drawn[h]), Vector3.zero, CatchUp * scale * dt);
            // A finger on one of the spell maker's floating cards stops there: they aren't solid to the rest of the hand. The
            // potion maker's iron pot is
            Vector3 front;
            float past;
            if (PanelStandIn.TryRest(hand, pointing, out front, out past))
            {
                float back = Vector3.Dot(offset, front);
                if (back < past) offset += front * (past - back);
                holds[h].Add(new KeyValuePair<Vector3, float>(front, past));
            }
            // Twice round when there are several: a menu can push the hand into the one beside it
            for (int round = 0; round < 2; round++)
            {
                bool moved = false;
                foreach (MenuBox m in shown)
                {
                    if (m.menu != null && m.menu.RidesOn(hand)) continue;
                    float fingerLimit = float.PositiveInfinity, sink = 0f;
                    if (pointing) Finger(hand, m, scale, out fingerLimit, out sink);
                    PanelContact.Box box = new PanelContact.Box
                    {
                        width = m.box.width, height = m.box.height, depth = m.box.depth, rim = m.box.rim, highest = m.box.highest, surface = m,
                    };
                    Vector3 wanted = m.box.Axes(offset);
                    Vector3 found = m.hands[h].Solve(shape, InBox(pose, m.box), wanted, box, fingerLimit, sink, dt, scale,
                        PanelMaxBehind * scale, Time.frameCount, round > 0);
                    if ((found - wanted).sqrMagnitude < 1e-10f) continue;
                    offset = m.box.World(found);
                    moved = true;
                }
                if (!moved || shown.Count < 2) break;
            }
            foreach (MenuBox m in shown)
            {
                if (m.menu != null && m.menu.RidesOn(hand)) continue;
                PanelContact contact = m.hands[h];
                Vector3 inBox = m.box.Axes(offset);
                contact.Commit(shape, InBox(pose, m.box), inBox, Time.frameCount);
                // The surfaces holding it, one along each of the box's axes
                for (int axis = 0; axis < 3; axis++)
                {
                    float back = contact.Normal[axis] * inBox[axis];
                    if (back <= 0f) continue;
                    Vector3 normal = Vector3.zero;
                    normal[axis] = contact.Normal[axis];
                    holds[h].Add(new KeyValuePair<Vector3, float>(m.box.World(normal), back));
                }
            }
            Draw(h, tracked, space, offset);
        }

        // A hand that carries a menu closes round it anew: it's drawn there from how it's drawn now
        public static void Retake(VRHand hand) { carrying[(int)hand] = false; }

        // A hand carrying a menu by its edge (PanelGrip) is drawn closed round that edge, wherever the menu is, and
        // nothing is solid to it. False when it isn't carrying one.
        static bool HoldPanel(VRHand hand)
        {
            int h = (int)hand;
            Vector3 point, at, outward, local;
            Quaternion rotation, localRotation;
            float settled;
            WorldMenu menu;
            bool right;
            GameObject handObject = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            if (anchors[h] == null || handObject == null || !PanelGrip.TryGetHand(hand, out point, out at, out rotation, out settled, out outward, out menu))
                return false;
            Transform tracked = handObject.transform, space = Var.VRParent.transform;
            if (!carrying[h])
            {
                takenOffset[h] = drawn[h];
                takenTurn[h] = turns[h];
            }
            blocked[h] = false;
            hasLast[h] = false;
            depth[h] = 0f;
            carrying[h] = true;
            if (HandSkeleton.TryGetGlove(hand, out local, out localRotation, out right))
            {
                local = (local + localRotation * at) * tracked.lossyScale.x;
                // From where it was drawn, over the moment the menu takes to come into the palm
                Quaternion wasTurn = tracked.rotation * takenTurn[h];
                Vector3 was = tracked.position + space.TransformVector(takenOffset[h]) + wasTurn * local;
                Quaternion turn = Quaternion.Slerp(wasTurn, rotation * Quaternion.Inverse(localRotation), settled);
                turns[h] = Quaternion.Inverse(tracked.rotation) * turn;
                Draw(h, tracked, space, Vector3.Lerp(was, point, settled) - turn * local - tracked.position);
            }
            else
            {
                // No hand model: the controller, with the menu's edge at it
                turns[h] = Quaternion.identity;
                Draw(h, tracked, space, Vector3.zero);
            }
            carriedAt[h] = anchors[h].position;
            carriedTurn[h] = anchors[h].rotation;

            // For when it lets go: it's outside the side it holds (the automap's console isn't solid)
            if (PanelGrip.HoldsConsole(hand)) return true;
            PanelPose pose;
            HandShape shape = ShapeOf(hand, tracked, out pose);
            pose.origin += anchors[h].position - tracked.position;
            foreach (MenuBox m in shown)
                if (m.menu == menu)
                    m.hands[h].Carry(shape, InBox(pose, m.box), m.box.Axes(point + outward * 0.03f * Var.worldScale - m.box.corner), Time.frameCount);
            return true;
        }

        // A hand with the potion maker's open book on it is turned and drawn nearer with that, and nothing is solid to it.
        // False when it hasn't
        static bool TurnHand(VRHand hand)
        {
            int h = (int)hand;
            Quaternion turn;
            Vector3 at;
            GameObject handObject = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            if (anchors[h] == null || handObject == null || !PanelStandIn.TryTurn(hand, out turn, out at)) return false;
            Transform tracked = handObject.transform, space = Var.VRParent.transform;
            blocked[h] = false;
            hasLast[h] = false;
            depth[h] = 0f;
            turns[h] = turn;
            // (from wherever something held it back before)
            Draw(h, tracked, space, Vector3.MoveTowards(space.TransformVector(drawn[h]), tracked.TransformVector(at), 4f * CatchUp * Mathf.Max(0.01f, Var.worldScale) * Time.unscaledDeltaTime));
            return true;
        }

        static PanelPose InBox(PanelPose pose, SolidBox box)
        {
            return new PanelPose { origin = box.Axes(pose.origin - box.corner), x = box.Axes(pose.x), y = box.Axes(pose.y), z = box.Axes(pose.z) };
        }

        // A pointing finger over a key (or an item slot's well): it goes into the well, not held by the stone round it,
        // and the curled fingers beside it may sink into the plate as far as it pushes the key down. Over something
        // else sunk into the stone (Panel3D.InTrough) it goes down to that.
        static void Finger(VRHand hand, MenuBox m, float scale, out float limit, out float sink)
        {
            limit = float.PositiveInfinity;
            sink = 0f;
            if (m.book) return;   // (its pages have no wells: the finger rests on a slip and goes in with it)
            Vector3 tip;
            if (!HandSkeleton.TryGetPokePoint(hand, m.box.normal, out tip)) return;
            Vector3 at = m.box.Axes(tip - m.box.corner);
            if (at.x < 0f || at.x > m.box.width || at.y < 0f || at.y > m.box.height) return;
            Vector3 onFace = tip - m.box.normal * at.z;
            float here = m.Surface(onFace, false);
            if (here > 0f)
            {
                if (m.menu == null && Panel3D.InTrough(onFace)) limit = here;
                return;
            }
            limit = 0f;
            // The key's top at rest: higher on a game window's platform, lower on the quick menu
            float top = Mathf.Min(m.menu == null ? Panel3D.LaserSurfaceAt(onFace) : Surface3D.ButtonHeight * scale, m.box.highest);
            sink = Mathf.Clamp(top - at.z, 0f, top);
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
                if (hit.distance >= best || !IsSolid(hit.collider)) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.MaxValue;
        }

        // Solid, remembered for the frame
        static bool IsSolid(Collider c)
        {
            if (c == null) return false;
            bool solid;
            if (!solidity.TryGetValue(c, out solid)) solidity[c] = solid = Solid(c);
            return solid;
        }

        // Anything solid within a ball (or too much there to tell)
        static bool AnySolid(Vector3 centre, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(centre, radius, overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            if (count >= overlapBuffer.Length) return true;
            for (int i = 0; i < count; i++)
                if (IsSolid(overlapBuffer[i])) return true;
            return false;
        }

        // The hand's capsules at the tracked hand, for Overlapping and Cast
        static void PlaceCapsules(HandShape shape, PanelPose pose, float scale)
        {
            HandShape.Capsule[] all = shape.capsules;
            capsules = all.Length;
            if (capsuleA.Length < capsules)
            {
                capsuleA = new Vector3[capsules];
                capsuleB = new Vector3[capsules];
                capsuleRadius = new float[capsules];
            }
            for (int i = 0; i < capsules; i++)
            {
                capsuleA[i] = pose.Point(all[i].a);
                capsuleB[i] = pose.Point(all[i].b);
                capsuleRadius[i] = Mathf.Max(0.001f, (all[i].radius - Inset) * scale);
            }
        }

        // The hand's shape, offset from the tracked hand, touches something solid
        static bool Overlapping(Vector3 offset)
        {
            for (int k = 0; k < capsules; k++)
            {
                int count = Physics.OverlapCapsuleNonAlloc(capsuleA[k] + offset, capsuleB[k] + offset, capsuleRadius[k], overlapBuffer, ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < count; i++)
                    if (IsSolid(overlapBuffer[i]))
                        return true;
            }
            return false;
        }

        // Nearest solid hit of the hand's shape moving along dir from offset. A hit at distance 0 means it starts
        // touching or inside something: when the start is known to be clear (only touching) that blocks (touching =
        // true); when it isn't (it starts inside) it's ignored, or the hand could never leave.
        static bool Cast(Vector3 offset, Vector3 dir, float distance, bool startClear, out RaycastHit nearest, out bool touching)
        {
            nearest = default(RaycastHit);
            touching = false;
            float reach = distance + Skin, best = float.MaxValue;
            for (int k = 0; k < capsules; k++)
            {
                int count = Physics.CapsuleCastNonAlloc(capsuleA[k] + offset, capsuleB[k] + offset, capsuleRadius[k], dir, castBuffer,
                    Mathf.Min(reach, best), ~0, QueryTriggerInteraction.Collide);
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = castBuffer[i];
                    if (hit.distance >= best || !IsSolid(hit.collider)) continue;
                    if (hit.distance <= 0f)
                    {
                        if (!startClear) continue;
                        touching = true;
                    }
                    best = hit.distance;
                    nearest = hit;
                }
                if (best <= 0f) break;
            }
            return best < float.MaxValue;
        }

        // Backs the hand's shape out of what it has turned into, a little way: off what it was touching, else towards
        // the head. The sweep then brings it up to the surface again.
        static bool BackOut(Vector3 normal, Vector3 toHead, ref Vector3 offset)
        {
            for (float distance = 0.005f; distance < 0.1f; distance *= 2f)
            {
                if (normal != Vector3.zero && !Overlapping(offset + normal * distance))
                {
                    offset += normal * distance;
                    return true;
                }
                if (!Overlapping(offset + toHead * distance))
                {
                    offset += toHead * distance;
                    return true;
                }
            }
            return false;
        }

        // A clear place to start the sweep from when the last one is lost or inside something: along the line from
        // the head to the tracked hand, as far out as a small sphere gets, then back towards the head until the
        // hand's shape fits. False (start inside) if it fits nowhere.
        static bool FromHead(Vector3 centre, Vector3 head, out Vector3 offset)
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
                    if (hit.distance > 0f && hit.distance < best && IsSolid(hit.collider))
                        best = hit.distance;
                }
                free = head + dir * Mathf.Max(0f, best - Skin);
            }
            for (int k = 0; k <= 5; k++)
            {
                Vector3 p = Vector3.Lerp(free, head, k / 5f);
                offset = p - centre;
                if (!Overlapping(offset))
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
