using DaggerfallWorkshop.Game;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // Lets the player move the DFU UI panel: grip while that hand's laser is on the panel, or while the
    // hand is close to it, and the panel follows the hand rigidly until the grip is released. A bar above
    // the panel says so and has a Recenter button that puts the panel back in front of the player.
    // Lives on the VRUI object.
    public class PanelGrab : MonoBehaviour
    {
        // Within this distance of the panel's surface a grip grabs it even without pointing at it
        const float NearGrab = 0.12f;
        const float DefaultDistance = 1.5f;

        Collider panelCollider;
        Bounds meshBounds;
        int grabHand = -1;
        Vector3 grabLocalPosition;
        Quaternion grabLocalRotation;

        Transform bar;
        // Canvas units: 1 unit = BarScale meters
        const float BarScale = 0.0005f;
        const float BarWidth = 700f;
        const float BarHeight = 80f;

        void Start()
        {
            panelCollider = GetComponent<Collider>();
            MeshFilter filter = GetComponent<MeshFilter>();
            meshBounds = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            BuildBar();
        }

        static Transform Head()
        {
            Camera head = Var.VRCamera != null ? Var.VRCamera : Camera.main;
            return head != null ? head.transform : null;
        }

        // Places the panel in front of the head, upright and facing it, and pulls it in front of
        // walls or furniture in between. Triggers and the mod's own objects don't count as obstacles.
        public static void PlaceInFront(Transform panel, Transform head, float distance)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
            forward.Normalize();

            float placeDistance = distance;
            int layerMask = ~LayerMask.GetMask("Automap");
            foreach (RaycastHit hit in Physics.RaycastAll(head.position, forward, distance, layerMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform == panel || CanStandPatch.IsModObject(hit.transform)) continue;
                placeDistance = Mathf.Min(placeDistance, Mathf.Max(0.3f, hit.distance - 0.1f));
            }

            panel.position = head.position + forward * placeDistance;
            panel.rotation = Quaternion.LookRotation(forward);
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
            bool uiOpen = Var.isCalibrated && VRUIInput.IsUIOpen() && panelCollider != null;
            if (bar != null && bar.gameObject.activeSelf != uiOpen)
                bar.gameObject.SetActive(uiOpen);
            HideWeaponWhile(uiOpen && Var.VRCamera != null);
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

        // The drawn weapon is hidden while a menu is open, so it doesn't poke through the panel
        // or get in the way of the hands. Sheathed weapons (on the body) stay visible.
        GameObject hiddenWeapon;

        void HideWeaponWhile(bool hide)
        {
            if (hide)
            {
                GameObject weapon = Var.weaponObject;
                if (hiddenWeapon == null && weapon != null && weapon.activeSelf && weapon.transform.parent != null &&
                    (IsHand(weapon.transform.parent, Var.rightHand) || IsHand(weapon.transform.parent, Var.leftHand)))
                {
                    hiddenWeapon = weapon;
                    weapon.SetActive(false);
                }
            }
            else if (hiddenWeapon != null)
            {
                // Only restore it if it is still the equipped one (it may have been swapped in the inventory)
                if (hiddenWeapon == Var.weaponObject)
                    hiddenWeapon.SetActive(true);
                hiddenWeapon = null;
            }
        }

        static bool IsHand(Transform t, GameObject hand)
        {
            return hand != null && t == hand.transform;
        }

        bool CanGrab(VRHand hand, Transform pointer)
        {
            RaycastHit hit;
            if (panelCollider.Raycast(new Ray(pointer.position, pointer.forward), out hit, 20f))
                return true;

            Vector3 point;
            if (!HandSkeleton.TryGetFingertip(hand, out point))
                point = pointer.position;
            Vector3 local = transform.InverseTransformPoint(point);
            Vector3 normal = -transform.forward;
            float depth = Vector3.Dot(point - transform.TransformPoint(meshBounds.center), normal);
            float marginX = meshBounds.size.x * 0.1f, marginY = meshBounds.size.y * 0.1f;
            return Mathf.Abs(depth) <= NearGrab &&
                   local.x >= meshBounds.min.x - marginX && local.x <= meshBounds.max.x + marginX &&
                   local.y >= meshBounds.min.y - marginY && local.y <= meshBounds.max.y + marginY;
        }

        void LateUpdate()
        {
            if (bar == null || !bar.gameObject.activeSelf) return;
            // Just above the panel's top edge, same orientation. Not a child: the panel is scaled non-uniformly.
            Vector3 topCenter = transform.TransformPoint(new Vector3(meshBounds.center.x, meshBounds.max.y, meshBounds.center.z));
            bar.position = topCenter + transform.up * (BarHeight * BarScale * 0.5f + 0.01f);
            bar.rotation = transform.rotation;
        }

        void BuildBar()
        {
            Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            GameObject barObject = new GameObject("VRUIBar");
            Canvas canvas = barObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            barObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            RectTransform rect = (RectTransform)barObject.transform;
            rect.sizeDelta = new Vector2(BarWidth, BarHeight);
            rect.localScale = Vector3.one * BarScale;
            barObject.AddComponent<Image>().color = new Color(0.06f, 0.05f, 0.04f, 0.85f);

            Text label = NewText(rect, font, "Grip the panel to move it", 34);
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
        }
    }
}
