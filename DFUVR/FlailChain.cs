using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DFUVR
{
    // Swings a pixel-art flail's chain and head (SpriteWeapon): the joints are point masses joined by
    // fixed-length links (Verlet integration), the first one pinned to the handle, pulled by gravity and
    // dragged along by the hand. Each link and the head are turned to follow their joints.
    //
    // Joints 0..n run from the anchor on the handle to the head's pivot; joint n + 1 is the head's centre,
    // heavier than the chain, so the head swings around on the end.
    //
    // The chain is simulated relative to the player, with only part of the player's own movement passed on
    // (WorldInertia): walking off, stopping and jumping nudge it, but it's the hand's movement that swings it.
    public class FlailChain : MonoBehaviour
    {
        const int Substeps = 4;
        const int Iterations = 6;
        const float Drag = 3f;            // air resistance per second: idle hand jitter dies down, a deliberate swing still carries
        const float HeadWeight = 25f;     // head mass relative to a chain joint: the chain just follows the head
        const float GravityScale = 1.4f;  // a bit more than real gravity: a small head reads as heavier when it drops fast
        const float WorldInertia = 0.25f; // share of the player's movement the chain feels (0 none, 1 all of it)
        const float ResetDistance = 1.5f; // metres the anchor may jump in a frame before the chain is reset

        Transform[] parts;      // links 0..n-1, then the head
        Vector3[] restLocal;    // joints in the weapon's local frame
        Vector3[] position, previous;   // joints in the player's frame
        float[] inverseMass;
        bool started;
        Transform frame;
        Vector3 lastFramePosition, lastFrameVelocity;

        public void Setup(Transform[] parts, Vector3[] joints)
        {
            this.parts = parts;
            restLocal = joints;
            position = new Vector3[joints.Length];
            previous = new Vector3[joints.Length];
            inverseMass = new float[joints.Length];
            for (int i = 0; i < joints.Length; i++)
                inverseMass[i] = i == 0 ? 0f : i == joints.Length - 1 ? 1f / HeadWeight : 1f;
            started = false;
        }

        void OnEnable()
        {
            started = false;
        }

        // The player's transform, or none (world space) before the game has a player
        Transform Frame()
        {
            if (frame == null && GameManager.HasInstance && GameManager.Instance.PlayerObject != null)
                frame = GameManager.Instance.PlayerObject.transform;
            return frame;
        }

        Vector3 ToFrame(Vector3 world) { return frame != null ? frame.InverseTransformPoint(world) : world; }
        Vector3 ToWorld(Vector3 local) { return frame != null ? frame.TransformPoint(local) : local; }

        void ResetToRest()
        {
            for (int i = 0; i < restLocal.Length; i++)
                position[i] = previous[i] = ToFrame(transform.TransformPoint(restLocal[i]));
            if (frame != null)
                lastFramePosition = frame.position;
            lastFrameVelocity = Vector3.zero;
            started = true;
        }

        // After the hands have moved for this frame
        void LateUpdate()
        {
            if (parts == null)
                return;
            Transform current = frame;
            if (Frame() != current)
                started = false;   // the frame changed: positions are in the old one

            Vector3 anchor = ToFrame(transform.TransformPoint(restLocal[0]));
            if (!started || (anchor - position[0]).sqrMagnitude > ResetDistance * ResetDistance)
                ResetToRest();

            // Part of the player's acceleration (starting, stopping, jumping, landing) pushes the chain the other
            // way, as a share of the push it would feel in the world. Steady walking adds nothing.
            float frameTime = Mathf.Min(Time.deltaTime, 1f / 30f);
            Vector3 inertia = Vector3.zero;
            if (frame != null && frameTime > 0f)
            {
                Vector3 moved = frame.position - lastFramePosition;
                lastFramePosition = frame.position;
                if (moved.sqrMagnitude < ResetDistance * ResetDistance)
                {
                    Vector3 velocity = moved / frameTime;
                    Vector3 acceleration = (velocity - lastFrameVelocity) / frameTime;
                    lastFrameVelocity = velocity;
                    inertia = -frame.InverseTransformDirection(Vector3.ClampMagnitude(acceleration, 50f)) * WorldInertia;
                }
                else
                    lastFrameVelocity = Vector3.zero;
            }

            float dt = Mathf.Min(Time.deltaTime, 1f / 30f) / Substeps;
            Vector3 down = frame != null ? frame.InverseTransformDirection(Physics.gravity) : Physics.gravity;
            Vector3 gravity = (down * GravityScale + inertia) * dt * dt;
            float keep = Mathf.Exp(-Drag * dt);
            Vector3 startAnchor = position[0];
            for (int step = 1; step <= Substeps; step++)
            {
                // The anchor moves with the hand, spread over the substeps so fast swings stay smooth
                position[0] = Vector3.Lerp(startAnchor, anchor, (float)step / Substeps);
                for (int i = 1; i < position.Length; i++)
                {
                    Vector3 velocity = (position[i] - previous[i]) * keep;
                    previous[i] = position[i];
                    position[i] += velocity + gravity;
                }
                for (int it = 0; it < Iterations; it++)
                    for (int i = 0; i + 1 < position.Length; i++)
                        Constrain(i, i + 1);
            }
            previous[0] = position[0];

            // Turn each part from its rest direction (as the handle is held now) to its joints' direction
            Quaternion held = transform.rotation;
            for (int k = 0; k < parts.Length; k++)
            {
                Vector3 rest = held * (restLocal[k + 1] - restLocal[k]);
                Vector3 now = ToWorld(position[k + 1]) - ToWorld(position[k]);
                parts[k].position = ToWorld(position[k]);
                parts[k].rotation = Quaternion.FromToRotation(rest, now) * held;
            }
        }

        // Keeps two joints at their rest distance, moving the lighter one more
        void Constrain(int a, int b)
        {
            float rest = transform.TransformVector(restLocal[b] - restLocal[a]).magnitude;
            Vector3 delta = position[b] - position[a];
            float distance = delta.magnitude;
            float weight = inverseMass[a] + inverseMass[b];
            if (distance < 1e-6f || weight <= 0f)
                return;
            Vector3 correction = delta * ((distance - rest) / (distance * weight));
            position[a] += correction * inverseMass[a];
            position[b] -= correction * inverseMass[b];
        }
    }
}
