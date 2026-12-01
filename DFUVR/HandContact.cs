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
    //   - the hand: a sphere round the grab pose's centre is swept from where the drawn hand was last frame (kept
    //     in VRParent's space, so walking and turning carry it) to the tracked hand, sliding along what it hits.
    //   - what it holds: its colliders are pushed out of the world (ComputePenetration), but never further away
    //     from the head, so a blade poked through a thin door isn't pushed out on the far side.
    // Everything that reads the tracked controller (climbing, the laser, weapon fitting, body slots) still gets
    // the controller, because the controller transforms themselves never move. Enemies, people, loose objects
    // and triggers aren't solid, so weapons still reach enemies.
    // Off while a menu or world menu is open (the panel may sit inside a wall) and while adjusting weapon fit.
    //
    // The contact is also what the touch-to-activate push reads (HandTouch): how far the tracked hand has gone
    // past the drawn one into the surface.
    public class HandContact : MonoBehaviour
    {
        const float Radius = 0.04f;          // the hand's sphere
        const float Skin = 0.002f;
        const float ResetDistance = 0.6f;     // drawn hand this far from the tracked one: start again from the head
        const float MaxHeldPush = 0.5f;
        const float TouchSpeed = 0.4f;        // m/s into a surface for a haptic tick

        static HandContact instance;
        static readonly Transform[] anchors = new Transform[2];
        static readonly Vector3[] lastLocal = new Vector3[2];      // drawn hand's centre last frame, VRParent space
        static readonly bool[] hasLast = new bool[2];
        static readonly bool[] blocked = new bool[2];
        static readonly RaycastHit[] contacts = new RaycastHit[2];
        static readonly float[] depth = new float[2];
        static readonly float[] nextTick = new float[2];
        static readonly RaycastHit[] castBuffer = new RaycastHit[32];
        static readonly Collider[] overlapBuffer = new Collider[32];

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
            bool off = Var.VRCamera == null || Var.VRParent == null || WeaponFit.Adjusting || ControllerPatch.isChanging
                || VRUIInput.IsUIOpen() || WorldMenu.AnyOpen || VRSettingsWindow.Blocking;
            for (int h = 0; h < 2; h++)
            {
                try { Solve((VRHand)h, off); }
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

            Transform space = Var.VRParent.transform;
            Vector3 head = Var.VRCamera.transform.position;
            Vector3 target = PhysicalClimbing.PalmPoint(hand);    // the tracked hand
            Vector3 start = hasLast[h] ? space.TransformPoint(lastLocal[h]) : head;
            if ((start - target).sqrMagnitude > ResetDistance * ResetDistance)
                start = head;

            // Sweep the hand from where it was towards the tracked hand, sliding along what it meets
            Vector3 pos = start;
            bool hitSomething = false;
            RaycastHit contact = default(RaycastHit);
            for (int i = 0; i < 3; i++)
            {
                Vector3 move = target - pos;
                if (hitSomething)
                    move = Vector3.ProjectOnPlane(move, contact.normal);
                float distance = move.magnitude;
                if (distance < 1e-5f) break;
                Vector3 dir = move / distance;
                RaycastHit hit;
                if (!Cast(pos, dir, distance, out hit))
                {
                    pos += move;
                    break;
                }
                pos += dir * Mathf.Max(0f, hit.distance - Skin);
                contact = hit;
                hitSomething = true;
            }

            Vector3 offset = pos - target;
            bool wasBlocked = blocked[h];
            blocked[h] = hitSomething && offset.sqrMagnitude > 1e-6f;
            contacts[h] = contact;
            depth[h] = blocked[h] ? Mathf.Max(0f, Vector3.Dot(target - pos, -contact.normal)) : 0f;

            // What the hand holds stays out of the world too, carrying the hand with it
            offset += HeldPush(hand, anchor, offset, head);

            anchor.position = handObject.transform.position + offset;
            lastLocal[h] = space.InverseTransformPoint(target + offset);
            hasLast[h] = true;

            // A light tick when the hand meets a surface with some speed
            if (blocked[h] && !wasBlocked && Time.unscaledTime >= nextTick[h])
            {
                float speed = Vector3.Dot(target - start, -contact.normal) / Mathf.Max(Time.deltaTime, 1e-3f);
                if (speed > TouchSpeed)
                {
                    VRControls.Haptic(hand, 0.02f, Mathf.Clamp(speed * 0.15f, 0.1f, 0.5f));
                    nextTick[h] = Time.unscaledTime + 0.15f;
                }
            }
        }

        // Pushes the hand's held weapon or shield out of solid geometry, as an extra offset for the whole hand
        static Vector3 HeldPush(VRHand hand, Transform anchor, Vector3 offset, Vector3 head)
        {
            Vector3 total = Vector3.zero;
            Vector3 current = anchor.position - anchor.parent.position;   // the offset the held object has now
            foreach (GameObject held in new[] { Var.weaponObject, Var.offHandWeaponObject })
            {
                if (held == null || !held.activeInHierarchy || !held.transform.IsChildOf(anchor))
                    continue;
                if (held.GetComponent<BowDraw>() != null)
                    continue;   // a bow pivots while drawn; leave it
                foreach (Collider own in held.GetComponents<Collider>())
                {
                    if (own == null || !own.enabled) continue;
                    MeshCollider mesh = own as MeshCollider;
                    if (mesh != null && !mesh.convex) continue;
                    Vector3 shift = offset + total - current;
                    Vector3 position = own.transform.position + shift;
                    Quaternion rotation = own.transform.rotation;
                    Bounds bounds = own.bounds;
                    bounds.center += shift;
                    int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, overlapBuffer, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                    {
                        Collider other = overlapBuffer[i];
                        if (other == null || !Solid(other)) continue;
                        Vector3 direction;
                        float distance;
                        if (!Physics.ComputePenetration(own, position, rotation, other, other.transform.position, other.transform.rotation, out direction, out distance))
                            continue;
                        // Never push it further from the head (through a thin wall or door to its far side)
                        if (Vector3.Dot(direction, head - position) < 0f)
                            continue;
                        Vector3 push = direction * distance;
                        total += push;
                        position += push;
                    }
                }
            }
            return Vector3.ClampMagnitude(total, MaxHeldPush);
        }

        static bool Cast(Vector3 origin, Vector3 dir, float distance, out RaycastHit nearest)
        {
            nearest = default(RaycastHit);
            int count = Physics.SphereCastNonAlloc(origin, Radius, dir, castBuffer, distance + Skin, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = castBuffer[i];
                // Already overlapping at the start (distance 0): not in the way, or the hand could never leave
                if (hit.distance <= 0f || hit.distance >= best) continue;
                if (!Solid(hit.collider)) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.MaxValue;
        }

        // World geometry the hand can't go through: not a trigger, not the player's own, not a character or a
        // loose object
        public static bool Solid(Collider c)
        {
            if (c == null || !c.enabled || c.isTrigger) return false;
            if (c is CharacterController) return false;
            if (PhysicalClimbing.IsOwn(c.transform)) return false;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return false;
            if (c.GetComponentInParent<DaggerfallEntityBehaviour>() != null) return false;
            if (c.GetComponentInParent<MobilePersonNPC>() != null) return false;
            return true;
        }
    }
}
