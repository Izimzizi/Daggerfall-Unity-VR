using UnityEngine;

namespace DFUVR
{
    // How the altar moves: the effects go round the orb on a tilted ring, over and behind it, under and before it, what
    // floats sways a little, and sparks rise in the light and circle the orb. The effects hold still for whoever points at
    // one of them.
    partial class SpellAltar
    {
        // A temporary choice for the Debug page
        internal static int Motion;
        static readonly string[] Motions = { "Orbit", "Sway", "Still" };
        internal static string MotionName { get { return Motions[Motion]; } }
        internal static void StepMotion(int step) { Motion = VRSettingsWindow.Cycle(Motion, step, Motions.Length); }

        // One round in a minute; the ring's height and depth either way, and where its middle is before the orb's
        const float RoundSpeed = 6f, RingHeight = 0.108f, RingDepth = 0.06f, RingBefore = 0.05f, HoldNear = 0.14f, SlotSpeed = 5f;

        readonly Stone[] effectStones = new Stone[SpellMakerState.Slots];
        readonly Vector3[] effectHomes = new Vector3[SpellMakerState.Slots];
        // Where each of them is on the ring, from its top on; how much they move now
        readonly float[] slotAt = new float[SpellMakerState.Slots];
        readonly bool[] slotThere = new bool[SpellMakerState.Slots];
        float effectAzimuth, round, moving, clock, pulse, ringed = 1f, wheeled;
        int pulseShown;

        // On the ring, so many degrees on from its top
        Vector3 OnRing(float at)
        {
            float a = at * Mathf.Deg2Rad, up = Mathf.Cos(a);
            return OnCylinder(effectAzimuth * Mathf.Sin(a), OrbAt.y + 0.004f + RingHeight * up, OrbAt.z - RingBefore + RingDepth * up);
        }

        void Move(float dt)
        {
            clock = (clock + dt) % 3600f;
            bool held = step != (int)SpellEffects.Step.None || Motion == 2;
            for (int h = 0; h < 2 && !held; h++)
            {
                Vector3 tip;
                if (!VRUIInput.Pointing((VRHand)h) || !HandSkeleton.TryGetPokePoint((VRHand)h, altar.forward, out tip)) continue;
                foreach (Stone s in effectStones) held |= s.there && (altar.InverseTransformPoint(tip) - s.holder.localPosition).magnitude < HoldNear;
            }
            foreach (Stone s in effectStones) held |= s.there && (laserStone == s || s.finger >= 0);
            moving = Mathf.MoveTowards(moving, held ? 0f : 1f, dt / (held ? 0.15f : 0.8f));
            round = Mathf.Repeat(round + (Motion == 0 ? RoundSpeed * moving * dt : 0f), 360f);

            // As many of them as there are share the ring, the last (or Add Effect) starting at its top
            int count = 0, k = 0;
            foreach (Stone s in effectStones) if (s.there) count++;
            for (int i = 0; i < effectStones.Length; i++)
            {
                Stone s = effectStones[i];
                if (s.there)
                {
                    float to = Mathf.Repeat(360f * ++k / count, 360f);
                    slotAt[i] = slotThere[i] ? Mathf.LerpAngle(slotAt[i], to, 1f - Mathf.Exp(-dt * SlotSpeed)) : to;
                }
                slotThere[i] = s.there;
                Vector3 home = Motion == 0 ? OnRing(round + slotAt[i]) : effectHomes[i];
                // (eased, as the choice of motion changes)
                s.home = shown && s.there && s.home.HasValue ? Vector3.Lerp(s.home.Value, home, 1f - Mathf.Exp(-dt * 14f)) : home;
            }

            // The drawn ring is their path; while an effect is chosen or set it's a smaller one round the orb
            ringed = Mathf.MoveTowards(ringed, step == (int)SpellEffects.Step.None && Motion == 0 ? 1f : 0f, dt / 0.35f);
            float path = Ease(ringed);
            float lit = Mathf.Max(0.001f, Ease((grown - 0.3f) / 0.4f));
            orbit.localPosition = OrbAt + Vector3.back * (RingBefore - 0.022f) * path;
            orbit.localRotation = Quaternion.Euler(Mathf.Lerp(OrbitTilt, Mathf.Atan2(RingDepth, RingHeight) * Mathf.Rad2Deg, path), 0f, 0f);
            float wide = (OrbAt.z - RingBefore) * Mathf.Sin(effectAzimuth * Mathf.Deg2Rad), high = Mathf.Sqrt(RingHeight * RingHeight + RingDepth * RingDepth);
            orbit.localScale = new Vector3(Mathf.Lerp(OrbitRadius, wide, path), Mathf.Lerp(OrbitRadius, high, path), OrbitRadius) * lit;
            // Under the wheel of icons it lies flat, what they stand on
            wheeled = Mathf.MoveTowards(wheeled, step == (int)SpellEffects.Step.Icon ? 1f : 0f, dt / 0.35f);
            float under = Ease(wheeled);
            if (under > 0f)
            {
                orbit.localPosition = Vector3.Lerp(orbit.localPosition, OrbAt + Vector3.down * (1.5f * WheelRow + 0.01f), under);
                orbit.localRotation = Quaternion.Slerp(orbit.localRotation, Quaternion.Euler(90f, 0f, 0f), under);
                orbit.localScale = Vector3.Lerp(orbit.localScale, Vector3.one * (WheelRadius - 0.004f) * lit, under);
            }

            // The orb swells when the spell changes
            int now = state.element * 31;
            for (int i = 0; i < SpellMakerState.Slots; i++) if (state.Filled(i)) now += 1 << (8 + i);
            if (now != pulseShown && shown) pulse = 1f;
            pulseShown = now;
            pulse = Mathf.MoveTowards(pulse, 0f, dt / 0.6f);
        }

