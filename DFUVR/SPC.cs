using UnityEngine;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;

namespace DFUVR
{
    // Laser pointer for both hands. VRUIInput decides which hand is active on DFU windows
    // (the last one whose trigger was pressed); the quick menu and VR settings window always use the dominant hand.
    // Only the active laser is drawn: a soft beam that ends at what it hits, with a dot there.
    // DFU windows get their input from VRUIInput/UIInputPatches; this class handles the uGUI
    // objects (first-start setup menu) through their colliders.
    public class SPC : MonoBehaviour
    {
        // Pointing poses per hand: children of the tracked controllers, at SteamVR's "tip" pose
        readonly Transform[] tips = new Transform[2];
        // This object tracks the dominant hand; a sibling tracks the off hand
        Transform offHandTracker;

        LineRenderer lineRenderer;
        Transform dot;
        Material dotMaterial;
        Gradient hitGradient, missGradient;

        public float raycastDistance = 20f;
        // Length of the beam when it points at nothing
        const float MissLength = 2.5f;
        const float DotSize = 0.014f;

        static readonly Color BeamColor = new Color(0.72f, 0.88f, 1f);
        static readonly Color DotColor = new Color(0.85f, 0.95f, 1f, 1f);
        static readonly Color DotPressedColor = new Color(1f, 0.85f, 0.45f, 1f);

        public void Initialize(LineRenderer line, TrackedPoseDriver tracked)
        {
            lineRenderer = line;

            VRHand dominant = VRControls.Dominant;
            VRHand offHand = VRControls.OffHand;
            tips[(int)dominant] = CreateTip(tracked.transform);

            GameObject offObject = new GameObject("LaserPointerOffHand");
            offObject.transform.SetParent(transform.parent, false);
            TrackedPoseDriver offDriver = offObject.AddComponent<TrackedPoseDriver>();
            offDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController,
                offHand == VRHand.Left ? TrackedPoseDriver.TrackedPose.LeftPose : TrackedPoseDriver.TrackedPose.RightPose);
            offHandTracker = offObject.transform;
            tips[(int)offHand] = CreateTip(offHandTracker);

            VRUIInput.Pointers[0] = tips[0];
            VRUIInput.Pointers[1] = tips[1];

            StyleBeam();
            CreateDot();
            Plugin.LoggerInstance.LogInfo("Laser ready under '" + (transform.parent != null ? transform.parent.name : "world") + "'");
        }

        Transform titleSpace;

