using UnityEngine;

namespace DFUVR
{
    // A hand drawn from SteamVR's skeletal input (joints as spheres, bones as cylinders), wrapped
    // around the controller like SteamVR's own hands. Shown while a menu is open; its index fingertip
    // is the poke point for the UI panel, the quick menu and the VR keyboard.
    //
    // Lives on a child of a tracked controller (raw pose space) at identity. Without skeletal input
    // (Unity XR fallback) the fingertip falls back to the laser origin.
    public class HandSkeleton : MonoBehaviour
    {
        public VRHand hand;

        static readonly HandSkeleton[] instances = new HandSkeleton[2];
        static int lastRefreshFrame = -1;

        const int Wrist = 1, IndexTip = 10;
        // Bone index pairs drawn as segments: each finger's chain, plus the palm outline
        static readonly int[,] Segments =
        {
            { 1, 2 }, { 2, 3 }, { 3, 4 }, { 4, 5 },          // thumb
            { 6, 7 }, { 7, 8 }, { 8, 9 }, { 9, 10 },         // index
            { 11, 12 }, { 12, 13 }, { 13, 14 }, { 14, 15 },  // middle
            { 16, 17 }, { 17, 18 }, { 18, 19 }, { 19, 20 },  // ring
            { 21, 22 }, { 22, 23 }, { 23, 24 }, { 24, 25 },  // pinky
            { 1, 6 }, { 1, 21 }, { 7, 12 }, { 12, 17 }, { 17, 22 },  // palm
        };
        // Joints drawn as spheres (metacarpal bases sit inside the palm and are skipped)
        static readonly int[] Joints = { 1, 2, 3, 4, 5, 7, 8, 9, 10, 12, 13, 14, 15, 17, 18, 19, 20, 22, 23, 24, 25 };
        const float FingerRadius = 0.0075f;
        const float PalmRadius = 0.011f;
        static readonly Color SkinColor = new Color(0.86f, 0.68f, 0.55f, 1f);

        readonly Vector3[] bonePositions = new Vector3[SteamVRInputBackend.BoneCount];
        readonly Quaternion[] boneRotations = new Quaternion[SteamVRInputBackend.BoneCount];
        bool valid;
        Vector3 indexTipWorld;

        GameObject visualRoot;
        Transform[] segmentObjects;
        Transform[] jointObjects;

        // Material whose shader is known to be in the build (the bundled controller's)
        public static Material Template;

        public static HandSkeleton Create(Transform trackedHand, VRHand hand)
        {
            GameObject go = new GameObject(hand + "HandSkeleton");
            go.transform.SetParent(trackedHand, false);
            HandSkeleton skeleton = go.AddComponent<HandSkeleton>();
            skeleton.hand = hand;
            instances[(int)hand] = skeleton;
            return skeleton;
        }

        // Fingertip used for poking. False when there's neither a skeleton nor a laser for that hand.
        public static bool TryGetFingertip(VRHand hand, out Vector3 position)
        {
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton != null && skeleton.valid)
            {
                position = skeleton.indexTipWorld;
                return true;
            }
            Transform pointer = VRUIInput.Pointers[(int)hand];
            position = pointer != null ? pointer.position : Vector3.zero;
            return pointer != null;
        }

        // Frame-guarded so pokes read this frame's bones whichever script asks first
        public static void Refresh()
        {
            if (lastRefreshFrame == Time.frameCount) return;
            lastRefreshFrame = Time.frameCount;
            for (int h = 0; h < 2; h++)
            {
                HandSkeleton skeleton = instances[h];
                if (skeleton != null && skeleton.isActiveAndEnabled)
                    skeleton.ReadBones();
                else if (skeleton != null)
                    skeleton.valid = false;
            }
        }

        void ReadBones()
        {
            valid = SteamVRInputBackend.TryGetHandSkeleton(hand, bonePositions, boneRotations);
            if (valid)
                indexTipWorld = transform.TransformPoint(bonePositions[IndexTip]);
        }

        void LateUpdate()
        {
            Refresh();
            bool show = valid && (VRUIInput.IsUIOpen() || QuickMenu.IsOpen);
            if (show && visualRoot == null)
                BuildVisuals();
            if (visualRoot != null && visualRoot.activeSelf != show)
                visualRoot.SetActive(show);
            if (show)
                UpdateVisuals();
        }

        void BuildVisuals()
        {
            visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(transform, false);
            Material material = new Material(Template != null ? Template.shader : Shader.Find("Standard"));
            material.color = SkinColor;

            segmentObjects = new Transform[Segments.GetLength(0)];
            for (int i = 0; i < segmentObjects.Length; i++)
                segmentObjects[i] = Primitive(PrimitiveType.Cylinder, material);
            jointObjects = new Transform[Joints.Length];
            for (int i = 0; i < jointObjects.Length; i++)
                jointObjects[i] = Primitive(PrimitiveType.Sphere, material);
        }

        Transform Primitive(PrimitiveType type, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            // No colliders: the hand must not block raycasts, arrows or the stand-up check
            DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.SetParent(visualRoot.transform, false);
            return go.transform;
        }

        static float RadiusFor(int bone)
        {
            return bone == Wrist ? PalmRadius : FingerRadius;
        }

        // Everything is placed in this object's local space (the controller's raw pose)
        void UpdateVisuals()
        {
            for (int i = 0; i < segmentObjects.Length; i++)
            {
                Vector3 a = bonePositions[Segments[i, 0]];
                Vector3 b = bonePositions[Segments[i, 1]];
                Vector3 delta = b - a;
                float length = delta.magnitude;
                Transform segment = segmentObjects[i];
                if (length < 1e-4f)
                {
                    segment.gameObject.SetActive(false);
                    continue;
                }
                segment.gameObject.SetActive(true);
                float radius = Mathf.Min(RadiusFor(Segments[i, 0]), RadiusFor(Segments[i, 1]));
                segment.localPosition = (a + b) * 0.5f;
                // Unity's cylinder is 2 units tall along Y with a 0.5 radius
                segment.localRotation = Quaternion.FromToRotation(Vector3.up, delta / length);
                segment.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            }
            for (int i = 0; i < jointObjects.Length; i++)
            {
                int bone = Joints[i];
                jointObjects[i].localPosition = bonePositions[bone];
                jointObjects[i].localScale = Vector3.one * RadiusFor(bone) * 2f;
            }
        }

        void OnDestroy()
        {
            if (instances[(int)hand] == this)
                instances[(int)hand] = null;
        }
    }
}
