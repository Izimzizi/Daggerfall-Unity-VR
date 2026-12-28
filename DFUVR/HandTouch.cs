using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.Questing;
using DaggerfallWorkshop.Utility;
using HarmonyLib;
using UnityEngine;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // Touch to activate: the hands work doors, people and things by touching them, through DFU's own
    // PlayerActivate (so the interaction mode, locks, lockpicking, shop hours, quest clicks and the rest stay
    // DFU's). The touched object's hit replaces PlayerActivate's view-centre raycast for that one activation.
    //   - grip with an empty hand on something activatable (within GripReach of the palm): doors, levers and
    //     switches, people, enemies (info, pickpocketing), loot and corpses, bulletin boards, ladders, shelves,
    //     quest objects, and in Info mode a building's walls.
    //   - push: an open, empty hand moved PushDepth into a solid fixture (doors, open ones too, levers and
    //     switches, bulletin boards, ladders, shelves; not people or loot) within PushTime of touching it and at
    //     PushSpeed at some point, the way a door is shoved or a button pressed. The hand's movement is measured
    //     relative to the body, so walking into a door with a still hand, brushing past, leaning on or slowly
    //     drifting into something doesn't count, and the hand has to come back out before it pushes again.
    //   - a main-hand grip that touched nothing (no activatable thing, no climbing hold, no body slot, sheath
    //     or weapon on the back) still activates what the view centre points at, on release, as before.
    // Not with a weapon or shield shown in that hand, while climbing, while a menu, world menu or the VR settings
    // window is open, or while a non-touch spell is ready (activating would cast it).
    public static class HandTouch
    {
        const float GripReach = 0.08f;     // palm to an activatable thing for grip
        const float PushDepth = 0.05f;     // the hand moved this far into a fixture after touching it (body space)
        const float PushTime = 0.4f;       // from touching to PushDepth, at most (a deliberate press)
        const float PushSpeed = 0.6f;      // m/s into the surface, at least once during the press (body space)
        const float RearmDepth = 0.01f;    // back out to this before pushing again
        const float Cooldown = 0.6f;
        const float PendingFrames = 5;

        static readonly bool[] prevGrip = new bool[2];
        static readonly bool[] gripSeen = new bool[2];        // this grip's press was seen here
        static readonly bool[] gripUsed = new bool[2];        // this grip touched or held something
        static readonly bool[] armed = { true, true };
        static readonly float[] touchStart = new float[2];
        static readonly Vector3[] touchLocal = new Vector3[2];   // the hand where it touched, VRParent space
        static readonly Vector3[] lastLocal = new Vector3[2];
        static readonly bool[] hasLastLocal = new bool[2];
        static readonly float[] maxSpeed = new float[2];
        static readonly float[] nextAllowed = new float[2];
        static readonly Collider[] overlap = new Collider[32];
        static int lastTickFrame = -10;

        static bool hasPending;
        static RaycastHit pending;
        static int pendingFrame;

        // This grip did something else (a punch), so letting it go doesn't activate anything
        public static void UseGrip(VRHand hand) { gripUsed[(int)hand] = true; }

        // Called once a frame from the gameplay input patch (not while a window is open)
        public static void Tick(List<Actions> currentActions)
        {
            if (Time.frameCount - lastTickFrame > 1)
            {
                // A window was open or the game was paused: forget grips pressed meanwhile
                for (int h = 0; h < 2; h++)
                {
                    prevGrip[h] = VRControls.Grip((VRHand)h);
                    gripSeen[h] = false;
                    hasLastLocal[h] = false;
                }
            }
            lastTickFrame = Time.frameCount;

            bool adjusting = WeaponFit.Adjusting || VRSettingsWindow.Blocking || SheathPlacer.Active;   // adjusting the weapon fit and the VR settings window use grip
            bool canTouch = !adjusting && !VRUIInput.IsUIOpen() && !PhysicalClimbing.Engaged && !WorldMenu.AnyOpen && !NonTouchSpellReady()
                && Var.VRCamera != null && GameManager.Instance.PlayerActivate != null;

            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                bool grip = VRControls.Grip(hand) && !adjusting;
                bool pressed = grip && !prevGrip[h];
                bool released = !grip && prevGrip[h];
                prevGrip[h] = grip;
                bool empty = !HeldWeapons.HoldingShown(hand);

                if (pressed)
                {
                    gripSeen[h] = true;
                    gripUsed[h] = AtBodyGrip(hand);
                    RaycastHit hit;
                    if (gripUsed[h])
                        Log(hand, "grip at a body slot, sheath or back grip");
                    else if (!canTouch || !empty)
                        Log(hand, "grip, touch off: " + WhyOff(adjusting, empty));
                    else if (FindTouched(hand, out hit))
                    {
                        Log(hand, "grip on '" + hit.transform.name + "'");
                        Activate(hand, hit, currentActions);
                        gripUsed[h] = true;
                    }
                    else
                        Log(hand, "grip, nothing to use within reach");
                }
                if (grip && PhysicalClimbing.Holding(hand))
                    gripUsed[h] = true;

                // The view-centre activation of before, for a main-hand grip that touched nothing
                if (released && hand == VRControls.Dominant && gripSeen[h] && !gripUsed[h])
                    currentActions.Add(Actions.ActivateCenterObject);
                if (released)
                    gripSeen[h] = false;

                Push(hand, canTouch && empty && !grip, currentActions);
            }
        }

        static void Log(VRHand hand, string what)
        {
            Plugin.LoggerInstance.LogInfo("Touch (" + hand + "): " + what);
        }

        static string WhyOff(bool adjusting, bool empty)
        {
            if (!empty) return "holding a weapon or shield";
            if (adjusting) return "adjusting weapon fit or settings window";
            if (VRUIInput.IsUIOpen()) return "menu open";
            if (PhysicalClimbing.Engaged) return "climbing";
            if (WorldMenu.AnyOpen) return "world menu open";
            if (NonTouchSpellReady()) return "spell ready";
            return "no camera or PlayerActivate";
        }

        // Only the hand's own movement counts, measured in the body's space (VRParent): walking into a door with
        // a still hand drives the tracked hand through it too, but that isn't a push.
        static void Push(VRHand hand, bool allowed, List<Actions> currentActions)
        {
            int h = (int)hand;
            Transform space = Var.VRParent != null ? Var.VRParent.transform : null;
            if (space == null) return;
            Vector3 local = space.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand));
            Vector3 velocity = hasLastLocal[h] ? space.TransformVector(local - lastLocal[h]) / Mathf.Max(Time.deltaTime, 1e-3f) : Vector3.zero;
            lastLocal[h] = local;
            hasLastLocal[h] = true;

            float depth = HandContact.Depth(hand);
            if (depth < RearmDepth)
            {
                armed[h] = true;
                touchStart[h] = -1f;
                return;
            }
            Vector3 inward = -HandContact.Contact(hand).normal;
            if (touchStart[h] < 0f)
            {
                touchStart[h] = Time.time;
                touchLocal[h] = local;
                maxSpeed[h] = 0f;
            }
            maxSpeed[h] = Mathf.Max(maxSpeed[h], Vector3.Dot(velocity, inward));
            float pushed = Vector3.Dot(space.TransformVector(local - touchLocal[h]), inward);
            if (!allowed || !armed[h] || pushed < PushDepth)
                return;
            armed[h] = false;   // one push per press, whatever happens
            if (Time.time - touchStart[h] > PushTime || maxSpeed[h] < PushSpeed || Time.unscaledTime < nextAllowed[h])
            {
                Log(hand, "press too slow to push (" + maxSpeed[h].ToString("0.00") + " m/s)");
                return;
            }

            RaycastHit contact = HandContact.Contact(hand);
            RaycastHit hit;
            if (contact.collider != null && RayTo(contact.collider, contact.point, contact.normal, out hit) && Activatable(hit, false))
            {
                Log(hand, "push on '" + hit.transform.name + "'");
                Activate(hand, hit, currentActions);
            }
            else
                Log(hand, "push on '" + (contact.collider != null ? contact.collider.name : "nothing") + "', not usable by pushing");
        }

        static void Activate(VRHand hand, RaycastHit hit, List<Actions> currentActions)
        {
            // PlayerActivate acts on the action's release, the next frame, and takes this hit then
            pending = hit;
            hasPending = true;
            pendingFrame = Time.frameCount;
            currentActions.Add(Actions.ActivateCenterObject);
            nextAllowed[(int)hand] = Time.unscaledTime + Cooldown;
            VRControls.Haptic(hand, 0.04f, 0.6f);
        }

        // The touched object's hit, in place of PlayerActivate's own raycast
        public static bool TakePending(out RaycastHit hit)
        {
            hit = pending;
            if (!hasPending)
                return false;
            hasPending = false;
            return Time.frameCount - pendingFrame <= PendingFrames && hit.collider != null;
        }

        // The nearest activatable thing within reach of the hand's palm
        static bool FindTouched(VRHand hand, out RaycastHit best)
        {
            best = default(RaycastHit);
            Vector3 palm = PhysicalClimbing.PalmPoint(hand);
            Vector3 head = Var.VRCamera.transform.position;
            int count = Physics.OverlapSphereNonAlloc(palm, GripReach, overlap, ~0, QueryTriggerInteraction.Collide);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider c = overlap[i];
                if (c == null || !c.enabled || PhysicalClimbing.IsOwn(c.transform))
                    continue;
                RaycastHit hit;
                Vector3 towardHead = head - palm;
                Vector3 normal = towardHead.sqrMagnitude > 1e-6f ? towardHead.normalized : Vector3.up;
                if (!RayTo(c, palm, normal, out hit) && !RayFrom(c, head, ClosestPoint(c, palm), out hit))
                    continue;
                if (!Activatable(hit, true))
                    continue;
                float distance = (hit.point - palm).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = hit;
                }
            }
            return bestDistance < float.MaxValue;
        }

        // A hit on that collider at a point: a ray back onto it from a little way out along the normal
        static bool RayTo(Collider c, Vector3 point, Vector3 normal, out RaycastHit hit)
        {
            if (RayFrom(c, point + normal * 0.15f, point, out hit))
                return true;
            Vector3 closest = ClosestPoint(c, point);
            return RayFrom(c, point + normal * 0.3f, closest, out hit);
        }

        static bool RayFrom(Collider c, Vector3 origin, Vector3 toward, out RaycastHit hit)
        {
            hit = default(RaycastHit);
            Vector3 dir = toward - origin;
            float distance = dir.magnitude;
            if (distance < 1e-4f)
                return false;
            return c.Raycast(new Ray(origin, dir / distance), out hit, distance + 0.3f);
        }

        static Vector3 ClosestPoint(Collider c, Vector3 point)
        {
            MeshCollider mesh = c as MeshCollider;
            if (mesh != null && !mesh.convex)
                return c.bounds.ClosestPoint(point);
            return c.ClosestPoint(point);
        }

        // Whether PlayerActivate would do something with this hit. Push (grip false) only works fixtures.
        static bool Activatable(RaycastHit hit, bool grip)
        {
            Transform t = hit.transform;
            if (t == null) return false;
            if (t.GetComponent<DaggerfallActionDoor>() != null) return true;
            if (t.GetComponent<DaggerfallAction>() != null) return true;
            if (t.GetComponent<DaggerfallBulletinBoard>() != null) return true;
            if (t.GetComponent<DaggerfallLadder>() != null || t.GetComponent<DaggerfallBookshelf>() != null) return true;
            if (t.GetComponent<IPlayerActivable>() != null) return true;
            StaticDoor door;
            DaggerfallStaticDoors doors = t.GetComponent<DaggerfallStaticDoors>() ?? t.GetComponentInParent<DaggerfallStaticDoors>();
            if (doors != null && doors.HasHit(hit.point, out door)) return true;
            if (!grip) return false;

            QuestResourceBehaviour quest = t.GetComponent<QuestResourceBehaviour>();
            if (quest != null) return true;
            if (t.GetComponent<DaggerfallLoot>() != null) return true;
            if (t.GetComponent<StaticNPC>() != null) return true;
            if (t.GetComponent<MobilePersonNPC>() != null) return true;
            if (t.GetComponent<DaggerfallEntityBehaviour>() != null) return true;
            if (GameManager.Instance.PlayerActivate.CurrentMode == PlayerActivateModes.Info)
            {
                DaggerfallStaticBuildings buildings = t.GetComponent<DaggerfallStaticBuildings>() ?? t.GetComponentInParent<DaggerfallStaticBuildings>();
                StaticBuilding building;
                if (buildings != null && buildings.HasHit(hit.point, out building)) return true;
            }
            return false;
        }

        // The main hand at a body slot, the sheath or a weapon on the back: that grip draws or uses the slot
        static bool AtBodyGrip(VRHand hand)
        {
            if (hand != VRControls.Dominant)
                return false;
            GameObject handObject = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            if (handObject == null)
                return false;
            Vector3 position = handObject.transform.position;
            if (HeldWeapons.NearBackGrip(position))
                return true;
            int count = Physics.OverlapSphereNonAlloc(PhysicalClimbing.PalmPoint(hand), 0.1f, overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider c = overlap[i];
                if (c != null && c.isTrigger && (c.GetComponent<SlotCollision>() != null || c.GetComponent<SheathCollision>() != null))
                    return true;
            }
            return false;
        }

        // A readied spell that isn't cast by touch fires on activation instead
        static bool NonTouchSpellReady()
        {
            EntityEffectManager effects = GameManager.Instance.PlayerEffectManager;
            return effects != null && effects.HasReadySpell && effects.ReadySpell.Settings.TargetType != TargetTypes.ByTouch;
        }
    }

    // PlayerActivate casts one ray from the view centre when ActivateCenterObject completes. A hand's touch
    // (HandTouch) hands it the touched object's hit instead.
    [HarmonyPatch(typeof(PlayerActivate), "Update")]
    public class HandTouchActivatePatch
    {
        public static bool RaycastShim(Ray ray, out RaycastHit hit, float maxDistance, int layerMask)
        {
            if (HandTouch.TakePending(out hit))
                return true;
            return Physics.Raycast(ray, out hit, maxDistance, layerMask);
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo raycast = AccessTools.Method(typeof(Physics), nameof(Physics.Raycast),
                new[] { typeof(Ray), typeof(RaycastHit).MakeByRefType(), typeof(float), typeof(int) });
            MethodInfo shim = AccessTools.Method(typeof(HandTouchActivatePatch), nameof(RaycastShim));
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && instruction.operand as MethodInfo == raycast)
                {
                    instruction.operand = shim;
                    replaced++;
                }
                yield return instruction;
            }
            // Plugin.LoggerInstance is not assigned yet while PatchAll runs
            if (replaced == 0)
                Debug.LogWarning("HandTouchActivatePatch: Physics.Raycast not found in PlayerActivate.Update; touching things won't activate them");
        }
    }
}
