using System.Globalization;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // VR settings window: floats in front of the player and holds everything about how VR looks and
    // feels (calibration, turning, running, weapon fit) plus the debug pages. Opened by
    // holding both thumbsticks in, or View + Menu, for half a second (VRAction.VRSettings), or from
    // the quick menu. It is parented to VRParent, so it moves with the player until it's closed.
    public class VRSettingsWindow : WorldMenu
    {
        public static VRSettingsWindow Instance { get; private set; }
        public bool IsOpen { get { return open; } }

        enum Page { Main, Calibration, Debug }

        const float Scale = 0.0005f;
        const float Width = 1100f;
        const float ButtonHeight = 80f;
        const float Gap = 14f;
        const float HeaderHeight = 90f;
        const float Distance = 0.7f;
        const float MinHeight = 700f;

        bool open;
        bool wasCalibrating;
        Page page;
        float height;
        Text title;
        RectTransform mainPage, calibrationPage, debugPage;
        Text turnLabel, runLabel, menus3DLabel;
        Text calibrationStatus;
        Text materialLabel, handLabel, skinLabel;

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("VRSettingsWindow");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<VRSettingsWindow>();
        }

        void Awake()
        {
            BuildPanel(Scale, new Vector2(0.5f, 0.5f));
            title = AddText(panel, "VR Settings", 48, FontStyle.Bold);
            BuildMain();
            BuildDebug();
            BuildCalibration();
            SetShown(false);
        }

        void BuildMain()
        {
            mainPage = AddPage("Main");
            int first = entries.Count;
            AddButton(mainPage, "Calibrate Height & Laser", ControllerPatch.StartCalibration, keepOpen: true);
            turnLabel = AddButton(mainPage, "", NextTurn, keepOpen: true);
            runLabel = AddButton(mainPage, "", ToggleRun, keepOpen: true);
            menus3DLabel = AddButton(mainPage, "", () => { Panel3D.On = !Panel3D.On; Var.SaveOptions(); }, keepOpen: true);
            AddButton(mainPage, "Adjust Weapon Fit", WeaponFit.StartAdjust);
            // Resetting undoes adjustments, so it needs a second press
            AddButton(mainPage, "Reset Weapon Fit", Confirmed("reset the held weapons' fit", WeaponFit.Reset), keepOpen: true);
            AddButton(mainPage, "Debug: Weapons", () => page = Page.Debug, keepOpen: true);
            AddButton(mainPage, "Close", () => { });

            Text hint = AddText(mainPage, "Open and close: hold both thumbsticks in (or View + Menu) for half a second", 28, FontStyle.Italic);

            // Tall enough for the calibration instructions; the other pages fit into it
            int rows = (entries.Count - first + 1) / 2;
            float buttons = rows * ButtonHeight + (rows - 1) * Gap;
            const float HintHeight = 50f;
            height = Mathf.Max(MinHeight, HeaderHeight + buttons + HintHeight + Gap * 3);
            panel.sizeDelta = new Vector2(Width, height);
            Layout(title.rectTransform, Gap, height - HeaderHeight, Width - 2 * Gap, HeaderHeight);
            LayoutGrid(first, 2, height - HeaderHeight, Width, ButtonHeight, Gap);
            Layout(hint.rectTransform, Gap, Gap, Width - 2 * Gap, HintHeight);
        }

        // One button per weapon (gives and equips it in the chosen material), four columns
        void BuildDebug()
        {
            debugPage = AddPage("Debug");
            int first = entries.Count;
            foreach (Weapons weapon in DebugWeapons.All)
            {
                Weapons w = weapon;
                AddButton(debugPage, DebugWeapons.Label(w), () => DebugWeapons.Give(w), keepOpen: true, fontSize: 30);
            }
            AddButton(debugPage, "Give Shield", DebugWeapons.GiveShield, keepOpen: true, fontSize: 30);
            AddButton(debugPage, "Give Gauntlets", DebugWeapons.GiveGauntlets, keepOpen: true, fontSize: 30);
            skinLabel = AddButton(debugPage, "", HandSkeleton.NextSkinPreview, keepOpen: true, fontSize: 26);
            materialLabel = AddButton(debugPage, "", DebugWeapons.NextMaterial, keepOpen: true, fontSize: 30);
            handLabel = AddButton(debugPage, "", DebugWeapons.ToggleHand, keepOpen: true, fontSize: 30);
            AddButton(debugPage, "Remove Given", DebugWeapons.RemoveGiven, keepOpen: true, fontSize: 30);
            AddButton(debugPage, "Export Pixel Art", DebugWeapons.ExportArt, keepOpen: true, fontSize: 30);
            AddButton(debugPage, "Reload Pixel Art", DebugWeapons.ReloadArt, keepOpen: true, fontSize: 30);
            AddButton(debugPage, "Back", () => page = Page.Main, keepOpen: true, fontSize: 30);

            const int Columns = 4;
            int rows = (entries.Count - first + Columns - 1) / Columns;
            float buttonHeight = Mathf.Min(ButtonHeight, (height - HeaderHeight - Gap * 2 - (rows - 1) * Gap) / rows);
            LayoutGrid(first, Columns, height - HeaderHeight, Width, buttonHeight, Gap);
        }

        void BuildCalibration()
        {
            calibrationPage = AddPage("Calibration");
            // Bottom up: three full-width buttons, the status line, then the instructions
            int first = entries.Count;
            AddButton(calibrationPage, "Save & Exit", ControllerPatch.StopCalibration, keepOpen: true);
            AddButton(calibrationPage, "Reset Laser Tilt", () => { Var.laserPitchOffset = 0f; }, keepOpen: true);
            AddButton(calibrationPage, "Auto Height (stand straight)", ControllerPatch.AutoHeight, keepOpen: true);
            for (int i = first; i < entries.Count; i++)
                Layout(entries[i].rect, Gap, Gap + (i - first) * (ButtonHeight + Gap), Width - 2 * Gap, ButtonHeight);
            float buttonsTop = Gap + 3 * (ButtonHeight + Gap);

            calibrationStatus = AddText(calibrationPage, "", 32, FontStyle.Italic);
            Layout(calibrationStatus.rectTransform, Gap * 2, buttonsTop, Width - 4 * Gap, 56f);

            Text help = AddText(calibrationPage,
                "Right stick up/down: fine-tune height\n" +
                "Right stick left/right: laser tilt\n" +
                "Hold your off hand where the sheath goes\n" +
                "B or Quick Menu: save and exit", 34, FontStyle.Normal);
            help.alignment = TextAnchor.UpperLeft;
            float helpBottom = buttonsTop + 56f + Gap;
            Layout(help.rectTransform, Gap * 2, helpBottom, Width - 4 * Gap, height - HeaderHeight - helpBottom);
        }

        static void NextTurn()
        {
            // Snap -> Smooth -> Off -> Snap
            if (Var.noTurn) { Var.noTurn = false; Var.smoothTurn = false; }
            else if (Var.smoothTurn) { Var.smoothTurn = false; Var.noTurn = true; }
            else Var.smoothTurn = true;
            Var.SaveOptions();
        }

        static void ToggleRun()
        {
            Var.toggleRun = !Var.toggleRun;
            if (GameManager.Instance != null && GameManager.Instance.SpeedChanger != null)
                GameManager.Instance.SpeedChanger.ToggleRun = Var.toggleRun;
            Var.SaveOptions();
        }

        public void Open()
        {
            page = Page.Main;
            if (!open)
            {
                open = true;
                Place();
            }
        }

        public void Close() { open = false; SetShown(false); Unparent(); }
        public void Toggle() { if (open) Close(); else Open(); }

        // Off the VR rig while closed: the rig is rebuilt when a game loads and would take the window with it
        void Unparent()
        {
            if (transform.parent == null) return;
            transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
        }

        // In front of the eyes, on VRParent so it stays with the player
        void Place()
        {
            if (Var.VRParent != null && transform.parent != Var.VRParent.transform)
                transform.SetParent(Var.VRParent.transform, true);
            PanelGrab.PlaceInFront(transform, Var.VRCamera.transform, Distance);
        }

        // Called every frame by WorldMenuDriver (this object is inactive while closed)
        internal void Tick(bool windowOpen)
        {
            bool calibrating = ControllerPatch.calibrating;
            // Calibration shows its instructions here, and comes back to the main page when it ends
            if (calibrating && !wasCalibrating)
            {
                if (!open) { open = true; Place(); }
            }
            else if (!calibrating && wasCalibrating)
                page = Page.Main;
            wasCalibrating = calibrating;

            // A DFU window closes the window (Adjust Weapon Fit closes it with its click: the adjuster
            // is destroyed at the end of the frame, so it still reads as adjusting when it reopens)
            if (windowOpen)
                open = false;
            SetShown(open);
            if (!open)
            {
                Unparent();
                return;
            }

            Page shown = calibrating ? Page.Calibration : page;
            mainPage.gameObject.SetActive(shown == Page.Main);
            debugPage.gameObject.SetActive(shown == Page.Debug);
            calibrationPage.gameObject.SetActive(shown == Page.Calibration);
            title.text = shown == Page.Calibration ? "Calibration" : shown == Page.Debug ? "Debug: Weapons" : "VR Settings";

            switch (shown)
            {
                case Page.Main:
                    turnLabel.text = "Turning: " + (Var.noTurn ? "Off" : Var.smoothTurn ? "Smooth" : "Snap");
                    runLabel.text = "Run: " + (Var.toggleRun ? "Toggle" : "Hold");
                    menus3DLabel.text = "3D Menus: " + (Panel3D.On ? "On" : "Off");
                    break;
                case Page.Debug:
                    materialLabel.text = "Material: " + DebugWeapons.Material;
                    skinLabel.text = HandSkeleton.SkinLabel;
                    handLabel.text = DebugWeapons.OffHand ? "Into: Off Hand" : "Into: Both Hands";
                    break;
                case Page.Calibration:
                    calibrationStatus.text = string.Format(CultureInfo.InvariantCulture,
                        "Height offset {0:0.00} m    Laser tilt {1:0}°", Var.heightOffset, Var.laserPitchOffset);
                    break;
            }

            if (!UpdateButtons())
                Close();
        }
    }
}
