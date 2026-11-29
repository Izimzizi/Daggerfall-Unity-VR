using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;
using uWindowCapture;

namespace DFUVR
{
    // Laser pointer. On the DFU UI panel it no longer touches the OS cursor: VRUIInput
    // computes the hit and UIInputPatches injects it into DFU. This class draws the laser
    // and handles the uGUI objects (VR keyboard, first-start setup menu) via their colliders.
    public class SPC : MonoBehaviour
    {
        private LineRenderer lineRenderer;
        private TrackedPoseDriver trackedPoseDriver;
        // Child of the tracked controller placed at the pointing pose (SteamVR "tip" + calibration pitch)
        private Transform tip;

        public float raycastDistance = 20f;
        const float laserLength = 10f;

        // Only used before UI.Calibrate has attached the render target, while the panel
        // still shows a desktop window capture. TODO: remove with the title-menu capture (plan phase 6).
        private UwcWindowTexture wTexture;
        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, int dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);
        private const uint MOUSEEVENTF_LEFTDOWN = 0x02;
        private const uint MOUSEEVENTF_LEFTUP = 0x04;

        public void Initialize(LineRenderer line, GraphicRaycaster graphicRaycaster, TrackedPoseDriver tracked)
        {
            if (!Var.fStartMenu && Var.isFirst)
            {
                wTexture = GameObject.Find("VRUI").GetComponent<UwcWindowTexture>();
                wTexture.type = WindowTextureType.Window;
                wTexture.partialWindowTitle = "Daggerfall";
            }

            lineRenderer = line;
            trackedPoseDriver = tracked;
            tip = new GameObject("LaserTip").transform;
            tip.SetParent(tracked.transform, false);
            VRUIInput.Pointer = tip;
        }

        void Update()
        {
            if (trackedPoseDriver == null || lineRenderer == null)
                return;

            Vector3 offsetPosition;
            Quaternion offsetRotation;
            VRControls.GetPointerOffset(VRControls.Dominant, out offsetPosition, out offsetRotation);
            tip.localPosition = offsetPosition;
            tip.localRotation = offsetRotation;

            // Press edges only, so held buttons don't repeat keyboard keys every frame
            bool clicked = VRControls.TriggerDown(VRControls.Dominant) || VRControls.Down(VRAction.MenuSelect);

            Transform pointer = tip;
            Vector3 lineStart = pointer.position;
            Vector3 lineEnd = lineStart + pointer.forward * laserLength;

            if (Var.fStartMenu)
            {
                if (clicked)
                    ClickSetupMenu(lineStart, pointer.forward);
            }
            else if (!Var.isCalibrated)
            {
                if (clicked)
                    ClickCapturedWindow(lineStart, pointer.forward);
            }
            else
            {
                VRUIInput.Poll();
                if (VRUIInput.Active)
                    lineEnd = VRUIInput.HitPoint;
                else if (QuickMenu.Hovering)
                    lineEnd = QuickMenu.HitPoint; // QuickMenu handles its own clicks
                else if (clicked)
                    ClickUGUIButton(lineStart, pointer.forward);
            }

            // Only draw the laser when there is something to point at
            lineRenderer.enabled = Var.fStartMenu || !Var.isCalibrated || VRUIInput.IsUIOpen() || QuickMenu.IsOpen;
            lineRenderer.SetPosition(0, lineStart);
            lineRenderer.SetPosition(1, lineEnd);
        }

        // VR keyboard keys carry BoxColliders (see Var.InitKeyboard)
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

        void ClickCapturedWindow(Vector3 origin, Vector3 direction)
        {
            var result = UwcWindowTexture.RayCast(origin, direction, raycastDistance, -1);
            if (!result.hit)
                return;
            Vector2 desktopCoord = result.desktopCoord;
            SetCursorPos((int)desktopCoord.x, (int)desktopCoord.y);
            mouse_event(MOUSEEVENTF_LEFTDOWN, (uint)desktopCoord.x, (uint)desktopCoord.y, 0, 0);
            mouse_event(MOUSEEVENTF_LEFTUP, (uint)desktopCoord.x, (uint)desktopCoord.y, 0, 0);
        }
    }
}
