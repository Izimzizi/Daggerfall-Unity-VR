using UnityEngine;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;

namespace DFUVR
{
    // Laser pointer for both hands. VRUIInput decides which hand is active on DFU windows
    // (the last one whose trigger was pressed); the quick menu and VR settings window always use the dominant hand.
    // Only the active laser is drawn, while it's out (MenuLaser): a soft beam that ends at what it hits, with a dot there.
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
        // With a hit the beam fades out before reaching it, like SteamVR's: the dot marks the spot. It ends at
        // this share of the way, and at least BeamGap short of the surface
        const float BeamShare = 0.75f;
        const float BeamGap = 0.03f;
        // The dot lies flat on the surface this far in front of it (times the world scale), so it never z-fights
        const float DotLift = 0.0015f;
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

            UICamera.AddUI(gameObject);
            GameObject offObject = new GameObject("LaserPointerOffHand");
            UICamera.AddUI(offObject);
            offObject.transform.SetParent(transform.parent, false);
            TrackedPoseDriver offDriver = offObject.AddComponent<TrackedPoseDriver>();
            offDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController,
                offHand == VRHand.Left ? TrackedPoseDriver.TrackedPose.LeftPose : TrackedPoseDriver.TrackedPose.RightPose);
            offHandTracker = offObject.transform;
            tips[(int)offHand] = CreateTip(offHandTracker);

            VRUIInput.Pointers[0] = tips[0];
            VRUIInput.Pointers[1] = tips[1];
            for (int h = 0; h < 2; h++)
            {
                // In the tracking space, not under the controller: its TrackedPoseDriver moves it again after
                // SmoothAim (later in Update and before rendering), which would carry each frame's raw movement,
                // the tremor, straight into anything below it
                aims[h] = new GameObject("LaserAim").transform;
                aims[h].SetParent(transform.parent, false);
                VRUIInput.Aims[h] = aims[h];
            }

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

        // Laser smoothing (Var.laserSmoothing), like SteamVR's: a 1-euro filter on where the laser ends. The aim
        // eases toward the controller's direction with a cutoff that rises with how fast the dot moves over the
        // surface (the controller's turning speed, itself filtered at SpeedCutoff, times the distance to the hit):
        // MinCutoff while it barely moves, so tremor and the nudge of pulling the trigger are taken out, Beta more per
        // metre a second, so a real movement follows with next to no lag. It never predicts, so the dot only ever
        // moves between where it was and where the controller points. Never more than MaxLag degrees from the
        // controller. It runs just before rendering (OnBeforeRender), after the controllers' TrackedPoseDrivers take
        // their newest pose, and is kept in the tracking space, so turning and walking carry it without lag. Only the
        // direction is smoothed; the beam fades out before the hit, so the smoothing shows only at its end.
        readonly Transform[] aims = new Transform[2];
        readonly Quaternion[] smoothAim = new Quaternion[2];
        readonly Quaternion[] lastRaw = new Quaternion[2];
        readonly Vector3[] aimVelocity = new Vector3[2];  // the controller's turning, degrees a second, filtered
        readonly bool[] aimStarted = new bool[2];
        const float MinCutoff = 1.2f;    // Hz while the dot is still
        const float Beta = 25f;          // Hz more per metre a second of the dot
        const float SpeedCutoff = 1.5f;  // Hz, for the speed that sets the cutoff
        const float DefaultDistance = 1f;
        const float MaxLag = 4f;
        float hitDistance = DefaultDistance;

        internal static float Alpha(float cutoff, float dt)
        {
            return 1f - Mathf.Exp(-dt * 2f * Mathf.PI * cutoff);
        }

        internal static Vector3 RotationVector(Quaternion q)
        {
            float angle;
            Vector3 axis;
            q.ToAngleAxis(out angle, out axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsInfinity(axis.x) || float.IsNaN(axis.x) || Mathf.Abs(angle) < 1e-5f) return Vector3.zero;
            return axis * angle;
        }

        void SmoothAim(int h, float dt)
        {
            Transform tip = tips[h], aim = aims[h];
            if (tip == null || aim == null) return;
            if (aim.parent != transform.parent) aim.SetParent(transform.parent, false);
            Transform space = aim.parent;
            Quaternion toSpace = space != null ? Quaternion.Inverse(space.rotation) : Quaternion.identity;
            Quaternion raw = toSpace * tip.rotation;
            if (!Var.laserSmoothing || !aimStarted[h] || dt <= 0f || dt > 0.25f)
            {
                smoothAim[h] = raw;
                lastRaw[h] = raw;
                aimVelocity[h] = Vector3.zero;
                aimStarted[h] = true;
            }
            else
            {
                Vector3 velocity = RotationVector(raw * Quaternion.Inverse(lastRaw[h])) / dt;
                lastRaw[h] = raw;
                aimVelocity[h] = Vector3.Lerp(aimVelocity[h], velocity, Alpha(SpeedCutoff, dt));
                float dotSpeed = aimVelocity[h].magnitude * Mathf.Deg2Rad * hitDistance;
                smoothAim[h] = Quaternion.Slerp(smoothAim[h], raw, Alpha(MinCutoff + Beta * dotSpeed, dt));
                float lag = Quaternion.Angle(smoothAim[h], raw);
                if (lag > MaxLag)
                    smoothAim[h] = Quaternion.Slerp(raw, smoothAim[h], MaxLag / lag);
            }
            aim.position = tip.position;
            aim.localRotation = smoothAim[h];
        }

        static Shader TransparentShader()
        {
            Shader shader = Shader.Find("Sprites/Default");
            return shader != null ? shader : Shader.Find("UI/Default");
        }

        void StyleBeam()
        {
            lineRenderer.material = new Material(TransparentShader());
            // After the menus (canvases and the panel at 3000, Panel3D's keys at 3001, voxels at 3002), and
            // depth-tested: the menus' pictures write depth (VRShaders.UIDepth) and their stone is opaque, so the
            // beam shows in front of them and hides behind them; with the dot
            lineRenderer.material.renderQueue = 3003;
            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = 2;
            lineRenderer.startWidth = 0.004f;
            lineRenderer.endWidth = 0.0025f;
            lineRenderer.numCapVertices = 4;
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            hitGradient = MakeGradient(0.85f, 0.7f, 0f);
            missGradient = MakeGradient(0.6f, 0.45f, 0f);
            lineRenderer.colorGradient = missGradient;
        }

        static Gradient MakeGradient(float startAlpha, float midAlpha, float endAlpha)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(BeamColor, 0f), new GradientColorKey(BeamColor, 1f) },
                new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(midAlpha, 0.4f), new GradientAlphaKey(endAlpha, 1f) });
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
            // After the menus, depth-tested like the beam; it lies on their surface (DotLift in front)
            dotMaterial.renderQueue = 3003;
            MeshRenderer renderer = dotObject.GetComponent<MeshRenderer>();
            renderer.material = dotMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            dot = dotObject.transform;
            // In the tracking space like the aims: under the controller it would follow the raw pose to render
            dot.SetParent(transform.parent, false);
            UICamera.AddUI(dotObject);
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
            if (dot.parent != transform.parent)
                dot.SetParent(transform.parent, false);

            for (int h = 0; h < 2; h++)
            {
                Vector3 offsetPosition;
                Quaternion offsetRotation;
                VRControls.GetPointerOffset((VRHand)h, out offsetPosition, out offsetRotation);
                tips[h].localPosition = offsetPosition;
                tips[h].localRotation = offsetRotation;
                // The aim turns in OnBeforeRender; here it only keeps to the tip (and starts on the first frame)
                if (!aimStarted[h] || !Var.laserSmoothing) SmoothAim(h, 0f);
                else if (aims[h] != null) aims[h].position = tips[h].position;
            }

            VRUIInput.Poll();
            // The first-start welcome stays over the title menu's window, which is put away meanwhile
            bool quickMenu = WorldMenu.AnyOpen && (!VRUIInput.IsUIOpen() || VRSettingsWindow.Welcoming);
            // The keyboard under a window is a world menu too: the dominant hand points at it when the
            // active hand's laser isn't on the window
            bool keyboard = !quickMenu && WorldMenu.Hovering && !VRUIInput.Active;
            VRHand hand = quickMenu || keyboard ? VRControls.Dominant : VRUIInput.ActiveHand;
            Transform pointer = aims[(int)hand] != null ? aims[(int)hand] : tips[(int)hand];

            // A hand carrying a menu, or with its fist, fingertip or open hand on the automap's hologram, has no laser, nor has
            // one whose trigger hasn't brought it out
            bool carrying = PanelGrip.Holding(hand) || AutomapVR.HandOn(hand) || AutomapVR.FingerIn(hand) || PanelStandIn.HandOn(hand) || !MenuLaser.Out(hand);

            // Press edges only, so held buttons don't repeat every frame
            bool clicked = MenuLaser.PressDown(hand);
            bool pressed = MenuLaser.Held(hand);

            Vector3 origin = pointer.position;
            Vector3 direction = pointer.forward;
            bool hit = false;
            bool poking = false;
            Vector3 hitPoint = Vector3.zero;
            Vector3 hitNormal = Vector3.zero;

            if (quickMenu || keyboard)
            {
                // The quick menu, the VR settings window and the keyboard handle their own clicks
                if (WorldMenu.Hovering)
                {
                    hit = true;
                    hitPoint = WorldMenu.HitPoint;
                    hitNormal = WorldMenu.HitNormal;
                    if (WorldMenu.Poking)
                        poking = true;
                }
            }
            else if (VRUIInput.Active)
            {
                hit = true;
                hitPoint = VRUIInput.HitPoint;
                hitNormal = VRUIInput.HitNormal;
                if (VRUIInput.PokeActive)
                {
                    poking = true;
                    pressed = VRUIInput.Button;
                    direction = VRUIInput.PokeNormal;
                }
            }
            else if (Var.isCalibrated && !carrying)
            {
                hit = RaycastUGUI(origin, direction, out hitPoint, out hitNormal);
                if (clicked)
                    ClickUGUIButton(origin, direction);
            }

            bool visible = !Var.isCalibrated || VRUIInput.IsUIOpen() || quickMenu;
            if (visible)
                PokeUGUIButtons();
            drawn = visible && !poking && !carrying;
            if (drawn && hit) MenuLaser.OnMenu();
            lineRenderer.enabled = drawn;
            if (!drawn)
            {
                // Hidden, or a finger poke: no beam and no dot
                dot.gameObject.SetActive(false);
                return;
            }
            drawHand = (int)hand;
            // How far the dot is, in the player's own metres, for the smoothing's speed
            hitDistance = hit ? Mathf.Clamp(Vector3.Distance(origin, hitPoint) / Mathf.Max(0.01f, Var.worldScale), 0.2f, 5f) : DefaultDistance;
            drawHit = hit;
            drawPoint = hitPoint;
            drawNormal = hitNormal;
            drawPressed = pressed;
            Draw(origin, direction, hit, hitPoint, hitNormal, pressed);
        }

        // What Update found, drawn again in OnBeforeRender along the aim as it is then
        bool drawn, drawHit, drawPressed;
        int drawHand;
        Vector3 drawPoint, drawNormal;
        int renderedFrame = -1;
        float lastRenderTime;

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        // After the controllers' TrackedPoseDrivers (subscribed earlier) take their newest pose: smooth the aims
        // and draw the beam and dot from them, so they stay with the drawn controller even in fast movement
        void OnBeforeRender()
        {
            if (renderedFrame == Time.frameCount || lineRenderer == null || tips[0] == null || tips[1] == null) return;
            renderedFrame = Time.frameCount;
            float now = Time.unscaledTime;
            float dt = now - lastRenderTime;
            lastRenderTime = now;
            for (int h = 0; h < 2; h++)
                SmoothAim(h, dt);
            if (!drawn || aims[drawHand] == null) return;

            Vector3 origin = aims[drawHand].position, direction = aims[drawHand].forward;
            Vector3 point = drawPoint;
            if (drawHit && drawNormal.sqrMagnitude > 0.5f)
            {
                // Where the aim meets the surface Update found, if that's close to the hit
                float distance;
                Vector3 moved;
                if (new Plane(drawNormal, drawPoint).Raycast(new Ray(origin, direction), out distance)
                    && ((moved = origin + direction * distance) - drawPoint).sqrMagnitude < 0.05f * 0.05f)
                    point = moved;
            }
            Draw(origin, direction, drawHit, point, drawNormal, drawPressed);
        }

        void Draw(Vector3 origin, Vector3 direction, bool hit, Vector3 hitPoint, Vector3 hitNormal, bool pressed)
        {
            Vector3 end = origin + direction * MissLength;
            if (hit)
            {
                float distance = Vector3.Distance(origin, hitPoint);
                end = origin + (hitPoint - origin).normalized * Mathf.Max(0f, Mathf.Min(distance * BeamShare, distance - BeamGap));
            }
            lineRenderer.colorGradient = hit ? hitGradient : missGradient;
            lineRenderer.SetPosition(0, origin);
            lineRenderer.SetPosition(1, end);

            dot.gameObject.SetActive(hit);
            if (hit)
            {
                // Flat on the surface, slightly in front of it so it never z-fights with it
                Vector3 normal = hitNormal.sqrMagnitude > 0.5f ? hitNormal.normalized : -direction;
                if (Vector3.Dot(normal, direction) > 0f) normal = -normal;
                dot.position = hitPoint + normal * DotLift * Var.worldScale;
                dot.rotation = Quaternion.LookRotation(-normal);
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
                if (VRUIInput.Pointing((VRHand)h) && HandSkeleton.TryGetFingertip((VRHand)h, out tip))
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
        bool RaycastUGUI(Vector3 origin, Vector3 direction, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;
            float best = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, raycastDistance))
            {
                GameObject target = hit.collider.gameObject;
                if ((target.GetComponent<Button>() != null || target.GetComponent<Dropdown>() != null) && hit.distance < best)
                {
                    best = hit.distance;
                    point = hit.point;
                    normal = hit.normal;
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
    }
}
