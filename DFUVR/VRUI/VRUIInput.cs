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

            bool pressed = VRControls.TriggerHeld(ActiveHand) || VRControls.Get(VRAction.MenuSelect);
            bool pressed1 = VRControls.Get(VRAction.MenuInfo);

            if (Pointer != null && Var.isCalibrated && IsUIOpen())
            {
                Collider col = GetPanelCollider();
                RaycastHit hit;
                if (col != null && col.enabled && col.gameObject.activeInHierarchy &&
                    col.Raycast(new Ray(Pointer.position, Pointer.forward), out hit, RaycastDistance))
                {
                    Vector2 uv = HitToUV(hit.point);
                    Cursor = new Vector2(uv.x * Screen.width, (1f - uv.y) * Screen.height);
                    HitPoint = hit.point;
                    Active = true;
                }
            }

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
                    MeshFilter filter = vrui.GetComponent<MeshFilter>();
                    panelBounds = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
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
