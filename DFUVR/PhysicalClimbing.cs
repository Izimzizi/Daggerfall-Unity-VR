using System;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Physical, hand-over-hand climbing. It replaces DFU's ClimbingMotor.ClimbingCheck (which PlayerMotor
    // calls every FixedUpdate while on foot):
    //   - pressing grip with an empty hand on a surface takes a hold there. The body then moves so that hand
    //     stays on its hold: pull the hand down to go up, push it aside to move along. The hand that took the
    //     latest hold leads; any other holding hand follows along until it becomes the lead.
    //   - on the ground a hold does nothing until the hand pulls the body up (so gripping to open a door or
    //     to point doesn't climb). Off the ground a hold takes effect at once.
    //   - releasing every hold lets go of the wall and the player falls (DFU's fall damage counts from there).
    //   - with the hold's hand at chest height and room on top of the ledge, the player is pulled over it.
    // DFU's rules stay: every hold is a climbing skill check (a missed one slips off), and climbing on
    // costs fatigue (DFU drains it while IsClimbing). Every ~0.8 s of moving on the wall is a check to keep the
    // grip; a missed one makes the holds slide down until a regain check passes or the player lets go.
    // The wall is found with an overlap test that ignores triggers and everything belonging to the player
    // (hands, weapons, body slots, the VR UI), so the player's own colliders can't start a climb.
    public static class PhysicalClimbing
    {
        const float GrabRadius = 0.1f;          // how close the palm must be to a surface to hold it
        const float EngageLift = 0.03f;         // on the ground: how far a hold must pull the body up before climbing
        const float GroundGrabHeight = 0.35f;   // on the ground: holds lower than this above the feet are the floor
        const float DriftRelease = 0.5f;        // on the ground: a hold is dropped once the hand walks this far from it
        const float MaxStep = 0.3f;             // most the body moves in one physics step (tracking glitches)
        const float LostTracking = 1.2f;        // a hand this far from its hold is a tracking jump: re-anchor
        const float MaxSlipSpeed = 3f;          // how fast slipping holds slide down, m/s
        const float MantleBelowHead = 0.3f;     // hold at least this far below the head to climb over its ledge
        const float MantleSpeed = 2.5f;         // m/s

        // DFU's skill check bases (ClimbingMotor's constants) and timings (in systemTimerUpdatesDivisor units)
        const int StartChance = 70;
        const int GraspChance = 40;             // grabbing a wall while falling
        const int ContinueChance = 50;
        const int RegainChance = 20;
        const float ContinueTicks = 15f;
        const float RegainTicks = 5f;

        class Hold
        {
            public bool active;
            public Transform surface;
            public Vector3 local;               // the hold in the surface's space (moving platforms carry it)
            public Vector3 World { get { return surface.TransformPoint(local); } }
            public void Set(Vector3 world) { local = surface.InverseTransformPoint(world); }
        }

        static readonly Hold[] holds = { new Hold(), new Hold() };
        static readonly bool[] prevGrip = new bool[2];
        static readonly Collider[] overlap = new Collider[32];
        static int lead = -1;
        static bool slipping;
        static float slipSpeed, continueTimer, regainTimer, movedSinceCheck;
        static float lastStepTime = -1f, lastYaw;
        static bool frozenLast;
        static bool mantling;
        static float mantleUp;
        static Vector3 mantleFlat;

        static readonly AccessTools.FieldRef<ClimbingMotor, bool> isSlippingRef = AccessTools.FieldRefAccess<ClimbingMotor, bool>("isSlipping");
        static readonly AccessTools.FieldRef<ClimbingMotor, bool> overrideSkillCheckRef = AccessTools.FieldRefAccess<ClimbingMotor, bool>("overrideSkillCheck");

        // Climbing: on the wall with DFU's own movement and gravity off
        public static bool Engaged { get; private set; }

        // That hand has a hold (it may still be on the ground, not climbing)
        public static bool Holding(VRHand hand) { return holds[(int)hand].active; }

        public static void Step(ClimbingMotor motor)
        {
            PlayerMotor playerMotor = GameManager.Instance.PlayerMotor;
            CharacterController controller = playerMotor != null ? playerMotor.controller : null;
            AcrobatMotor acrobat = motor.GetComponent<AcrobatMotor>();
            LevitateMotor levitate = motor.GetComponent<LevitateMotor>();
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            float dt = Time.deltaTime;

            // Things that can't climb let go of everything
            if (controller == null || acrobat == null || Var.VRCamera == null || Var.leftHand == null || Var.rightHand == null
                || (levitate != null && levitate.IsLevitating) || playerMotor.IsRiding
                || (player != null && player.IsParalyzed))
            {
                LetGo(motor);
                return;
            }

            // A pause (game paused under a window) or an open window / weapon-fit adjusting: hang still, and
            // don't read the grip changes made meanwhile as letting go
            bool frozen = VRUIInput.IsUIOpen() || WeaponFit.Adjusting || VRSettingsWindow.Blocking || SheathPlacer.Active;
            bool resumed = lastStepTime >= 0 && Time.unscaledTime - lastStepTime > 0.25f;
            lastStepTime = Time.unscaledTime;
            if (frozen || resumed || frozenLast)
            {
                for (int h = 0; h < 2; h++)
                    prevGrip[h] = VRControls.Grip((VRHand)h);
                if (!frozen)
                    ReanchorAll(playerMotor);
                frozenLast = frozen;
                if (Engaged) motor.IsClimbing = true;
                return;
            }

            if (mantling)
            {
                Mantle(motor, playerMotor, controller, dt);
                return;
            }

            // Turning (snap or smooth) swings the hands around the player: keep the holds where the hands are now
            float yaw = controller.transform.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, lastYaw)) > 0.01f)
                ReanchorAll(playerMotor);
            lastYaw = yaw;

            // Grips: take and drop holds
            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                bool grip = VRControls.Grip(hand);
                bool pressed = grip && !prevGrip[h];
                prevGrip[h] = grip;
                Hold hold = holds[h];
                if (hold.active && (!grip || hold.surface == null || !hold.surface.gameObject.activeInHierarchy || HeldWeapons.HoldingShown(hand)))
                    Release(h);
                else if (pressed && !hold.active)
                    TryGrab(motor, playerMotor, controller, hand);
            }

            if (lead < 0 || !holds[lead].active)
                lead = holds[1].active ? 1 : holds[0].active ? 0 : -1;
            if (lead < 0)
            {
                LetGo(motor);   // also ends a climb restored from a save, which has no holds
                return;
            }

            Vector3 lag = Lag(playerMotor);
            Vector3 palm = PalmPoint((VRHand)lead) + lag;
            Vector3 anchor = holds[lead].World;

            if (slipping)
            {
                slipSpeed = Mathf.Min(slipSpeed + Physics.gravity.magnitude * dt, MaxSlipSpeed);
                anchor += Vector3.down * slipSpeed * dt;
                holds[lead].Set(anchor);
            }

            Vector3 delta = anchor - palm;
            if (delta.magnitude > LostTracking)
            {
                ReanchorAll(playerMotor);
                return;
            }

            if (!Engaged)
            {
                if (playerMotor.IsGrounded)
                {
                    Vector3 drift = delta; drift.y = 0;
                    if (drift.magnitude > DriftRelease)
                    {
                        Release(lead);
                        return;
                    }
                    if (delta.y < EngageLift)
                        return;     // still standing: DFU walks as usual
                    if (!motor.ClimbingSkillCheck(StartChance))
                    {
                        SlipOff(lead);
                        return;
                    }
                    // Starting from the ground only lifts; sideways pulls count once off the ground
                    anchor.x = palm.x; anchor.z = palm.z;
                    holds[lead].Set(anchor);
                    delta = anchor - palm;
                }
                Engage(motor, acrobat);
            }

            // Move the body so the lead hand goes back to its hold
            delta = Vector3.ClampMagnitude(delta, MaxStep);
            Vector3 before = controller.transform.position;
            CollisionFlags flags = controller.Move(delta);
            playerMotor.CollisionFlags = flags;
            movedSinceCheck += (controller.transform.position - before).magnitude;
            motor.IsClimbing = true;
            acrobat.Falling = false;

            // The other hand keeps its hold where it is now, so it can lead without a jump
            lag = Lag(playerMotor);
            for (int h = 0; h < 2; h++)
                if (h != lead && holds[h].active)
                    holds[h].Set(PalmPoint((VRHand)h) + lag);

            // Down onto the ground: standing again (the holds stay, as on the ground)
            if (delta.y < 0 && (flags & CollisionFlags.Below) != 0)
            {
                Disengage(motor);
                return;
            }

            SkillChecks(motor, playerMotor, dt);

            if (!slipping)
                TryStartMantle(motor, playerMotor, controller);
        }

        static void SkillChecks(ClimbingMotor motor, PlayerMotor playerMotor, float dt)
        {
            if (slipping)
            {
                regainTimer += dt;
                if (regainTimer >= playerMotor.systemTimerUpdatesDivisor * RegainTicks)
                {
                    regainTimer = 0;
                    if (motor.ClimbingSkillCheck(RegainChance))
                        StopSlipping(motor);
                }
                return;
            }
            continueTimer += dt;
            if (continueTimer < playerMotor.systemTimerUpdatesDivisor * ContinueTicks)
                return;
            continueTimer = 0;
            // Hanging still doesn't slip; moving on the wall does
            bool moved = movedSinceCheck > 0.05f;
            movedSinceCheck = 0;
            if (moved && !motor.ClimbingSkillCheck(ContinueChance))
                StartSlipping(motor);
        }

        static void TryGrab(ClimbingMotor motor, PlayerMotor playerMotor, CharacterController controller, VRHand hand)
        {
            if (HeldWeapons.HoldingShown(hand))
                return;
            Vector3 palm = PalmPoint(hand);
            Collider surface;
            if (!FindHold(hand, palm, out surface))
                return;
            bool grounded = playerMotor.IsGrounded && !Engaged;
            if (grounded && palm.y < FeetY(controller) + GroundGrabHeight)
                return;     // the floor

            // On the wall every hold is a skill check; catching a wall while falling is harder, and so is
            // regaining a hold while slipping. On the ground the check comes when the hold lifts the body.
            if (!grounded)
            {
                int chance = slipping ? RegainChance : Engaged ? StartChance : GraspChance;
                if (!motor.ClimbingSkillCheck(chance))
                {
                    VRControls.Haptic(hand, 0.15f, 1f);
                    return;
                }
            }

            int h = (int)hand;
            holds[h].active = true;
            holds[h].surface = surface.transform;
            holds[h].Set(palm + Lag(playerMotor));
            lead = h;
            if (slipping)
                StopSlipping(motor);
            VRControls.Haptic(hand, 0.05f, 0.4f);
        }

        // The nearest climbable collider within reach of the palm. False when there is none, or when the main
        // hand is at a body slot, the sheath or a weapon on the back (those grips draw and use slots instead).
        static bool FindHold(VRHand hand, Vector3 palm, out Collider surface)
        {
            surface = null;
            bool main = hand == VRControls.Dominant;
            Transform handTransform = HandTransform(hand);
            if (main && handTransform != null && HeldWeapons.NearBackGrip(handTransform.position))
                return false;

            int count = Physics.OverlapSphereNonAlloc(palm, GrabRadius, overlap, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider c = overlap[i];
                if (c == null) continue;
                if (c.isTrigger)
                {
                    if (main && (c.GetComponent<SlotCollision>() != null || c.GetComponent<SheathCollision>() != null))
                        return false;
                    continue;
                }
                if (!Climbable(c)) continue;
                float d = c.bounds.SqrDistance(palm);
                if (d < best) { best = d; surface = c; }
            }
            return surface != null;
        }

        static bool Climbable(Collider c)
        {
            if (!c.enabled || IsOwn(c.transform))
                return false;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic)
                return false;   // loose objects
            if (c.GetComponentInParent<DaggerfallEnemy>() != null)
                return false;
            if (c.GetComponentInParent<DaggerfallActionDoor>() != null)
                return false;   // gripping a door opens it
            DaggerfallAction action = c.GetComponentInParent<DaggerfallAction>();
            if (action != null && action.IsMoving)
                return false;
            return true;
        }

        // The player's own objects: the character controller, the VR rig (hands, weapons, UI panel) and the body
        internal static bool IsOwn(Transform t)
        {
            if (Var.characterController != null && t.IsChildOf(Var.characterController.transform)) return true;
            if (Var.VRParent != null && t.IsChildOf(Var.VRParent.transform)) return true;
            if (Var.body != null && t.IsChildOf(Var.body.transform)) return true;
            if (Var.weaponObject != null && t.IsChildOf(Var.weaponObject.transform)) return true;
            if (Var.offHandWeaponObject != null && t.IsChildOf(Var.offHandWeaponObject.transform)) return true;
            return false;
        }

        // Pulled up past a ledge's top with room on it: climb over
        static void TryStartMantle(ClimbingMotor motor, PlayerMotor playerMotor, CharacterController controller)
        {
            Vector3 lag = Lag(playerMotor);
            Vector3 anchor = holds[lead].World;
            Vector3 head = Var.VRCamera.transform.position + lag;
            if (anchor.y > head.y - MantleBelowHead)
                return;
            Vector3 flat = anchor - head; flat.y = 0;
            if (flat.sqrMagnitude < 1e-4f) { flat = controller.transform.forward; flat.y = 0; }
            flat.Normalize();

            // The top of the ledge, just past the hold
            RaycastHit hit;
            if (!RaycastWorld(anchor + flat * 0.15f + Vector3.up * 0.6f, Vector3.down, 1.1f, out hit))
                return;
            if (hit.normal.y < 0.7f || hit.point.y < anchor.y - 0.3f || hit.point.y > anchor.y + 0.35f)
                return;

            // Room to stand there
            float radius = controller.radius;
            Vector3 stand = hit.point + flat * radius;
            Vector3 bottom = stand + Vector3.up * (radius + 0.05f);
            Vector3 top = stand + Vector3.up * Mathf.Max(controller.height - radius, radius + 0.05f);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius * 0.9f, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (overlap[i] != null && !IsOwn(overlap[i].transform))
                    return;

            Vector3 centre = controller.transform.TransformPoint(controller.center);
            mantleUp = Mathf.Max(0f, hit.point.y + 0.05f - FeetY(controller));
            mantleFlat = stand - centre; mantleFlat.y = 0;
            mantling = true;
            for (int h = 0; h < 2; h++)
            {
                if (holds[h].active) VRControls.Haptic((VRHand)h, 0.08f, 0.5f);
                holds[h].active = false;
            }
            lead = -1;
        }

        static void Mantle(ClimbingMotor motor, PlayerMotor playerMotor, CharacterController controller, float dt)
        {
            motor.IsClimbing = true;
            float step = MantleSpeed * dt;
            CollisionFlags flags;
            if (mantleUp > 0)
            {
                float up = Mathf.Min(step, mantleUp);
                mantleUp -= up;
                flags = controller.Move(Vector3.up * up);
                if ((flags & CollisionFlags.Above) != 0) { EndMantle(motor); return; }
            }
            else
            {
                float length = mantleFlat.magnitude;
                Vector3 move = length > step ? mantleFlat * (step / length) : mantleFlat;
                mantleFlat -= move;
                flags = controller.Move(move);
                if (mantleFlat.sqrMagnitude < 1e-6f) { EndMantle(motor); return; }
            }
            playerMotor.CollisionFlags = flags;
        }

        static void EndMantle(ClimbingMotor motor)
        {
            mantling = false;
            Disengage(motor);
        }

        static void Engage(ClimbingMotor motor, AcrobatMotor acrobat)
        {
            Engaged = true;
            motor.IsClimbing = true;
            overrideSkillCheckRef(motor) = false;
            acrobat.Jumping = false;
            acrobat.Falling = false;
            continueTimer = 0;
            movedSinceCheck = 0;
        }

        // Off the wall but the holds stay (standing on the ground again)
        static void Disengage(ClimbingMotor motor)
        {
            Engaged = false;
            if (slipping) StopSlipping(motor);
            motor.StopClimbing();
        }

        // Off the wall and every hold dropped
        static void LetGo(ClimbingMotor motor)
        {
            for (int h = 0; h < 2; h++)
                holds[h].active = false;
            lead = -1;
            mantling = false;
            if (Engaged || motor.IsClimbing)
                Disengage(motor);
        }

        static void Release(int h)
        {
            holds[h].active = false;
            if (lead == h) lead = -1;
        }

        // A missed check: the hand loses its hold
        static void SlipOff(int h)
        {
            Release(h);
            VRControls.Haptic((VRHand)h, 0.15f, 1f);
        }

        static void StartSlipping(ClimbingMotor motor)
        {
            slipping = true;
            slipSpeed = 0;
            regainTimer = 0;
            isSlippingRef(motor) = true;
            for (int h = 0; h < 2; h++)
                if (holds[h].active) VRControls.Haptic((VRHand)h, 0.4f, 0.8f);
            VRToast.Show("Your grip slips", 1.2f);
        }

        static void StopSlipping(ClimbingMotor motor)
        {
            slipping = false;
            slipSpeed = 0;
            isSlippingRef(motor) = false;
        }

        // Keep every hold where its hand is now (no movement)
        static void ReanchorAll(PlayerMotor playerMotor)
        {
            Vector3 lag = Lag(playerMotor);
            for (int h = 0; h < 2; h++)
                if (holds[h].active && holds[h].surface != null)
                    holds[h].Set(PalmPoint((VRHand)h) + lag);
        }

        // DFU's SmoothFollower (the camera rig's parent) trails the character controller. Positions are compared
        // in the controller's frame so the trailing doesn't feed back into the climbing movement.
        static Vector3 Lag(PlayerMotor playerMotor)
        {
            return playerMotor.smoothFollower != null ? playerMotor.transform.position - playerMotor.smoothFollower.position : Vector3.zero;
        }

        static Transform HandTransform(VRHand hand)
        {
            GameObject go = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            return go != null ? go.transform : null;
        }

        // The middle of the drawn hand's grab pose, or the controller without the hand model
        internal static Vector3 PalmPoint(VRHand hand)
        {
            Transform t = HandTransform(hand);
            if (t == null) return Vector3.zero;
            Vector3 local;
            return HandSkeleton.TryGetPoseCentre(hand, "grab", out local) ? t.TransformPoint(local) : t.position;
        }

        static float FeetY(CharacterController controller)
        {
            return controller.transform.TransformPoint(controller.center).y - controller.height * 0.5f;
        }

        // Nearest hit that isn't a trigger or the player's own
        static bool RaycastWorld(Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
        {
            nearest = default(RaycastHit);
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance >= best || IsOwn(hit.collider.transform)) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.MaxValue;
        }
    }

    // DFU's climbing (forward into a wall with skill checks) is replaced by PhysicalClimbing
    [HarmonyPatch(typeof(ClimbingMotor), "ClimbingCheck")]
    public class ClimbingCheckPatch
    {
        static bool logged;

        [HarmonyPrefix]
        static bool Prefix(ClimbingMotor __instance)
        {
            try { PhysicalClimbing.Step(__instance); }
            catch (Exception e)
            {
                if (!logged) { Plugin.LoggerInstance.LogError(e); logged = true; }
            }
            return false;
        }
    }

    // While climbing, the camera rig follows the body without DFU's smoothing so the hand stays on its hold
    [HarmonyPatch(typeof(PlayerMotor), "UpdateSmoothFollower")]
    public class ClimbingSmoothFollowerPatch
    {
        static readonly AccessTools.FieldRef<PlayerMotor, Vector3> prevPosRef = AccessTools.FieldRefAccess<PlayerMotor, Vector3>("smoothFollowerPrevWorldPos");

        [HarmonyPostfix]
        static void Postfix(PlayerMotor __instance)
        {
            if (!PhysicalClimbing.Engaged || __instance.smoothFollower == null)
                return;
            __instance.smoothFollower.position = __instance.transform.position;
            prevPosRef(__instance) = __instance.transform.position;
        }
    }
}
