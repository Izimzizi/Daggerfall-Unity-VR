using DaggerfallWorkshop.Game;
using UnityEngine;
using UnityEngine.XR;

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

        public static bool Button { get; private set; }
        public static bool ButtonDown { get; private set; }
        public static bool ButtonUp { get; private set; }

        // Discrete mouse-wheel ticks emitted from the thumbstick, rate limited
        public static float ScrollTick { get; private set; }

        // Laser origin; set by SPC
        public static Transform Pointer;

        const float TriggerPressThreshold = 0.8f;
        const float TriggerReleaseThreshold = 0.3f;
        const float RaycastDistance = 20f;
        const float ScrollDeadzone = 0.2f;
        // Wheel ticks per second at full stick deflection
        const float ScrollTicksPerSecond = 12f;

        static int lastPolledFrame = -1;
        static bool triggerHeld;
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
            Active = false;
            ScrollTick = 0;

            InputDevice hand = InputDevices.GetDeviceAtXRNode(Var.leftHanded ? XRNode.LeftHand : XRNode.RightHand);

            float trigger;
            hand.TryGetFeatureValue(CommonUsages.trigger, out trigger);
            if (!triggerHeld && trigger >= TriggerPressThreshold) triggerHeld = true;
            else if (triggerHeld && trigger <= TriggerReleaseThreshold) triggerHeld = false;

            bool pressed = triggerHeld || Input.GetKey(Var.acceptButton);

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

            if (Active)
            {
                Vector2 stick;
                hand.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick);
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
            DaggerfallUI ui = DaggerfallUI.Instance;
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
