using DaggerfallWorkshop.Game;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DFUVR
{
    // Shows DFU's mid-screen messages ("Interaction is now in Steal mode", "You can't rest now", ...)
    // as a small banner in front of the player. On a flat screen they appear in the middle of the view;
    // in VR the UI texture isn't in front of the player during play, so they were never seen.
    // The banner follows the view loosely (not glued to the head) and fades out after DFU's own delay.
    public class VRToast : MonoBehaviour
    {
        static VRToast instance;

        // Meters in front of the eyes, and below eye level
        const float Distance = 0.9f;
        const float Below = 0.18f;
        // How quickly it catches up with the view (per second)
        const float FollowSpeed = 4f;
        const float FadeTime = 0.4f;
        // Canvas units: 1 unit = Scale meters
        const float Scale = 0.0006f;

        CanvasGroup group;
        Text label;
        float hideTime;
        bool placed;

        public static void Show(string message, float duration)
        {
            if (string.IsNullOrEmpty(message) || Var.VRCamera == null) return;
            if (instance == null) instance = Create();
            instance.label.text = message;
            instance.hideTime = Time.unscaledTime + Mathf.Max(duration, 1f);
            instance.placed = false;
            instance.gameObject.SetActive(true);
        }

        static VRToast Create()
        {
            GameObject root = new GameObject("VRToast");
            UICamera.AddUI(root);
            DontDestroyOnLoad(root);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            root.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            root.transform.localScale = Vector3.one * Scale;
            VRToast toast = root.AddComponent<VRToast>();
            toast.group = root.AddComponent<CanvasGroup>();
            toast.group.interactable = false;
            toast.group.blocksRaycasts = false;

            // Drawn on top of the world, so walls close by don't hide it
            Material overlay = new Material(Shader.Find("UI/Default"));
            overlay.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            overlay.renderQueue = 4000;

            GameObject background = new GameObject("Background", typeof(RectTransform));
            background.transform.SetParent(root.transform, false);
            Image image = background.AddComponent<Image>();
            image.color = new Color(0.06f, 0.05f, 0.04f, 0.8f);
            image.material = overlay;
            HorizontalLayoutGroup layout = background.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 14, 14);
            layout.childAlignment = TextAnchor.MiddleCenter;
            ContentSizeFitter fitter = background.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject text = new GameObject("Text", typeof(RectTransform));
            text.transform.SetParent(background.transform, false);
            Text label = text.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            label.fontSize = 40;
            label.color = new Color(1f, 0.92f, 0.6f, 1f);
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.material = overlay;
            toast.label = label;

            root.SetActive(false);
            return toast;
        }

        void LateUpdate()
        {
            Camera head = Var.VRCamera;
            float remaining = hideTime - Time.unscaledTime;
            if (head == null || remaining <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }
            group.alpha = Mathf.Clamp01(remaining / FadeTime);

            Transform h = head.transform;
            Vector3 forward = Vector3.ProjectOnPlane(h.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(h.up, Vector3.up);
            forward.Normalize();
            Vector3 target = h.position + forward * Distance - Vector3.up * Below;

            if (!placed)
            {
                transform.position = target;
                placed = true;
            }
            else
            {
                // Eases after the view instead of being glued to the head
                transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-FollowSpeed * Time.unscaledDeltaTime));
            }
            transform.rotation = Quaternion.LookRotation(transform.position - h.position, Vector3.up);
        }
    }

    [HarmonyPatch(typeof(DaggerfallUI), nameof(DaggerfallUI.SetMidScreenText), new[] { typeof(string), typeof(float) })]
    public static class VRToastMidScreenTextPatch
    {
        [HarmonyPostfix]
        static void Postfix(string message, float delay)
        {
            VRToast.Show(message, delay);
        }
    }
}
