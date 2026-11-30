using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // A world-space uGUI panel of buttons that the dominant hand's laser points at (trigger clicks)
    // or its fingertip pokes. Base of the wrist quick menu (QuickMenu) and the VR settings window
    // (VRSettingsWindow).
    //
    // Hit testing is a ray-vs-plane test against the button rects, not physics colliders,
    // so arrows, the stand-up check and the weapon never interact with it.
    public abstract class WorldMenu : MonoBehaviour
    {
        // Laser or fingertip is over an open menu this frame (the trigger then belongs to the menu, not the bow)
        public static bool Hovering { get { Poll(); return hoveredMenu != null; } }
        public static Vector3 HitPoint { get { Poll(); return hitPoint; } }
        // True while the dominant fingertip, not the laser, is on a menu
        public static bool Poking { get { Poll(); return poking && hoveredMenu != null; } }
        public static bool AnyOpen
        {
            get
            {
                foreach (WorldMenu menu in all)
                    if (menu != null && menu.gameObject.activeSelf) return true;
                return false;
            }
        }

        protected static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.04f, 0.92f);
        protected static readonly Color ButtonColor = new Color(0.22f, 0.18f, 0.13f, 1f);
        protected static readonly Color HoverColor = new Color(0.55f, 0.42f, 0.2f, 1f);
        protected static readonly Color ActiveColor = new Color(0.25f, 0.4f, 0.22f, 1f);

        protected class Entry
        {
            public RectTransform rect;
            // Plain buttons: a coloured background. Picture tiles (AddTile): the picture, a yellow frame
            // while it's the active choice, and a dark shade while pressed in. Pointing at a tile doesn't
            // light it up: the laser's dot, or the poke ring, shows where it points.
            public Image background;
            public RawImage art;
            public GameObject frame, pressedShade;
            public float pressedUntil;
            public string tooltip;
            public Action onClick;
            public Func<bool> isActive;
            public bool keepOpen;
        }

        protected static readonly Color DaggerfallYellow = new Color32(243, 239, 44, 255);
        // How long a clicked button shows pressed in; a button that closes the menu acts after it
        const float PressedSeconds = 0.15f;
        Entry pendingClick;
        float pendingAt;
        // Where the fingertip touches the menu while poking (the laser has its own dot, SPC)
        RectTransform pokeRing;
        const float PokeRingSize = 0.012f;
        static Sprite ringSprite;

        static readonly List<WorldMenu> all = new List<WorldMenu>();

        protected readonly List<Entry> entries = new List<Entry>();
        protected RectTransform panel;
        protected Font font;

        static int lastPollFrame = -1;
        static WorldMenu hoveredMenu;
        static Entry hovered;
        static Vector3 hitPoint;
        static bool pokeClicked;
        static bool poking;
        static float lastPokeDepth = float.MaxValue;
        const float PokeReach = 0.06f;
        const float PokeBehind = 0.04f;
        const float LaserRange = 3f;

        // Canvas units: 1 unit = scale meters. Large units with a small scale keep text sharp.
        protected void BuildPanel(float scale, Vector2 pivot) { BuildPanel(scale, pivot, PanelColor); }

        protected void BuildPanel(float scale, Vector2 pivot, Color background)
        {
            all.Add(this);
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            panel = (RectTransform)transform;
            panel.localScale = Vector3.one * scale;
            panel.pivot = pivot;
            gameObject.AddComponent<Image>().color = background;

            GameObject ring = new GameObject("PokeRing", typeof(RectTransform));
            ring.transform.SetParent(panel, false);
            Image ringImage = ring.AddComponent<Image>();
            ringImage.sprite = RingSprite();
            ringImage.raycastTarget = false;
            pokeRing = (RectTransform)ring.transform;
            pokeRing.anchorMin = pokeRing.anchorMax = new Vector2(0.5f, 0.5f);
            pokeRing.pivot = new Vector2(0.5f, 0.5f);
            ring.SetActive(false);
        }

        protected virtual void OnDestroy()
        {
            all.Remove(this);
        }

        protected Text AddText(RectTransform parent, string value, int size, FontStyle style)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        // A child container covering the whole panel, so Layout coordinates are panel coordinates
        protected RectTransform AddPage(string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(panel, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        // Positions a rect in panel units, origin at the panel's bottom-left
        protected static void Layout(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        protected Text AddButton(RectTransform parent, string label, Action onClick, Func<bool> isActive = null, bool keepOpen = false, int fontSize = 36)
        {
            GameObject go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = ButtonColor;
            Text text = AddText((RectTransform)go.transform, label, fontSize, FontStyle.Normal);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            entries.Add(new Entry { rect = (RectTransform)go.transform, background = image, onClick = onClick, isActive = isActive, keepOpen = keepOpen });
            return text;
        }

        // A button made of a picture (Daggerfall's own art); position it with Layout
        protected Entry AddTile(RectTransform parent, string name, Texture texture, Rect uv, Action onClick, string tooltip = null, Func<bool> isActive = null, bool keepOpen = false)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            // Clips the picture while it's pressed in
            go.AddComponent<RectMask2D>();
            RawImage art = AddRawImage(rect, texture, Color.white);
            art.uvRect = uv;
            Stretch(art.rectTransform);
            GameObject shade = AddFill(rect, new Color(0f, 0f, 0f, 0.45f));
            GameObject frame = AddFrame(rect, DaggerfallYellow, 3f);
            shade.SetActive(false);
            frame.SetActive(false);
            Entry entry = new Entry { rect = rect, art = art, frame = frame, pressedShade = shade, tooltip = tooltip, onClick = onClick, isActive = isActive, keepOpen = keepOpen };
            entries.Add(entry);
            return entry;
        }

        protected static RawImage AddRawImage(RectTransform parent, Texture texture, Color color)
        {
            GameObject go = new GameObject("Picture", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RawImage image = go.AddComponent<RawImage>();
            image.texture = texture;
            // A missing picture shows as a plain grey stone colour
            image.color = texture != null ? color : new Color(0.25f, 0.24f, 0.23f, 1f);
            image.raycastTarget = false;
            return image;
        }

        protected static GameObject AddFill(RectTransform parent, Color color)
        {
            GameObject go = new GameObject("Fill", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            Stretch((RectTransform)go.transform);
            return go;
        }

        // A rectangle outline of the given thickness, just inside the parent's edges
        protected static GameObject AddFrame(RectTransform parent, Color color, float thickness)
        {
            GameObject go = new GameObject("Frame", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform root = (RectTransform)go.transform;
            Stretch(root);
            for (int i = 0; i < 4; i++)
            {
                GameObject side = new GameObject("Side", typeof(RectTransform));
                side.transform.SetParent(root, false);
                Image image = side.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                RectTransform r = (RectTransform)side.transform;
                // bottom, top, left, right
                r.anchorMin = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                r.anchorMax = new Vector2(i == 2 ? 0 : 1, i == 0 ? 0 : 1);
                r.pivot = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = new Vector2(i >= 2 ? thickness : 0, i < 2 ? thickness : 0);
            }
            return go;
        }

        protected static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // The entry pointed at in this menu, or null
        protected Entry HoveredEntry
        {
            get { Poll(); return hoveredMenu == this ? hovered : null; }
        }

        // Where the laser and fingertip count as on the menu (panel-local point); the whole panel by default
        protected virtual bool HitArea(Vector2 local)
        {
            return panel.rect.Contains(local);
        }

        // Lays out entries[first..] in a grid below the header, top to bottom; returns the height they take
        protected float LayoutGrid(int first, int columns, float top, float width, float buttonHeight, float gap)
        {
            float buttonWidth = (width - (columns + 1) * gap) / columns;
            int count = entries.Count - first;
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, column = i % columns;
                float y = top - (row + 1) * buttonHeight - row * gap;
                Layout(entries[first + i].rect, gap + column * (buttonWidth + gap), y, buttonWidth, buttonHeight);
            }
            int rows = (count + columns - 1) / columns;
            return rows * buttonHeight + Mathf.Max(0, rows - 1) * gap;
        }

        // An action that only runs on a second press within a few seconds (the first one says so)
        static string armed;
        static float armedUntil;
        protected static Action Confirmed(string what, Action action)
        {
            return () =>
            {
                if (armed == what && Time.unscaledTime < armedUntil)
                {
                    armed = null;
                    action();
                    return;
                }
                armed = what;
                armedUntil = Time.unscaledTime + 3f;
                VRToast.Show("Press again to " + what, 2.5f);
            };
        }

        // Queued DFU actions are injected next frame by VRGameplayActionsPatch
        protected static void SendAction(Actions action)
        {
            Var.actionList.Add(action);
        }

        // Shown or hidden; hiding forgets the hover so a reopened menu doesn't click straight away
        protected void SetShown(bool shown)
        {
            if (gameObject.activeSelf != shown)
                gameObject.SetActive(shown);
            if (!shown)
                pendingClick = null;
            if (!shown && hoveredMenu == this)
            {
                hoveredMenu = null;
                hovered = null;
            }
        }

        // Colours the buttons and runs the one that was clicked. Returns false when a click on a
        // button without keepOpen asks the menu to close.
        protected bool UpdateButtons()
        {
            Poll();
            Entry current = hoveredMenu == this ? hovered : null;
            float now = Time.unscaledTime;
            // Held down on a button (trigger, or the fingertip through the surface) shows it pressed too
            bool holding = current != null && (poking ? lastPokeDepth <= 0f : VRControls.TriggerHeld(VRControls.Dominant));
            foreach (Entry entry in entries)
            {
                bool active = entry.isActive != null && entry.isActive();
                if (entry.background != null)
                    entry.background.color = entry == current ? HoverColor : active ? ActiveColor : ButtonColor;
                if (entry.art != null)
                {
                    bool pressed = now < entry.pressedUntil || (holding && entry == current) || entry == pendingClick;
                    entry.frame.SetActive(active);
                    entry.pressedShade.SetActive(pressed);
                    // Pressed in: the picture drops and shifts, like Daggerfall's buttons
                    Rect r = entry.rect.rect;
                    entry.art.rectTransform.anchoredPosition = pressed ? new Vector2(r.width * 0.03f, -r.height * 0.1f) : Vector2.zero;
                }
            }

            UpdatePokeRing(holding);

            // A button that closes the menu acts once its press has shown
            if (pendingClick != null && now >= pendingAt)
            {
                Entry clicked = pendingClick;
                pendingClick = null;
                Run(clicked);
                return false;
            }

            if (pendingClick == null && current != null && (VRControls.TriggerDown(VRControls.Dominant) || pokeClicked))
            {
                VRControls.Haptic(VRControls.Dominant, 0.04f, 0.6f);
                current.pressedUntil = now + PressedSeconds;
                // A click is used once, even if the button opens another menu under the pointer
                pokeClicked = false;
                hovered = null;
                if (current.art != null && !current.keepOpen)
                {
                    pendingClick = current;
                    pendingAt = now + PressedSeconds;
                    return true;
                }
                Run(current);
                return current.keepOpen;
            }
            return true;
        }

        // A small yellow ring where the fingertip is on this menu, smaller while pushed in
        void UpdatePokeRing(bool pressed)
        {
            bool show = hoveredMenu == this && poking;
            if (pokeRing.gameObject.activeSelf != show)
                pokeRing.gameObject.SetActive(show);
            if (!show) return;
            pokeRing.SetAsLastSibling();
            Vector3 local = panel.InverseTransformPoint(hitPoint);
            pokeRing.anchoredPosition = new Vector2(local.x, local.y) - panel.rect.center;
            float size = PokeRingSize / Mathf.Max(1e-6f, panel.lossyScale.x) * (pressed ? 0.7f : 1f);
            pokeRing.sizeDelta = new Vector2(size, size);
        }

        // A yellow ring with a dark rim, so it shows on light and dark art
        static Sprite RingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int Size = 64;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.ARGB32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[Size * Size];
            Color32 yellow = DaggerfallYellow;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float r = new Vector2(x + 0.5f - Size / 2f, y + 0.5f - Size / 2f).magnitude / (Size / 2f);
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (r <= 1f && r >= 0.5f)
                        c = r > 0.62f && r < 0.88f ? yellow : new Color32(0, 0, 0, 170);
                    pixels[y * Size + x] = c;
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            ringSprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
            return ringSprite;
        }

        void Run(Entry entry)
        {
            try { entry.onClick(); }
            catch (Exception e) { Plugin.LoggerInstance.LogError(GetType().Name + ": " + e); }
        }

        // Frame-guarded so SPC (laser end) and the bow see the same result as the menus
        static void Poll()
        {
            if (lastPollFrame == Time.frameCount) return;
            lastPollFrame = Time.frameCount;

            WorldMenu previousMenu = hoveredMenu;
            Entry previous = hovered;
            hoveredMenu = null;
            hovered = null;
            pokeClicked = false;

            Transform pointer = VRUIInput.Pointers[(int)VRControls.Dominant];
            Vector3 tip = Vector3.zero;
            // Only a pointing hand (grip held) pokes
            bool haveTip = VRControls.Grip(VRControls.Dominant) && HandSkeleton.TryGetFingertip(VRControls.Dominant, out tip);

            // A fingertip near a menu wins over the laser; crossing its surface from the front clicks
            poking = false;
            if (haveTip)
            {
                foreach (WorldMenu menu in all)
                {
                    if (menu == null || !menu.gameObject.activeSelf) continue;
                    Vector3 front = -menu.transform.forward;
                    float depth = Vector3.Dot(tip - menu.transform.position, front);
                    Vector3 point = tip - front * depth;
                    if (depth > PokeReach || depth < -PokeBehind || !menu.Contains(point)) continue;
                    pokeClicked = lastPokeDepth > 0f && depth <= 0f;
                    lastPokeDepth = depth;
                    poking = true;
                    Hit(menu, point);
                    break;
                }
            }
            if (!poking)
            {
                lastPokeDepth = float.MaxValue;
                if (pointer != null)
                {
                    Ray ray = new Ray(pointer.position, pointer.forward);
                    float nearest = LaserRange;
                    WorldMenu nearestMenu = null;
                    Vector3 nearestPoint = Vector3.zero;
                    foreach (WorldMenu menu in all)
                    {
                        if (menu == null || !menu.gameObject.activeSelf) continue;
                        Plane plane = new Plane(menu.transform.forward, menu.transform.position);
                        float distance;
                        if (!plane.Raycast(ray, out distance) || distance > nearest) continue;
                        Vector3 point = ray.GetPoint(distance);
                        if (!menu.Contains(point)) continue;
                        nearest = distance;
                        nearestMenu = menu;
                        nearestPoint = point;
                    }
                    if (nearestMenu != null)
                        Hit(nearestMenu, nearestPoint);
                }
            }

            if (hovered != null && (hovered != previous || hoveredMenu != previousMenu))
                VRControls.Haptic(VRControls.Dominant, 0.015f, 0.25f);
        }

        bool Contains(Vector3 world)
        {
            return HitArea(panel.InverseTransformPoint(world));
        }

        static void Hit(WorldMenu menu, Vector3 point)
        {
            hoveredMenu = menu;
            hitPoint = point;
            foreach (Entry entry in menu.entries)
            {
                if (entry.rect.gameObject.activeInHierarchy && entry.rect.rect.Contains(entry.rect.InverseTransformPoint(point)))
                {
                    hovered = entry;
                    break;
                }
            }
        }
    }

    // Opens and closes the quick menu and the VR settings window, and keeps ticking them while
    // their own GameObjects are inactive (closed)
    public class WorldMenuDriver : MonoBehaviour
    {
        public static void Ensure()
        {
            if (FindObjectOfType<WorldMenuDriver>() != null) return;
            QuickMenu.Create();
            VRSettingsWindow.Create();
            GameObject go = new GameObject("WorldMenuDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<WorldMenuDriver>();
        }

        void Update()
        {
            QuickMenu quick = QuickMenu.Instance;
            VRSettingsWindow settings = VRSettingsWindow.Instance;
            if (quick == null || settings == null || Var.leftHand == null || Var.rightHand == null || Var.VRCamera == null)
                return;

            bool windowOpen = VRUIInput.IsUIOpen();
            bool settingsChord = VRControls.Down(VRAction.VRSettings);
            bool quickMenu = VRControls.Down(VRAction.QuickMenu);

            if (WeaponFit.Adjusting)
            {
                // B (Inventory) throws the changes away; Quick Menu or the settings chord keeps them.
                // Either way, back to the settings window it was started from.
                if (VRControls.Down(VRAction.Inventory))
                {
                    WeaponFit.CancelAdjust();
                    settings.Open();
                }
                else if (quickMenu || settingsChord)
                {
                    WeaponFit.StopAdjust();
                    settings.Open();
                }
            }
            else if (ControllerPatch.calibrating)
            {
                // B is handled by ControllerPatch
                if (quickMenu || settingsChord)
                    ControllerPatch.StopCalibration();
            }
            else if (!windowOpen)
            {
                if (settingsChord)
                {
                    quick.Close();
                    settings.Toggle();
                }
                else if (quickMenu)
                {
                    // Quick Menu closes the settings window rather than opening a second menu
                    if (settings.IsOpen) settings.Close();
                    else quick.Toggle();
                }
            }

            quick.Tick(windowOpen);
            settings.Tick(windowOpen);
        }
    }
}