        // A stone's sway where it floats, each in its own time
        void Swing(Stone s, int which, out Vector3 move, out Quaternion turn)
        {
            float much = Motion == 2 ? 0f : s.swing * (s.swing >= 1f ? Mathf.Lerp(0.15f, 1f, moving) : 1f), at = clock + which * 2.4f;
            move = new Vector3(Mathf.Sin(at * 0.73f + which) * 0.6f, Mathf.Sin(at * 1.1f), 0f) * 0.004f * much;
            turn = Quaternion.Euler(Mathf.Sin(at * 0.9f) * 2f * much, Mathf.Sin(at * 0.61f + 1f) * 3f * much, Mathf.Sin(at * 0.8f + 2f) * 1.6f * much);
        }

        // ---- Sparks ----

        const int Rising = 26, CirclingEach = 7;
        Transform sparks;
        AltarModel.Sparks spark;
        Material sparkMaterial;

        void MakeSparks()
        {
            sparkMaterial = NewMaterial("Sparks", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            sparkMaterial.mainTexture = Texture2D.whiteTexture;
            sparkMaterial.SetFloat("_Bright", 1f);
            spark = new AltarModel.Sparks(Rising + CirclingEach * SpellMakerState.Slots);
            Keep(spark.mesh);
            sparks = AutomapHologram.MeshChild("Sparks", altar, spark.mesh, sparkMaterial).transform;
        }

        // The bowl's middle and the orb's size now
        void UpdateSparks(Vector3 source, float size, float lit, int effects)
        {
            bool on = Motion != 2 && lit > 0f;
            if (sparks.gameObject.activeSelf != on) sparks.gameObject.SetActive(on);
            if (!on) return;
            sparkMaterial.color = Color.Lerp(new Color(glow.r, glow.g, glow.b), Color.white, 0.25f) * 1.15f;
            for (int i = 0; i < Rising; i++)
            {
                // Up the beam and round in it, into the orb
                float own = Mathf.Repeat(i * 0.618f, 1f), up = Mathf.Repeat(clock * (0.16f + 0.1f * own) + i * 0.377f, 1f);
                float angle = (own + up * (0.8f + own)) * Mathf.PI * 2f, out1 = Mathf.Lerp(BowlRadius * (0.35f + 0.6f * own), size * 0.5f, up * up);
                Vector3 at = Vector3.Lerp(source, OrbAt, up) + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * out1;
                spark.Set(i, at, 0.0008f * (0.7f + own) * lit * Mathf.Clamp01(Mathf.Sin(up * Mathf.PI) * 3f));
            }
            for (int i = 0; i < CirclingEach * SpellMakerState.Slots; i++)
            {
                // Round the orb, more of them for each effect, every one on a ring of its own
                float own = Mathf.Repeat(i * 0.618f + 0.3f, 1f), angle = clock * (0.5f + 0.7f * own) + i * 2.4f, far = size * (1.25f + 0.55f * own);
                Vector3 at = Quaternion.Euler(i * 47f, i * 83f, 0f) * new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * far;
                spark.Set(Rising + i, OrbAt + at, i < CirclingEach * effects ? 0.001f * (0.6f + 0.6f * own) * lit : 0f);
            }
            spark.Done();
        }
    }
}
