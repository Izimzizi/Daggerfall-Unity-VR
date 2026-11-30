using System;
using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;
using UnityEngine.UI;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // Wrist quick menu: floats above the off-hand wrist facing the player, opened with the
    // Quick Menu action (View on Steam Frame, hold Menu elsewhere). The dominant hand's laser
    // points at it and the trigger clicks. It also shows the calibration instructions.
    //
    // Hit testing is a ray-vs-plane test against the button rects, not physics colliders,
    // so arrows, the stand-up check and the weapon never interact with it.
    public class QuickMenu : MonoBehaviour
    {
        public static QuickMenu Instance { get; private set; }

        public static bool IsOpen { get { return Instance != null && Instance.open; } }
        // Laser is over the menu this frame (the trigger then belongs to the menu, not the bow)
        public static bool Hovering { get { Poll(); return hovering; } }
        public static Vector3 HitPoint { get { Poll(); return hitPoint; } }

        // Canvas units: 1 unit = Scale meters. Large units with a small scale keep text sharp.
        const float Scale = 0.0002f;
        const float Width = 760f;
        const float ButtonHeight = 76f;
        const float Gap = 12f;
        const float HeaderHeight = 80f;
        // Gap between the off hand and the bottom edge of the menu, in meters
        const float AboveWrist = 0.06f;

        static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.04f, 0.92f);
        static readonly Color ButtonColor = new Color(0.22f, 0.18f, 0.13f, 1f);
        static readonly Color HoverColor = new Color(0.55f, 0.42f, 0.2f, 1f);
        static readonly Color ActiveColor = new Color(0.25f, 0.4f, 0.22f, 1f);

        class Entry
        {
            public RectTransform rect;
            public Image background;
            public Action onClick;
            public Func<bool> isActive;
            public bool keepOpen;
        }

        readonly List<Entry> entries = new List<Entry>();
        RectTransform panel;
        GameObject buttonsRoot;
        GameObject calibrationRoot;
        GameObject debugRoot;
        Text titleText;
        Text calibrationStatus;
        Text materialLabel, handLabel, skinLabel;
        bool open;
        bool debugView;
        bool wasCalibrating;

        static int lastPollFrame = -1;
        static bool hovering;
        static Vector3 hitPoint;
        static Entry hovered;
        static bool pokeClicked;
        static bool poking;
        static float lastPokeDepth = float.MaxValue;
        const float PokeReach = 0.06f;
        const float PokeBehind = 0.04f;
        // True while the dominant fingertip, not the laser, is on the menu
        public static bool Poking { get { Poll(); return poking && hovering; } }

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("QuickMenu");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<QuickMenu>();
        }

        void Awake()
        {
            Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            panel = (RectTransform)transform;
            panel.localScale = Vector3.one * Scale;
            panel.pivot = new Vector2(0.5f, 0f);

            Image background = gameObject.AddComponent<Image>();
            background.color = PanelColor;

            titleText = AddText(panel, font, "Quick Menu", 44, FontStyle.Bold);

            buttonsRoot = new GameObject("Buttons", typeof(RectTransform));
            buttonsRoot.transform.SetParent(panel, false);
            Stretch((RectTransform)buttonsRoot.transform);

            AddButton(font, "Travel Map", () => SendAction(Actions.TravelMap));
            AddButton(font, "Automap", () => SendAction(Actions.AutoMap));
            AddButton(font, "Journal", () => SendAction(Actions.LogBook));
            AddButton(font, "Character", () => SendAction(Actions.CharacterSheet));
            AddButton(font, "Spellbook", () => SendAction(Actions.CastSpell));
            AddButton(font, "Use Magic Item", () => SendAction(Actions.UseMagicItem));
            AddButton(font, "Rest", () => SendAction(Actions.Rest));
            AddButton(font, "Transport", () => SendAction(Actions.Transport));
            AddModeButton(font, "Steal", PlayerActivateModes.Steal);
            AddModeButton(font, "Grab", PlayerActivateModes.Grab);
            AddModeButton(font, "Info", PlayerActivateModes.Info);
            AddModeButton(font, "Talk", PlayerActivateModes.Talk);
            AddButton(font, "Quick Save", () => SendAction(Actions.QuickSave));
            AddButton(font, "Quick Load", () => SendAction(Actions.QuickLoad));
            AddButton(font, "Calibrate", ControllerPatch.StartCalibration, keepOpen: true);
            AddButton(font, "Pause Menu", () => SendAction(Actions.Escape));
            AddButton(font, "Debug: Weapons", () => { debugView = true; }, keepOpen: true);

            int rows = (entries.Count + 1) / 2;
            float buttonsHeight = rows * ButtonHeight + (rows - 1) * Gap;
            float height = HeaderHeight + buttonsHeight + Gap * 2;
            panel.sizeDelta = new Vector2(Width, height);
            Layout(titleText.rectTransform, Gap, height - HeaderHeight, Width - 2 * Gap, HeaderHeight);

            float buttonWidth = (Width - 3 * Gap) / 2f;
            for (int i = 0; i < entries.Count; i++)
            {
                int row = i / 2, column = i % 2;
                float y = height - HeaderHeight - (row + 1) * ButtonHeight - row * Gap;
                Layout(entries[i].rect, Gap + column * (buttonWidth + Gap), y, buttonWidth, ButtonHeight);
            }

            calibrationRoot = new GameObject("Calibration", typeof(RectTransform));
            calibrationRoot.transform.SetParent(panel, false);
            Stretch((RectTransform)calibrationRoot.transform);
            RectTransform calibrationRect = (RectTransform)calibrationRoot.transform;

            // Bottom up: three full-width buttons, the status line, then the instructions
            int first = entries.Count;
            AddButton(font, "Save & Exit", ControllerPatch.StopCalibration, keepOpen: true, parent: calibrationRect);
            AddButton(font, "Reset Laser Tilt", () => { Var.laserPitchOffset = 0f; }, keepOpen: true, parent: calibrationRect);
            AddButton(font, "Auto Height (stand straight)", ControllerPatch.AutoHeight, keepOpen: true, parent: calibrationRect);
            for (int i = first; i < entries.Count; i++)
                Layout(entries[i].rect, Gap, Gap + (i - first) * (ButtonHeight + Gap), Width - 2 * Gap, ButtonHeight);
            float buttonsTop = Gap + 3 * (ButtonHeight + Gap);

            calibrationStatus = AddText(calibrationRect, font, "", 32, FontStyle.Italic);
            Layout(calibrationStatus.rectTransform, Gap * 2, buttonsTop, Width - 4 * Gap, 56f);

            Text help = AddText(calibrationRect, font,
                "Right stick up/down: fine-tune height\n" +
                "Right stick left/right: laser tilt\n" +
                "Hold your off hand where the sheath goes\n" +
                "B or Quick Menu: save and exit", 34, FontStyle.Normal);
            help.alignment = TextAnchor.UpperLeft;
            float helpBottom = buttonsTop + 56f + Gap;
            Layout(help.rectTransform, Gap * 2, helpBottom, Width - 4 * Gap, height - HeaderHeight - helpBottom);

            // Debug page: one button per weapon (gives and equips it in the chosen material), three columns
            debugRoot = new GameObject("Debug", typeof(RectTransform));
            debugRoot.transform.SetParent(panel, false);
            Stretch((RectTransform)debugRoot.transform);
            RectTransform debugRect = (RectTransform)debugRoot.transform;
            first = entries.Count;
            foreach (Weapons weapon in DebugWeapons.All)
            {
                Weapons w = weapon;
                AddButton(font, DebugWeapons.Label(w), () => DebugWeapons.Give(w), keepOpen: true, parent: debugRect, fontSize: 30);
            }
            AddButton(font, "Give Shield", DebugWeapons.GiveShield, keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Give Gauntlets", DebugWeapons.GiveGauntlets, keepOpen: true, parent: debugRect, fontSize: 30);
            skinLabel = AddButton(font, "", HandSkeleton.NextSkinPreview, keepOpen: true, parent: debugRect, fontSize: 26);
            materialLabel = AddButton(font, "", DebugWeapons.NextMaterial, keepOpen: true, parent: debugRect, fontSize: 30);
            handLabel = AddButton(font, "", DebugWeapons.ToggleHand, keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Remove Given", DebugWeapons.RemoveGiven, keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Export Pixel Art", DebugWeapons.ExportArt, keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Reload Pixel Art", DebugWeapons.ReloadArt, keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Adjust Fit", WeaponFit.StartAdjust, parent: debugRect, fontSize: 30);
            // Resetting undoes adjustments, so it needs a second press
            AddButton(font, "Reset Fit", Confirmed("reset the held weapons' fit", WeaponFit.Reset), keepOpen: true, parent: debugRect, fontSize: 30);
            AddButton(font, "Back", () => { debugView = false; }, keepOpen: true, parent: debugRect, fontSize: 30);
            const int DebugColumns = 3;
            int debugRows = (entries.Count - first + DebugColumns - 1) / DebugColumns;
            float debugButtonWidth = (Width - (DebugColumns + 1) * Gap) / DebugColumns;
            float debugButtonHeight = Mathf.Min(ButtonHeight, (height - HeaderHeight - Gap * 2 - (debugRows - 1) * Gap) / debugRows);
            for (int i = first; i < entries.Count; i++)
            {
                int index = i - first, row = index / DebugColumns, column = index % DebugColumns;
                float y = height - HeaderHeight - (row + 1) * debugButtonHeight - row * Gap;
                Layout(entries[i].rect, Gap + column * (debugButtonWidth + Gap), y, debugButtonWidth, debugButtonHeight);
            }

            SetVisible(false);
        }

        static Text AddText(RectTransform parent, Font font, string value, int size, FontStyle style)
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

        // Child containers cover the whole panel, so Layout coordinates are panel coordinates
        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Positions a rect in panel units, origin at the panel's bottom-left
        static void Layout(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        Text AddButton(Font font, string label, Action onClick, Func<bool> isActive = null, bool keepOpen = false, RectTransform parent = null, int fontSize = 36)
        {
            GameObject go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(parent != null ? parent : buttonsRoot.transform, false);
            Image image = go.AddComponent<Image>();
            image.color = ButtonColor;
            Text text = AddText((RectTransform)go.transform, font, label, fontSize, FontStyle.Normal);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            entries.Add(new Entry { rect = (RectTransform)go.transform, background = image, onClick = onClick, isActive = isActive, keepOpen = keepOpen });
            return text;
        }

        void AddModeButton(Font font, string label, PlayerActivateModes mode)
        {
            AddButton(font, label + " Mode",
                () => { if (GameManager.Instance.PlayerActivate != null) GameManager.Instance.PlayerActivate.ChangeInteractionMode(mode); },
                () => GameManager.Instance.PlayerActivate != null && GameManager.Instance.PlayerActivate.CurrentMode == mode,
                keepOpen: true);
        }

        // An action that only runs on a second press within a few seconds (the first one says so)
        static string armed;
        static float armedUntil;
        static Action Confirmed(string what, Action action)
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
        static void SendAction(Actions action)
        {
            Var.actionList.Add(action);
        }

        void SetVisible(bool visible)
        {
            open = visible;
            gameObject.SetActive(visible);
            hovered = null;
            // Reopening starts on the main page
            if (!visible)
                debugView = false;
        }

        // Called every frame by QuickMenuDriver (this object is inactive while closed)
        internal void Tick()
        {
            bool calibrating = ControllerPatch.calibrating;
            bool windowOpen = VRUIInput.IsUIOpen();

            // B (Inventory) while adjusting the weapon fit: throw the changes away, back to the debug page
            if (WeaponFit.Adjusting && VRControls.Down(VRAction.Inventory))
            {
                WeaponFit.CancelAdjust();
                SetVisible(true);
                debugView = true;
            }
            else if (VRControls.Down(VRAction.QuickMenu))
            {
                if (WeaponFit.Adjusting)
                {
                    // Done adjusting: back to the debug page it was started from
                    WeaponFit.StopAdjust();
                    SetVisible(true);
                    debugView = true;
                }
                else if (calibrating)
                    ControllerPatch.StopCalibration();
                else if (!windowOpen)
                    SetVisible(!open);
            }

            // Calibration ended (B or Quick Menu): close rather than fall back to the buttons
            if (wasCalibrating && !ControllerPatch.calibrating)
                SetVisible(false);
            wasCalibrating = ControllerPatch.calibrating;

            // Calibration shows its instructions here; a DFU window closes the menu
            bool show = (open || ControllerPatch.calibrating) && !windowOpen && Var.VRCamera != null;
            if (show != gameObject.activeSelf)
            {
                gameObject.SetActive(show);
                if (!show) open = false;
            }
            if (!show) return;

            bool calibrationView = ControllerPatch.calibrating;
            bool debugPage = debugView && !calibrationView;
            buttonsRoot.SetActive(!calibrationView && !debugPage);
            calibrationRoot.SetActive(calibrationView);
            debugRoot.SetActive(debugPage);
            titleText.text = calibrationView ? "Calibration" : debugPage ? "Debug: Weapons" : "Quick Menu";
            if (debugPage)
            {
                materialLabel.text = "Material: " + DebugWeapons.Material;
                skinLabel.text = HandSkeleton.SkinLabel;
                handLabel.text = DebugWeapons.OffHand ? "Into: Off Hand" : "Into: Both Hands";
            }
            if (calibrationView)
                calibrationStatus.text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Height offset {0:0.00} m    Laser tilt {1:0}°", Var.heightOffset, Var.laserPitchOffset);

            Place();

            Poll();
            foreach (Entry entry in entries)
            {
                bool active = entry.isActive != null && entry.isActive();
                entry.background.color = entry == hovered ? HoverColor : active ? ActiveColor : ButtonColor;
            }

            if (hovered != null && (VRControls.TriggerDown(VRControls.Dominant) || pokeClicked))
            {
                Entry clicked = hovered;
                VRControls.Haptic(VRControls.Dominant, 0.04f, 0.6f);
                try { clicked.onClick(); }
                catch (Exception e) { Plugin.LoggerInstance.LogError("Quick menu: " + e); }
                if (!clicked.keepOpen) SetVisible(false);
            }
        }

        void Place()
        {
            Transform hand = (VRControls.OffHand == VRHand.Left ? Var.leftHand : Var.rightHand).transform;
            Vector3 head = Var.VRCamera.transform.position;
            Vector3 position = hand.position + Vector3.up * AboveWrist;
            Vector3 toMenu = position - head;
            transform.position = position;
            // uGUI faces -Z, so the canvas looks away from the head
            transform.rotation = Quaternion.LookRotation(toMenu.sqrMagnitude > 1e-4f ? toMenu : Vector3.forward, Vector3.up);
        }

        // Frame-guarded so SPC (laser end) and the bow see the same result as the menu
        static void Poll()
        {
            if (lastPollFrame == Time.frameCount) return;
            lastPollFrame = Time.frameCount;

            Entry previous = hovered;
            hovering = false;
            hovered = null;
            pokeClicked = false;

            QuickMenu menu = Instance;
            Transform pointer = VRUIInput.Pointers[(int)VRControls.Dominant];
            if (menu == null || pointer == null || !menu.gameObject.activeSelf) return;

            // A fingertip near the menu wins over the laser; crossing its surface from the front clicks
            Vector3 point;
            Vector3 tip = Vector3.zero;
            Vector3 front = -menu.transform.forward;
            // Only a pointing hand (grip held) pokes
            float depth = VRControls.Grip(VRControls.Dominant) && HandSkeleton.TryGetFingertip(VRControls.Dominant, out tip)
                ? Vector3.Dot(tip - menu.transform.position, front) : float.MaxValue;
            if (depth <= PokeReach && depth >= -PokeBehind &&
                menu.panel.rect.Contains(menu.panel.InverseTransformPoint(tip - front * depth)))
            {
                point = tip - front * depth;
                pokeClicked = lastPokeDepth > 0f && depth <= 0f;
                lastPokeDepth = depth;
                poking = true;
            }
            else
            {
                lastPokeDepth = float.MaxValue;
                poking = false;
                Ray ray = new Ray(pointer.position, pointer.forward);
                Plane plane = new Plane(menu.transform.forward, menu.transform.position);
                float distance;
                if (!plane.Raycast(ray, out distance) || distance > 3f) return;
                point = ray.GetPoint(distance);
            }
            if (!menu.panel.rect.Contains(menu.panel.InverseTransformPoint(point))) return;

            hovering = true;
            hitPoint = point;
            {
                foreach (Entry entry in menu.entries)
                {
                    if (entry.rect.gameObject.activeInHierarchy && entry.rect.rect.Contains(entry.rect.InverseTransformPoint(point)))
                    {
                        hovered = entry;
                        break;
                    }
                }
            }
            if (hovered != null && hovered != previous)
                VRControls.Haptic(VRControls.Dominant, 0.015f, 0.25f);
        }
    }

    // Keeps ticking the menu while its own GameObject is inactive (closed)
    public class QuickMenuDriver : MonoBehaviour
    {
        public static void Ensure()
        {
            if (FindObjectOfType<QuickMenuDriver>() != null) return;
            QuickMenu.Create();
            GameObject go = new GameObject("QuickMenuDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<QuickMenuDriver>();
        }

        void Update()
        {
            if (QuickMenu.Instance != null && Var.leftHand != null && Var.rightHand != null)
                QuickMenu.Instance.Tick();
        }
    }
}
