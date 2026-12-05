using DaggerfallWorkshop.Game;
using UserInterfaceWindow = DaggerfallWorkshop.Game.UserInterface.UserInterfaceWindow;
using Panel = DaggerfallWorkshop.Game.UserInterface.Panel;
using BaseScreenComponent = DaggerfallWorkshop.Game.UserInterface.BaseScreenComponent;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // Owns how the DFU UI panel (VRUI) looks and moves while a menu is open:
    // - Size and place: within arm's reach (so it can be poked), a little below eye level, facing the eyes.
    // - Crop: DFU windows draw a 320x200 native panel and fill the rest of the screen with black bars.
    //   While a window is open the panel shows only the native panel's area, at its aspect.
    // - Transparency: DFU clears the UI texture to transparent, but the panel's own shader is opaque,
    //   so gaps in windows (spellbook) showed black. While shown the panel uses an alpha-blended material.
    // - Grab: grip with the hand on one of the panel's edges carries it until release; the middle is
    //   left for pointing and poking.
    //   A bar above the panel has a Recenter button.
    // - The drawn weapon is hidden, and the stone keyboard (StoneKeyboard) goes below the panel (KeyboardPose).
    // When no menu is open the panel is hidden, and its original scale, mesh, material are
    // restored.
    // Lives on the VRUI object.
    public class PanelGrab : MonoBehaviour
    {
        // Meters. Distance from the eyes along the flat view direction, and panel height when shown.
        public const float DefaultDistance = 0.6f;
        const float PanelHeight = 0.42f;
        // How far the panel's center sits below eye level
        public const float BelowEyes = 0.12f;
        // A grip only grabs the panel with the hand on it: the controller within this distance of the
        // surface. Pointing at it with the laser, or poking with a fingertip (the controller is then
        // ~10 cm back), never grabs, so grip stays free for making a pointing hand.
        const float GrabReach = 0.06f;
        // The edge zone: from EdgeInside within the panel's border to EdgeOutside beyond it (meters)
        const float EdgeInside = 0.05f;
        const float EdgeOutside = 0.04f;

        // The panel of the game's UI (the game scene's VRUI); StoneKeyboard places itself by it
        public static PanelGrab Instance { get; private set; }

        // Keyboard: where its top edge sits relative to the panel's bottom edge, in metres (below the
        // margin where the panel takes pokes, VRUIInput.PokeMargin)
        const float KeyboardBelow = 0.05f;
        const float KeyboardToward = 0.05f;
        const float KeyboardTilt = 40f;

        MeshFilter meshFilter;
        Collider panelCollider;
        Bounds meshBounds;

        bool shown;
        Vector3 hiddenScale;
        Rect appliedCrop = new Rect(0, 0, 1, 1);

        // Crop in layout UV space (0..1, v up): the window's native panel, which the panel's full frame
        // stands for; read by VRUIInput
        public static Rect Crop = new Rect(0, 0, 1, 1);
        // The part of that frame actually drawn and shown (0..1 across the frame, v up). Floating windows
        // (pause menu, spellbook) only cover part of their native panel; the rest isn't shown, grabbed or
        // pointed at.
        public static Rect Content = new Rect(0, 0, 1, 1);
        Rect appliedContent = new Rect(0, 0, 1, 1);

        int grabHand = -1;
        Vector3 grabLocalPosition;
        Quaternion grabLocalRotation;

        Transform bar;
        // Canvas units: 1 unit = BarScale meters
        const float BarScale = 0.00035f;
        const float BarWidth = 700f;
        const float BarHeight = 80f;

        void Start()
        {
            Instance = this;
            panelCollider = GetComponent<Collider>();
            meshFilter = GetComponent<MeshFilter>();
            meshBounds = meshFilter != null && meshFilter.sharedMesh != null ? meshFilter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            BuildBar();
        }

        static Transform Head()
        {
            Camera head = Var.VRCamera != null ? Var.VRCamera : Camera.main;
            return head != null ? head.transform : null;
        }

        // Places the panel in front of the head, a little below the eyes, facing them, and pulls it in
        // front of walls or furniture in between. Triggers and the mod's own objects don't count.
        public static void PlaceInFront(Transform panel, Transform head, float distance)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
            forward.Normalize();

            // Distances are the player's own metres, scaled with the rig (Var.worldScale)
            distance *= Var.worldScale;
            Vector3 target = head.position + forward * distance - Vector3.up * BelowEyes * Var.worldScale;
            Vector3 toTarget = target - head.position;
            float placeDistance = toTarget.magnitude;
            int layerMask = ~LayerMask.GetMask("Automap");
            foreach (RaycastHit hit in Physics.RaycastAll(head.position, toTarget.normalized, placeDistance, layerMask, QueryTriggerInteraction.Ignore))
            {
                if (Ignored(panel, hit)) continue;
                placeDistance = Mathf.Min(placeDistance, Mathf.Max(0.3f * Var.worldScale, hit.distance - 0.05f * Var.worldScale));
                LogPull(panel, hit);
            }

            panel.position = head.position + toTarget.normalized * placeDistance;
            // Facing the eyes: tilted back slightly, like a screen on a desk
            panel.rotation = Quaternion.LookRotation(panel.position - head.position, Vector3.up);
        }

        // The target pulled in front of walls or furniture between the eyes and it (not nearer than 30 cm)
        public static Vector3 PullIn(Transform panel, Vector3 head, Vector3 target)
        {
            Vector3 toTarget = target - head;
            float distance = toTarget.magnitude;
            if (distance < 1e-4f) return target;
            float placeDistance = distance;
            int layerMask = ~LayerMask.GetMask("Automap");
            foreach (RaycastHit hit in Physics.RaycastAll(head, toTarget / distance, distance, layerMask, QueryTriggerInteraction.Ignore))
            {
                if (Ignored(panel, hit)) continue;
                placeDistance = Mathf.Min(placeDistance, Mathf.Max(0.3f * Var.worldScale, hit.distance - 0.05f * Var.worldScale));
                LogPull(panel, hit);
            }
            return head + toTarget / distance * placeDistance;
        }

        // What placing a window doesn't pull it in front of: the window itself, the mod's objects, and the player's
        // own body (its CharacterController follows the head a frame late, so right after a recentre the ray from
        // the eyes could leave the body and hit it, pulling the window a little nearer each time)
        static bool Ignored(Transform panel, RaycastHit hit)
        {
            Transform t = hit.transform;
            if (t == panel || t.IsChildOf(panel) || CanStandPatch.IsModObject(t)) return true;
            GameObject player = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
            if (player != null && t.IsChildOf(player.transform)) return true;
            return hit.collider is CharacterController;
        }

        static void LogPull(Transform panel, RaycastHit hit)
        {
            Plugin.LoggerInstance.LogInfo("Menu placement: " + panel.name + " pulled in to " + hit.distance.ToString("0.00")
                + " m by " + hit.collider.name + (hit.transform != hit.collider.transform ? " (" + hit.transform.name + ")" : ""));
        }

        // The panel's middle on its face and its facing (world); false while no window is shown
        public bool ShownArea(out Vector3 centre, out Quaternion rotation)
        {
            centre = transform.TransformPoint(new Vector3(meshBounds.center.x, meshBounds.center.y, meshBounds.min.z));
            rotation = transform.rotation;
            return shown;
        }

        public void Recenter()
        {
            Transform head = Head();
            if (head == null) return;
            grabHand = -1;
            PlaceInFront(transform, head, DefaultDistance);
        }

        void Update()
        {
            bool uiOpen = Var.isCalibrated && VRUIInput.IsUIOpen() && panelCollider != null && !VRSettingsWindow.Welcoming;
            if (bar != null && bar.gameObject.activeSelf != uiOpen)
                bar.gameObject.SetActive(uiOpen);
            HideWeaponWhile((uiOpen || VRSettingsWindow.Blocking) && Var.VRCamera != null);
            if (uiOpen) Show();
            else Hide();
            if (!uiOpen)
            {
                grabHand = -1;
                return;
            }

            if (grabHand >= 0)
            {
                Transform hand = VRUIInput.Pointers[grabHand];
                if (hand == null || !VRControls.Grip((VRHand)grabHand))
                {
                    grabHand = -1;
                }
                else
                {
                    transform.position = hand.TransformPoint(grabLocalPosition);
                    transform.rotation = hand.rotation * grabLocalRotation;
                }
            }
            else
            {
                for (int h = 0; h < 2; h++)
                {
                    Transform hand = VRUIInput.Pointers[h];
                    if (hand == null || !VRControls.GripDown((VRHand)h) || !CanGrab((VRHand)h, hand)) continue;
                    grabHand = h;
                    grabLocalPosition = hand.InverseTransformPoint(transform.position);
                    grabLocalRotation = Quaternion.Inverse(hand.rotation) * transform.rotation;
                    VRControls.Haptic((VRHand)h, 0.03f, 0.6f);
                    break;
                }
            }
        }

        #region Size and crop

        void Show()
        {
            if (!shown)
            {
                shown = true;
                hiddenScale = transform.localScale;
            }
            SetPanelVisible(true);
            UseTransparentMaterial(true);
            ClearBlackBackground();
            Rect content;
            Rect crop = WindowCrop(out content);
            if (crop != appliedCrop || content != appliedContent || meshFilter == null || meshFilter.sharedMesh != displayQuad)
                ApplyCrop(crop, content);

            // Height fixed; width from the shown area's aspect in layout pixels
            float aspect = crop.height > 0 && Screen.height > 0
                ? crop.width * Screen.width / (crop.height * Screen.height) : 16f / 10f;
            Vector3 meshSize = meshBounds.size;
            // The panel scales with the rig (Var.worldScale), like the hands; Panel3D's block does too
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            float rig = Var.worldScale;
            transform.localScale = new Vector3(
                PanelHeight * aspect / Mathf.Max(meshSize.x, 1e-4f) * rig / parentScale.x,
                PanelHeight / Mathf.Max(meshSize.y, 1e-4f) * rig / parentScale.y,
                hiddenScale.z * rig / parentScale.z);
        }

        void Hide()
        {
            // Nothing needs to see the parked panel (the wrist HUD reads the texture itself). Only the
            // renderer goes: the UserInterfaceRenderTarget on this object keeps DFU drawing the texture.
            SetPanelVisible(false);
            if (!shown) return;
            shown = false;
            transform.localScale = hiddenScale;
            ApplyCrop(new Rect(0, 0, 1, 1), new Rect(0, 0, 1, 1));
            UseTransparentMaterial(false);
        }

        // Some windows paint the whole screen black behind a small dialog (the rest/wait window does it
        // on purpose). With a see-through panel that's just a black slab, so make it transparent.
        static void ClearBlackBackground()
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window == (object)ui.DaggerfallHUD || window.ParentPanel == null) return;
            if (window.ParentPanel.BackgroundColor == Color.black)
                window.ParentPanel.BackgroundColor = Color.clear;
        }

        // The top DFU window's native panel, in layout UV space (whole texture when there is none), and
        // the part of it the window draws in (see Content)
        static Rect WindowCrop(out Rect content)
        {
            content = new Rect(0, 0, 1, 1);
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null || Screen.width <= 0 || Screen.height <= 0)
                return new Rect(0, 0, 1, 1);
            DaggerfallBaseWindow window = ui.UserInterfaceManager.TopWindow as DaggerfallBaseWindow;
            if (window == null || window.NativePanel == null)
                return new Rect(0, 0, 1, 1);
            Rect r = window.NativePanel.Rectangle;
            if (r.width < 8f || r.height < 8f)
                return new Rect(0, 0, 1, 1);
            content = ContentOf(window.NativePanel, r);
            // Layout pixels are top-left based; UVs are bottom-up
            float x = Mathf.Clamp01(r.x / Screen.width);
            float w = Mathf.Clamp01(r.width / Screen.width);
            float h = Mathf.Clamp01(r.height / Screen.height);
            float y = Mathf.Clamp01(1f - (r.y + r.height) / Screen.height);
            return new Rect(x, y, Mathf.Min(w, 1f - x), Mathf.Min(h, 1f - y));
        }

        // A native panel with a background of its own is drawn in full. Otherwise only its children are
        // (the pause menu's box, the spellbook's page): their bounds, relative to the native panel.
        static Rect ContentOf(Panel native, Rect nativeRect)
        {
            Rect whole = new Rect(0, 0, 1, 1);
            if (native.BackgroundTexture != null || native.BackgroundColor.a > 0.01f)
                return whole;
            bool any = false;
            Rect r = default(Rect);
            foreach (BaseScreenComponent child in native.Components)
            {
                if (!child.Enabled) continue;
                Rect c = child.Rectangle;
                if (c.width < 1f || c.height < 1f) continue;
                r = any ? Rect.MinMaxRect(Mathf.Min(r.xMin, c.xMin), Mathf.Min(r.yMin, c.yMin), Mathf.Max(r.xMax, c.xMax), Mathf.Max(r.yMax, c.yMax)) : c;
                any = true;
            }
            if (!any) return whole;
            // Into the native panel, with a pixel of slack for borders
            float xMin = Mathf.Clamp01((r.xMin - 1f - nativeRect.xMin) / nativeRect.width);
            float xMax = Mathf.Clamp01((r.xMax + 1f - nativeRect.xMin) / nativeRect.width);
            // Layout y grows down; content v grows up
            float vMin = Mathf.Clamp01(1f - (r.yMax + 1f - nativeRect.yMin) / nativeRect.height);
            float vMax = Mathf.Clamp01(1f - (r.yMin - 1f - nativeRect.yMin) / nativeRect.height);
            if (xMax - xMin < 0.02f || vMax - vMin < 0.02f) return whole;
            return Rect.MinMaxRect(xMin, vMin, xMax, vMax);
        }

        // The content area in the panel's local space (x, y on the front face)
        Rect ContentLocal()
        {
            return Rect.MinMaxRect(
                Mathf.Lerp(meshBounds.min.x, meshBounds.max.x, Content.xMin), Mathf.Lerp(meshBounds.min.y, meshBounds.max.y, Content.yMin),
                Mathf.Lerp(meshBounds.min.x, meshBounds.max.x, Content.xMax), Mathf.Lerp(meshBounds.min.y, meshBounds.max.y, Content.yMax));
        }

        // While shown, the panel displays a single quad on the board's front face instead of the board:
        // the transparent material draws both sides, and the board's mirrored back face would show
        // through. The quad's UVs show only the crop area of the UI texture.
        // Each corner's position across the bounds (a, b) is the layout UV it shows uncropped (what
        // VRUIInput.HitToUV assumes), and the UI texture maps straight onto it. Don't copy the board's
        // UVs: they are flipped vertically, which its own shader undoes but the transparent one doesn't.
        Mesh boardMesh, displayQuad;

        void ApplyCrop(Rect crop, Rect content)
        {
            appliedCrop = crop;
            Crop = crop;
            appliedContent = content;
            Content = content;
            if (meshFilter == null) return;
            if (boardMesh == null)
            {
                boardMesh = meshFilter.sharedMesh;
                if (boardMesh == null) return;
            }

            bool whole = crop == new Rect(0, 0, 1, 1);
            if (whole && !shown)
            {
                meshFilter.sharedMesh = boardMesh;
                return;
            }
            if (displayQuad == null) displayQuad = BuildQuad();
            // The quad covers just the content part of the frame, showing that part of the texture
            Vector2[] ab = { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            Vector3[] vertices = new Vector3[4];
            Vector2[] uvs = new Vector2[4];
            float z = meshBounds.min.z;
            for (int i = 0; i < 4; i++)
            {
                float a = content.x + ab[i].x * content.width;
                float b = content.y + ab[i].y * content.height;
                vertices[i] = new Vector3(Mathf.Lerp(meshBounds.min.x, meshBounds.max.x, a), Mathf.Lerp(meshBounds.min.y, meshBounds.max.y, b), z);
                uvs[i] = new Vector2(crop.x + a * crop.width, crop.y + b * crop.height);
            }
            displayQuad.vertices = vertices;
            displayQuad.uv = uvs;
            displayQuad.RecalculateBounds();
            meshFilter.sharedMesh = displayQuad;
        }

        Mesh BuildQuad()
        {
            float z = meshBounds.min.z;
            Mesh quad = new Mesh { name = "DFUVR UI Quad" };
            quad.vertices = new[]
            {
                new Vector3(meshBounds.min.x, meshBounds.min.y, z),
                new Vector3(meshBounds.min.x, meshBounds.max.y, z),
                new Vector3(meshBounds.max.x, meshBounds.max.y, z),
                new Vector3(meshBounds.max.x, meshBounds.min.y, z),
            };
            // Front faces -Z, toward the viewer
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            quad.RecalculateNormals();
            quad.RecalculateBounds();
            return quad;
        }

        #endregion

        MeshRenderer panelRenderer;
        Material opaqueMaterial, transparentMaterial;

        void SetPanelVisible(bool visible)
        {
            if (panelRenderer == null) panelRenderer = GetComponent<MeshRenderer>();
            if (panelRenderer != null && panelRenderer.enabled != visible) panelRenderer.enabled = visible;
        }

        // Swaps between the panel's own (opaque) material and an alpha-blended copy showing the same
        // texture. The opaque one is what UITextureBinder keeps up to date.
        void UseTransparentMaterial(bool transparent)
        {
            if (panelRenderer == null) panelRenderer = GetComponent<MeshRenderer>();
            if (panelRenderer == null) return;
            if (transparent)
            {
                if (panelRenderer.sharedMaterial != transparentMaterial || transparentMaterial == null)
                {
                    opaqueMaterial = panelRenderer.sharedMaterial;
                    if (opaqueMaterial == null) return;
                    if (transparentMaterial == null)
                    {
                        // Writes depth where it isn't see-through (VRShaders.UIDepth), so the laser hides behind it
                        transparentMaterial = VRShaders.MenuMaterial("DFUVR UI Transparent", 3000);
                        if (transparentMaterial == null) return;
                        transparentMaterial.color = Color.white;
                    }
                    panelRenderer.sharedMaterial = transparentMaterial;
                }
                // The texture is recreated when the screen aspect changes; follow the opaque material
                if (opaqueMaterial != null && transparentMaterial.mainTexture != opaqueMaterial.mainTexture)
                    transparentMaterial.mainTexture = opaqueMaterial.mainTexture;
            }
            else if (opaqueMaterial != null && panelRenderer.sharedMaterial == transparentMaterial)
            {
                panelRenderer.sharedMaterial = opaqueMaterial;
            }
        }

        #region Keyboard

        // Where the stone keyboard (StoneKeyboard) goes: its top edge below the panel's bottom edge,
        // toward the player and tilted back like a desk keyboard. False while no menu is shown.
        public bool KeyboardPose(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!shown || meshFilter == null) return false;
            Rect area = ContentLocal();
            Vector3 bottom = transform.TransformPoint(new Vector3(area.center.x, area.yMin, meshBounds.min.z));
            // Toward the viewer is the panel's -Z
            position = bottom - (transform.up * KeyboardBelow + transform.forward * KeyboardToward) * Var.worldScale;
            rotation = transform.rotation * Quaternion.Euler(KeyboardTilt, 0f, 0f);
            return true;
        }

        #endregion

        // The drawn weapons are hidden while a menu is open, so they don't poke through the panel
        // or get in the way of the hands. Sheathed weapons (on the body) stay visible.
        GameObject hiddenWeapon, hiddenOffWeapon;

        void HideWeaponWhile(bool hide)
        {
            if (hide)
            {
                if (hiddenWeapon == null && InHand(Var.weaponObject))
                {
                    hiddenWeapon = Var.weaponObject;
                    hiddenWeapon.SetActive(false);
                }
                if (hiddenOffWeapon == null && InHand(Var.offHandWeaponObject))
                {
                    hiddenOffWeapon = Var.offHandWeaponObject;
                    hiddenOffWeapon.SetActive(false);
                }
            }
            else
            {
                // Only restore them if they're still the equipped ones (they may have been swapped in the inventory)
                if (hiddenWeapon != null && hiddenWeapon == Var.weaponObject)
                    hiddenWeapon.SetActive(true);
                if (hiddenOffWeapon != null && hiddenOffWeapon == Var.offHandWeaponObject)
                    hiddenOffWeapon.SetActive(true);
                hiddenWeapon = hiddenOffWeapon = null;
            }
        }

        static bool InHand(GameObject weapon)
        {
            return weapon != null && weapon.activeSelf && weapon.transform.parent != null &&
                (IsHand(weapon.transform.parent, Var.rightHand) || IsHand(weapon.transform.parent, Var.leftHand));
        }

        static bool IsHand(Transform t, GameObject hand)
        {
            return hand != null && t.IsChildOf(hand.transform);   // under the hand's anchor (HandContact)
        }

        // True when the tracked controller (the pointer's parent, not the fingertip or the laser) is
        // on one of the panel's edges: near its plane, and within the band around its border.
        bool CanGrab(VRHand hand, Transform pointer)
        {
            Vector3 point = pointer.parent != null ? pointer.parent.position : pointer.position;
            // Edges of what is shown (Content), not of the window's whole native panel
            Rect area = ContentLocal();
            Vector3 center = transform.TransformPoint(new Vector3(area.center.x, area.center.y, meshBounds.min.z));
            Vector3 offset = point - center;
            if (Mathf.Abs(Vector3.Dot(offset, transform.forward)) > GrabReach) return false;

            Vector3 scale = transform.lossyScale;
            float halfWidth = area.width * 0.5f * Mathf.Abs(scale.x);
            float halfHeight = area.height * 0.5f * Mathf.Abs(scale.y);
            float x = Mathf.Abs(Vector3.Dot(offset, transform.right));
            float y = Mathf.Abs(Vector3.Dot(offset, transform.up));
            bool withinOuter = x <= halfWidth + EdgeOutside && y <= halfHeight + EdgeOutside;
            bool inMiddle = x < halfWidth - EdgeInside && y < halfHeight - EdgeInside;
            return withinOuter && !inMiddle && !AimingAt(pointer, center, transform, halfWidth, halfHeight);
        }

        // The hand's laser hits the panel (centre, facing frame, half sizes in metres) further away than
        // a hand holding its edge could: it is pointing at the panel from near its edge, not holding it
        public static bool AimingAt(Transform pointer, Vector3 centre, Transform frame, float halfWidth, float halfHeight)
        {
            const float HoldingReach = 0.12f;
            Plane plane = new Plane(frame.forward, centre);
            Ray ray = new Ray(pointer.position, pointer.forward);
            float distance;
            if (!plane.Raycast(ray, out distance) || distance <= HoldingReach) return false;
            Vector3 offset = ray.GetPoint(distance) - centre;
            return Mathf.Abs(Vector3.Dot(offset, frame.right)) <= halfWidth && Mathf.Abs(Vector3.Dot(offset, frame.up)) <= halfHeight;
        }


        void LateUpdate()
        {
            if (bar == null || !bar.gameObject.activeSelf) return;
            // Just above the panel's top edge, same orientation. Not a child: the panel is scaled non-uniformly.
            Rect area = ContentLocal();
            Vector3 topCenter = transform.TransformPoint(new Vector3(area.center.x, area.yMax, meshBounds.min.z));
            bar.position = topCenter + transform.up * (BarHeight * BarScale * 0.5f + 0.01f);
            bar.rotation = transform.rotation;
        }

        void BuildBar()
        {
            Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            GameObject barObject = new GameObject("VRUIBar");
            UICamera.AddUI(barObject);
            Canvas canvas = barObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            barObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            RectTransform rect = (RectTransform)barObject.transform;
            rect.sizeDelta = new Vector2(BarWidth, BarHeight);
            rect.localScale = Vector3.one * BarScale;
            barObject.AddComponent<Image>().color = new Color(0.06f, 0.05f, 0.04f, 0.85f);

            Text label = NewText(rect, font, "Grip an edge to move the panel", 34);
            label.alignment = TextAnchor.MiddleLeft;
            Place(label.rectTransform, 20f, 0f, BarWidth - 260f, BarHeight);

            GameObject buttonObject = new GameObject("RecenterButton", typeof(RectTransform));
            buttonObject.transform.SetParent(rect, false);
            RectTransform buttonRect = (RectTransform)buttonObject.transform;
            Place(buttonRect, BarWidth - 230f, 8f, 220f, BarHeight - 16f);
            buttonObject.AddComponent<Image>().color = new Color(0.22f, 0.18f, 0.13f, 1f);
            Button button = buttonObject.AddComponent<Button>();
            button.onClick.AddListener(Recenter);
            Text buttonText = NewText(buttonRect, font, "Recenter", 34);
            buttonText.rectTransform.anchorMin = Vector2.zero;
            buttonText.rectTransform.anchorMax = Vector2.one;
            buttonText.rectTransform.offsetMin = buttonText.rectTransform.offsetMax = Vector2.zero;
            // SPC clicks uGUI buttons through colliders. A trigger, so the stand-up check ignores it.
            BoxCollider collider = buttonObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.center = new Vector3(110f, (BarHeight - 16f) * 0.5f, 0f);
            collider.size = new Vector3(220f, BarHeight - 16f, 10f);

            bar = barObject.transform;
            barObject.SetActive(false);
        }

        static Text NewText(RectTransform parent, Font font, string value, int size)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }

        // Bottom-left anchored rect in bar units (origin at the bar's bottom-left)
        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        void OnDestroy()
        {
            if (bar != null) Destroy(bar.gameObject);
            if (Instance == this) Instance = null;
        }
    }
}
