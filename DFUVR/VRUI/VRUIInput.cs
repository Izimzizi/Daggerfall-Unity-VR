using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DFUVR
{
    // Single source of truth for VR pointer input on the DFU UI panel.
    // Instead of moving the OS cursor, the pointer position and button state are
    // injected straight into DFU (see UIInputPatches), so monitor resolution and
    // window focus no longer matter.
    //
    // Coordinates: DFU lays its IMGUI out in screen-pixel space (0..Screen.width,
    // 0..Screen.height, top-left origin) and stretches that onto the render texture.
    // So a UV on the panel maps to layout space as (u * Screen.width, (1 - v) * Screen.height).
    public static class VRUIInput
    {
        // Pointer is over the DFU panel this frame
        public static bool Active { get; private set; }
        // Cursor in DFU layout space, top-left origin
        public static Vector2 Cursor { get; private set; }
        public static Vector3 HitPoint { get; private set; }

        // Left click: dominant trigger or Menu Select
        public static bool Button { get; private set; }
        public static bool ButtonDown { get; private set; }
        public static bool ButtonUp { get; private set; }
        // Right click (item info etc.): Menu Info
        public static bool Button1 { get; private set; }
        public static bool Button1Down { get; private set; }
        public static bool Button1Up { get; private set; }

        // Discrete mouse-wheel ticks emitted from the thumbstick, rate limited
        public static float ScrollTick { get; private set; }

        // Laser origins per hand (indexed by VRHand); set by SPC
        public static readonly Transform[] Pointers = new Transform[2];

        // Hand that drives DFU windows: the last one whose trigger was pressed while a window was open
        public static VRHand ActiveHand { get { return activeHandChosen ? activeHand : VRControls.Dominant; } }
        static VRHand activeHand;
        static bool activeHandChosen;

        public static Transform Pointer
        {
            get
            {
                Transform pointer = Pointers[(int)ActiveHand];
                return pointer != null ? pointer : Pointers[(int)VRControls.Dominant];
            }
        }

        // The live DaggerfallUI, captured in its Awake (see VRUITrackInstancePatch)
        public static DaggerfallUI TrackedUI;

        const float RaycastDistance = 20f;
        const float ScrollDeadzone = 0.2f;
        // Wheel ticks per second at full stick deflection
        const float ScrollTicksPerSecond = 12f;

        // Finger poke: with grip held (a pointing hand), a fingertip within reach of the panel's front
        // side takes over from the laser
        public static bool PokeActive { get; private set; }
        public static VRHand PokeHand { get; private set; }
        // The panel's facing (viewing direction) while poking, for drawing the fingertip dot
        public static Vector3 PokeNormal { get; private set; }
        // Fingertip distance in front of the panel (negative = pushed in), and whether it is over the panel
        public static float PokeDepth { get; private set; }
        public static bool PokeOverPanel { get; private set; }
        static bool pokePressed;
        static float lastPokeDepth = float.MaxValue;
        static Vector2 pressCursor;
        static Vector3 pressPoint;
        static bool cursorFrozen;
        // Meters. Poke mode starts within PokeEnter in front of the panel and ends past PokeExit
        const float PokeEnter = 0.15f;
        const float PokeExit = 0.20f;
        // A press releases once the fingertip is back out this far
        const float PokeRelease = 0.008f;
        // Fingertip this far behind the surface no longer counts (reaching through the panel)
        const float PokeBehind = 0.06f;
        // Slack around the panel edges, as a fraction of its size
        const float PokeMargin = 0.05f;
        // The cursor stays where the press started until the finger has moved this far along the panel
        const float FreezeDistance = 0.01f;

        static int lastPolledFrame = -1;
        static float scrollAccumulator;
        static Collider panelCollider;
        static Bounds panelBounds;

        // Safe to call any number of times per frame: only the first call does work,
        // so the result is identical no matter whether SPC.Update or a DFU patch runs first.
        public static void Poll()
        {
            if (lastPolledFrame == Time.frameCount)
                return;
            lastPolledFrame = Time.frameCount;

            bool wasButton = Button;
            bool wasButton1 = Button1;
            Active = false;
            ScrollTick = 0;

            // Pulling the other hand's trigger hands the laser over (not in the middle of a drag)
            VRHand other = ActiveHand == VRHand.Left ? VRHand.Right : VRHand.Left;
            if (!wasButton && Pointers[(int)other] != null && VRControls.TriggerDown(other) && IsUIOpen())
            {
                activeHand = other;
                activeHandChosen = true;
            }

            bool wasPoking = PokeActive;
            PokeActive = false;
            Collider col = Var.isCalibrated && IsUIOpen() && !VRSettingsWindow.Welcoming ? GetPanelCollider() : null;
            bool panelUsable = col != null && col.enabled && col.gameObject.activeInHierarchy;

            if (panelUsable)
                UpdatePoke(col, wasPoking);
            else
                ResetPoke();

            if (!PokeActive && panelUsable && Pointer != null)
            {
                RaycastHit hit;
                Ray ray = new Ray(Pointer.position, Pointer.forward);
                if (col.Raycast(ray, out hit, RaycastDistance))
                {
                    // With 3D menus the window's surface stands in front of the panel: aim at it there,
                    // so the dot and the click are where the surface is seen
                    Vector3 point = hit.point;
                    float lift = Panel3D.SurfaceLift;
                    if (lift > 0f)
                    {
                        Vector3 normal = Vector3.Dot(hit.normal, ray.direction) < 0f ? hit.normal : -hit.normal;
                        float distance;
                        if (new Plane(normal, hit.point + normal * lift * Var.worldScale).Raycast(ray, out distance))
                            point = ray.GetPoint(distance);
                    }
                    if (InContent(HitToUV(point), 0f))
                    {
                        Cursor = ToCursor(HitToUV(point));
                        HitPoint = point;
                        Active = true;
                    }
                }
            }

            bool pressed = (PokeActive && pokePressed) || VRControls.TriggerHeld(ActiveHand) || VRControls.Get(VRAction.MenuSelect);
            bool pressed1 = VRControls.Get(VRAction.MenuInfo);

            // A press only starts while pointing at the panel, but a held press
            // survives sliding off it so drags (scrollbars, sliders) end cleanly.
            Button = pressed && (Active || wasButton);
            ButtonDown = Button && !wasButton;
            ButtonUp = !Button && wasButton;
            Button1 = pressed1 && (Active || wasButton1);
            Button1Down = Button1 && !wasButton1;
            Button1Up = !Button1 && wasButton1;

            if (Active)
            {
                Vector2 stick = VRControls.MenuScroll;
                if (Mathf.Abs(stick.y) > ScrollDeadzone)
                {
                    scrollAccumulator += stick.y * ScrollTicksPerSecond * Time.unscaledDeltaTime;
                    if (scrollAccumulator >= 1f) { ScrollTick = 0.1f; scrollAccumulator -= 1f; }
                    else if (scrollAccumulator <= -1f) { ScrollTick = -0.1f; scrollAccumulator += 1f; }
                }
                else
                {
                    scrollAccumulator = 0;
                }
            }
            else
            {
                scrollAccumulator = 0;
            }
        }

        static void ResetPoke()
        {
            pokePressed = false;
            lastPokeDepth = float.MaxValue;
        }

        // Picks the fingertip nearest the panel's front within reach, then runs the press state machine:
        // a press starts when the fingertip crosses the surface from the front (never from behind or the
        // side) and ends when it comes back out past PokeRelease.
        static void UpdatePoke(Collider col, bool wasPoking)
        {
            Transform panel = col.transform;
            // Viewers look along the panel's +Z, so its front faces -Z
            Vector3 normal = -panel.forward;
            // The board mesh has some thickness: measure from its visible front face, not its middle,
            // or the finger sinks into the picture before a press registers
            Vector3 origin = panel.TransformPoint(new Vector3(panelBounds.center.x, panelBounds.center.y, panelBounds.min.z));
            PokeNormal = panel.forward;

            bool found = false;
            VRHand best = VRHand.Right;
            float bestDepth = float.MaxValue;
            Vector3 bestPoint = Vector3.zero;
            Vector2 bestUV = Vector2.zero;
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                // Only a pointing hand (grip held) pokes; an open hand on the panel does nothing
                if (!VRControls.Grip((VRHand)h)) continue;
                if (!HandSkeleton.TryGetFingertip((VRHand)h, out tip)) continue;
                bool continuing = wasPoking && PokeHand == (VRHand)h;
                // In the player's own metres (the rig's scale divided out), like Panel3D's key heights
                float worldDepth = Vector3.Dot(tip - origin, normal);
                float depth = worldDepth / Var.worldScale;
                if (depth > (continuing ? PokeExit : PokeEnter) || depth < -PokeBehind) continue;
                // A new poke has to start in front of the panel
                if (!continuing && depth <= 0f) continue;
                Vector3 onPanel = tip - normal * worldDepth;
                Vector2 uv = HitToUV(onPanel);
                if (!InContent(uv, PokeMargin)) continue;
                if (depth < bestDepth)
                {
                    found = true;
                    best = (VRHand)h;
                    bestDepth = depth;
                    bestPoint = onPanel;
                    bestUV = uv;
                }
            }

            if (!found)
            {
                ResetPoke();
                return;
            }
            if (!wasPoking || PokeHand != best)
            {
                pokePressed = false;
                lastPokeDepth = bestDepth;
            }

            PokeHand = best;
            PokeActive = true;
            activeHand = best;
            activeHandChosen = true;

            Vector2 cursor = ToCursor(new Vector2(Mathf.Clamp01(bestUV.x), Mathf.Clamp01(bestUV.y)));
            if (!pokePressed && lastPokeDepth > 0f && bestDepth <= 0f)
            {
                pokePressed = true;
                pressCursor = cursor;
                pressPoint = bestPoint;
                cursorFrozen = true;
                VRControls.Haptic(best, 0.02f, 0.5f);
            }
            else if (pokePressed && bestDepth > PokeRelease)
            {
                pokePressed = false;
            }
            if (pokePressed && cursorFrozen)
            {
                if ((bestPoint - pressPoint).magnitude > FreezeDistance) cursorFrozen = false;
                else cursor = pressCursor;
            }
            lastPokeDepth = bestDepth;
            PokeDepth = bestDepth;
            PokeOverPanel = bestUV.x >= 0f && bestUV.x <= 1f && bestUV.y >= 0f && bestUV.y <= 1f;

            Cursor = cursor;
            HitPoint = bestPoint;
            Active = true;
        }

        // Any window above the HUD (title menu, inventory, pause, dialogs...) counts as open UI
        public static bool IsUIOpen()
        {
            // Never touch DaggerfallUI.Instance here: when no UI exists yet it *creates* one,
            // and this runs every frame from startup. Use the instance DFU itself created.
            DaggerfallUI ui = TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null)
                return false;
            object top = ui.UserInterfaceManager.TopWindow;
            return top != null && top != (object)ui.DaggerfallHUD;
        }

        static Collider GetPanelCollider()
        {
            if (panelCollider == null)
            {
                GameObject vrui = GameObject.Find("VRUI");
                if (vrui != null)
                {
                    panelCollider = vrui.GetComponent<MeshCollider>();
                    // The collider keeps the board mesh; the renderer's mesh changes while a window is shown
                    MeshCollider meshCollider = panelCollider as MeshCollider;
                    panelBounds = meshCollider != null && meshCollider.sharedMesh != null ? meshCollider.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
                }
            }
            return panelCollider;
        }

        // The panel mesh is a flat board in its local XY plane with UVs spanning its bounds.
        // Mapping through the bounds avoids RaycastHit.textureCoord, which needs a CPU-readable, non-convex mesh.
        static Vector2 HitToUV(Vector3 worldPoint)
        {
            Vector3 local = panelCollider.transform.InverseTransformPoint(worldPoint);
            float u = Mathf.InverseLerp(panelBounds.min.x, panelBounds.max.x, local.x);
            float v = Mathf.InverseLerp(panelBounds.min.y, panelBounds.max.y, local.y);
            return new Vector2(u, v);
        }

        // Whether a panel UV falls on the shown part of the window (PanelGrab.Content), with some slack
        static bool InContent(Vector2 uv, float margin)
        {
            Rect c = PanelGrab.Content;
            return uv.x >= c.xMin - margin && uv.x <= c.xMax + margin && uv.y >= c.yMin - margin && uv.y <= c.yMax + margin;
        }

        // Panel UV -> DFU layout pixels (top-left origin). The panel may show only part of the UI
        // texture (PanelGrab crops away the black bars beside DFU's native panel).
        static Vector2 ToCursor(Vector2 panelUV)
        {
            Rect crop = PanelGrab.Crop;
            float u = crop.x + panelUV.x * crop.width;
            float v = crop.y + panelUV.y * crop.height;
            return new Vector2(u * Screen.width, (1f - v) * Screen.height);
        }

        #region Transpiler shims
        // Replaces Input.GetAxis inside BaseScreenComponent.Update so the thumbstick drives the mouse wheel
        public static float GetAxisShim(string axisName)
        {
            float value = Input.GetAxis(axisName);
            if (axisName == "Mouse ScrollWheel")
            {
                Poll();
                if (Active && ScrollTick != 0)
                    return ScrollTick;
            }
            return value;
        }
        #endregion
    }
}