        // Tracking space = camera's world pose with the headset's own tracked pose taken back out.
        // Everything tracked (laser, controller models) is parented to it, so it lines up with the view.
        void UpdateTitleTrackingSpace()
        {
            Camera head = Camera.main;
            if (head == null) return;
            if (titleSpace == null)
            {
                titleSpace = new GameObject("TitleTrackingSpace").transform;
                transform.SetParent(titleSpace, false);
                Hands.SpawnTitleControllers(titleSpace);
                Plugin.LoggerInstance.LogInfo("Laser and controllers using a tracking space derived from the camera");
            }
            Vector3 headPosition = UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye);
            Quaternion headRotation = UnityEngine.XR.InputTracking.GetLocalRotation(UnityEngine.XR.XRNode.CenterEye);
            Quaternion spaceRotation = head.transform.rotation * Quaternion.Inverse(headRotation);
            titleSpace.SetPositionAndRotation(head.transform.position - spaceRotation * headPosition, spaceRotation);
        }

        static Transform CreateTip(Transform tracked)
        {
            Transform tip = new GameObject("LaserTip").transform;
            tip.SetParent(tracked, false);
            return tip;
        }

        static Shader TransparentShader()
        {
            Shader shader = Shader.Find("Sprites/Default");
            return shader != null ? shader : Shader.Find("UI/Default");
        }

        void StyleBeam()
        {
            lineRenderer.material = new Material(TransparentShader());
            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = 2;
            lineRenderer.startWidth = 0.004f;
            lineRenderer.endWidth = 0.0025f;
            lineRenderer.numCapVertices = 4;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            hitGradient = MakeGradient(0.85f, 0.6f);
            missGradient = MakeGradient(0.6f, 0f);
            lineRenderer.colorGradient = missGradient;
        }

        static Gradient MakeGradient(float startAlpha, float endAlpha)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(BeamColor, 0f), new GradientColorKey(BeamColor, 1f) },
                new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(endAlpha, 1f) });
            return gradient;
        }

        // A small round glow where the laser hits, drawn on a quad facing the laser
        void CreateDot()
        {
            GameObject dotObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dotObject.name = "LaserDot";
            DestroyImmediate(dotObject.GetComponent<Collider>());
            dotMaterial = new Material(TransparentShader());
            dotMaterial.mainTexture = MakeDotTexture(64);
            dotMaterial.color = DotColor;
            // Over the 3D panel's raised buttons (Panel3D, queue 3001), which it sits behind
            dotMaterial.renderQueue = 3002;
            MeshRenderer renderer = dotObject.GetComponent<MeshRenderer>();
            renderer.material = dotMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            dot = dotObject.transform;
            dot.SetParent(transform, false);
            dot.localScale = Vector3.one * DotSize;
            dotObject.SetActive(false);
        }

        static Texture2D MakeDotTexture(int size)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                    // Solid core with a soft falloff
                    float alpha = d < 0.45f ? 1f : Mathf.Clamp01(1f - (d - 0.45f) / 0.55f);
                    alpha *= alpha;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();
            return texture;
        }

        void Update()
        {
            if (lineRenderer == null || tips[0] == null || tips[1] == null)
                return;

            // Without the game's VR rig (title menu) the scene hierarchy can't be trusted to hold the
            // tracking space, so derive it from where the headset camera actually is
            if (Var.VRCamera == null)
                UpdateTitleTrackingSpace();

            // The window code re-parents this object; keep the off-hand tracker in the same tracking space
            if (offHandTracker.parent != transform.parent)
                offHandTracker.SetParent(transform.parent, false);

            for (int h = 0; h < 2; h++)
            {
                Vector3 offsetPosition;
                Quaternion offsetRotation;
                VRControls.GetPointerOffset((VRHand)h, out offsetPosition, out offsetRotation);
                tips[h].localPosition = offsetPosition;
                tips[h].localRotation = offsetRotation;
            }

            VRUIInput.Poll();
            bool quickMenu = WorldMenu.AnyOpen && !VRUIInput.IsUIOpen();
            // The keyboard under a window is a world menu too: the dominant hand points at it when the
            // active hand's laser isn't on the window
            bool keyboard = !quickMenu && WorldMenu.Hovering && !VRUIInput.Active;
            VRHand hand = quickMenu || keyboard ? VRControls.Dominant : VRUIInput.ActiveHand;
            Transform pointer = tips[(int)hand];

            // Press edges only, so held buttons don't repeat every frame
            bool clicked = VRControls.TriggerDown(hand) || VRControls.Down(VRAction.MenuSelect);
            bool pressed = VRControls.TriggerHeld(hand);

            Vector3 origin = pointer.position;
            Vector3 direction = pointer.forward;
            bool hit = false;
            bool poking = false;
            Vector3 hitPoint = Vector3.zero;

            if (Var.fStartMenu)
            {
                hit = RaycastUGUI(origin, direction, out hitPoint);
                if (clicked)
                    ClickSetupMenu(origin, direction);
            }
            else if (quickMenu || keyboard)
            {
                // The quick menu, the VR settings window and the keyboard handle their own clicks
                if (WorldMenu.Hovering)
                {
                    hit = true;
                    hitPoint = WorldMenu.HitPoint;
                    if (WorldMenu.Poking)
                        poking = true;
                }
            }
            else if (VRUIInput.Active)
            {
                hit = true;
                hitPoint = VRUIInput.HitPoint;
                if (VRUIInput.PokeActive)
                {
                    poking = true;
                    pressed = VRUIInput.Button;
                    direction = VRUIInput.PokeNormal;
                }
            }
            else if (Var.isCalibrated)
            {
                hit = RaycastUGUI(origin, direction, out hitPoint);
                if (clicked)
                    ClickUGUIButton(origin, direction);
            }

            bool visible = Var.fStartMenu || !Var.isCalibrated || VRUIInput.IsUIOpen() || quickMenu;
            if (visible)
                PokeUGUIButtons();
            lineRenderer.enabled = visible && !poking;
            if (!visible)
            {
                dot.gameObject.SetActive(false);
                return;
            }
            if (poking)
            {
                // Finger poke: no beam and no dot
                dot.gameObject.SetActive(false);
                return;
            }

            Vector3 end = hit ? hitPoint : origin + direction * MissLength;
            lineRenderer.colorGradient = hit ? hitGradient : missGradient;
            lineRenderer.SetPosition(0, origin);
            lineRenderer.SetPosition(1, end);

            dot.gameObject.SetActive(hit);
            if (hit)
            {
                // Slightly in front of the surface so it never z-fights with it
                dot.position = hitPoint - direction * 0.002f;
                dot.rotation = Quaternion.LookRotation(direction);
                dot.localScale = Vector3.one * (pressed ? DotSize * 0.75f : DotSize);
                dotMaterial.color = pressed ? DotPressedColor : DotColor;
            }
        }

        // Fingertip press on uGUI buttons with colliders (panel bar, setup menu).
        // Clicks once when a fingertip enters a button; it has to leave before it can click again.
        readonly Collider[] pokeOverlap = new Collider[8];
        readonly Collider[] pokedButton = new Collider[2];
        const float PokeRadius = 0.008f;

        void PokeUGUIButtons()
        {
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                Collider touching = null;
                // Only a pointing hand (grip held) pokes
                if (VRControls.Grip((VRHand)h) && HandSkeleton.TryGetFingertip((VRHand)h, out tip))
                {
                    int count = Physics.OverlapSphereNonAlloc(tip, PokeRadius, pokeOverlap, ~0, QueryTriggerInteraction.Collide);
                    for (int i = 0; i < count && touching == null; i++)
                    {
                        GameObject target = pokeOverlap[i].gameObject;
                        if (target.GetComponent<Button>() != null || target.GetComponent<Dropdown>() != null)
                            touching = pokeOverlap[i];
                    }
                }
                if (touching != null && touching != pokedButton[h])
                {
                    Button button = touching.GetComponent<Button>();
                    if (button != null)
                    {
                        button.onClick.Invoke();
                    }
                    else
                    {
                        Dropdown dropdown = touching.GetComponent<Dropdown>();
                        dropdown.value = (dropdown.value + 1) % dropdown.options.Count;
                        dropdown.RefreshShownValue();
                    }
                    VRControls.Haptic((VRHand)h, 0.02f, 0.5f);
                }
                pokedButton[h] = touching;
            }
        }

        // Nearest uGUI Button or Dropdown carrying a BoxCollider (panel bar, setup menu)
        bool RaycastUGUI(Vector3 origin, Vector3 direction, out Vector3 point)
        {
            point = Vector3.zero;
            float best = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, raycastDistance))
            {
                GameObject target = hit.collider.gameObject;
                if ((target.GetComponent<Button>() != null || target.GetComponent<Dropdown>() != null) && hit.distance < best)
                {
                    best = hit.distance;
                    point = hit.point;
                }
            }
            return best < float.MaxValue;
        }

        // uGUI buttons carrying BoxColliders (panel bar)
        void ClickUGUIButton(Vector3 origin, Vector3 direction)
        {
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, raycastDistance))
            {
                Button button = hit.collider.gameObject.GetComponent<Button>();
                if (button != null)
                {
                    button.onClick.Invoke();
                    return;
                }
            }
        }

        void ClickSetupMenu(Vector3 origin, Vector3 direction)
        {
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, raycastDistance))
            {
                Button button = hit.collider.gameObject.GetComponent<Button>();
                if (button != null)
                {
                    button.onClick.Invoke();
                    continue;
                }
                Dropdown dropdown = hit.collider.gameObject.GetComponent<Dropdown>();
                if (dropdown != null)
                {
                    dropdown.value = (dropdown.value + 1) % dropdown.options.Count;
                    dropdown.RefreshShownValue();
                }
            }
        }
    }
}
