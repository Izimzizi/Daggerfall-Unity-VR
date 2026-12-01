using System;
using System.Collections.Generic;
using System.Globalization;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // VR settings window: floats in front of the player and holds everything about how VR looks and
    // feels, plus the debug tools. Opened by holding both thumbsticks in, or View + Menu, for half a
    // second (VRAction.VRSettings), or from the quick menu. It is parented to VRParent, so it moves with
    // the player until it's closed, and gripping it by its edge carries it, like the game's panel.
    //
    // It's built like the keyboard: a block of plain stone (StoneBlock, in the colours of MAIN02I0.IMG) with
    // stone buttons labelled in the game's yellow pixel font (3D blocks with 3D menus on). Section tabs
    // run down the left; the open section's settings fill the right. A setting is one line in its
    // section (see BuildSections):
    //   Choice(section, "Name", () => current value's name, step => go one value forward (+1) or back (-1))
    //   Toggle(section, "Name", () => on, on => set it)
    //   Action(section, "Name", what it does)
    //   Group(section, "Heading")
    // A choice is its name and value as text, with Daggerfall's red scroll arrows (INVE07I0.IMG, turned
    // on their side) to step it; they save through Var.SaveOptions.
    // While calibrating, the content area shows the calibration instructions instead.
    public class VRSettingsWindow : WorldMenu
    {
        public static VRSettingsWindow Instance { get; private set; }
        public bool IsOpen { get { return open; } }

        // Panel units per Daggerfall pixel, and metres per unit: 1.2 mm per pixel, about 48 x 30 cm
        const float U = 4f;
        const float Scale = 0.0003f;
        const float Distance = 0.5f;
        const string StoneImg = "MAIN02I0.IMG";
        // The inventory's red scroll arrows: up and down in one picture, 9 x 152
        const string ArrowsImg = "INVE07I0.IMG";
        static readonly Rect UpArrow = new Rect(0, 0, 9, 16), DownArrow = new Rect(0, 136, 9, 16);
        const float ArrowWidth = 24f, ArrowHeight = 14f, ValueWidth = 90f;

        // Gripping the window by its edge carries it (the zone reaches EdgeInside in from the edge and
        // EdgeOutside beyond it, and GrabReach in front of or behind it, in metres)
        const float EdgeInside = 0.05f, EdgeOutside = 0.04f, GrabReach = 0.06f;
        public static bool Grabbing { get { return Instance != null && Instance.grabHand >= 0; } }
        // Open or being carried: grip then belongs to the window (no drawing, sheathing, body slots,
        // activating or climbing), like while a game window is open
        public static bool Blocking { get { return Instance != null && (Instance.open || Instance.grabHand >= 0); } }

        // Either fingertip presses its buttons
        protected override bool BothHands { get { return true; } }
        int grabHand = -1;
        Vector3 grabLocalPosition;
        Quaternion grabLocalRotation;

        // Layout in Daggerfall pixels, bottom-left origin
        const float Width = 400f, Height = 250f;
        const float Margin = 6f, Gap = 3f;
        const float TitleHeight = 18f, FooterHeight = 20f;
        const float TabWidth = 84f, RowHeight = 24f, GroupHeight = 14f;
        // Buttons in the content area are smaller than the section tabs, with wider gaps between them
        const float ButtonHeight = 18f, ButtonGap = 6f, MaxButtonWidth = 150f;
        const float ContentX = Margin + TabWidth + Margin;
        const float ContentWidth = Width - ContentX - Margin;
        const float ContentTop = Height - Margin - TitleHeight - Gap;
        const float ContentBottom = Margin + FooterHeight + Gap;
        // How thick the stone block is, in metres: with 3D menus, and without (just a back)
        const float SlabDepth = 0.01f, FlatDepth = 0.002f;
        // With 3D menus the surface is Surface3D's raised plate (WorldMenu.UpdateSurface); the text on it
        // is lifted half a millimetre in front of it (any closer and the depth buffer can't tell them
        // apart at an angle, and the text flickers)
        const float TextLift = 0.0005f;
        // The dark bevels drawn round flat stone buttons; in 3D the chamfer does that
        readonly List<GameObject> bevels = new List<GameObject>();
        // Label sizes: buttons, headings, the title
        const float TextScale = 1.5f, TitleScale = 2f;

        class Section
        {
            public string name;
            public RectTransform page;
            public int columns;
            public int column;
            public float y = ContentTop;
        }

        // A line of pixel text whose words can change (a choice's value)
        class PixelText
        {
            public RawImage face, shadow;
            public string text;
            public float maxWidth, maxHeight, maxScale;
        }

        class LiveLabel
        {
            public PixelText value;
            public Func<string> current;
        }

        bool open;
        bool wasCalibrating;
        Texture2D stone;
        Block3D slab;
        StoneBlock block;
        int stoneIndex;
        // Text that lies on the surface, lifted onto the plate
        readonly List<RectTransform> onSurface = new List<RectTransform>();
        readonly List<Section> sections = new List<Section>();
        readonly List<LiveLabel> choices = new List<LiveLabel>();
        Section shown, calibration;
        PixelText title, calibrationStatus;

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("VRSettingsWindow");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<VRSettingsWindow>();
        }

        void Awake()
        {
            BuildPanel(Scale, new Vector2(0.5f, 0.5f), Color.clear);
            panel.sizeDelta = new Vector2(Width * U, Height * U);
            stone = DFArt.Img(StoneImg);

            RectTransform frame = AddPage("Frame");
            // The face is the same continuous stone as the block's back, one stone pixel per Daggerfall pixel
            Texture2D face = DFArt.StoneSlab(StoneBlock.TextureWidth, StoneBlock.TextureHeight, StoneBlock.BackBrightness);
            slab = AddPicture<Block3D>(frame, face, Color.white);
            Stretch(slab.rectTransform);
            slab.uvRect = new Rect(0.5f - Width / 2f / StoneBlock.TextureWidth, 0.5f - Height / 2f / StoneBlock.TextureHeight,
                Width / StoneBlock.TextureWidth, Height / StoneBlock.TextureHeight);
            block = StoneBlock.Create(panel, U, Surface3D.Land / Scale);
            AddFrame(slab.rectTransform, new Color(0f, 0f, 0f, 0.6f), U * 1.5f);

            RectTransform titleArea = AddArea(frame, "Title", Margin, Height - Margin - TitleHeight, Width - 2 * Margin, TitleHeight);
            title = AddPixelText(titleArea, 0.5f, 0f, Width - 2 * Margin, TitleHeight, TitleScale);

            RectTransform hintArea = AddArea(frame, "Hint", Margin, Margin, Width - 2 * Margin - 70f, FooterHeight);
            Fixed(AddPixelText(hintArea, 0f, 2f, Width - 2 * Margin - 74f, FooterHeight - 4f, 1f),
                "Hold both thumbsticks in (or View + Menu) to open and close");
            Entry close = AddStoneTile(frame, "Close", () => { }, null, false);
            Place(close.rect, Width - Margin - 64f, Margin, 64f, FooterHeight);
            AddCentredLabel(close, "Close");

            BuildSections();
            BuildCalibration();
            shown = sections[0];
            SetShown(false);
        }

        // Every section and setting. A new setting is one line in the section it belongs to.
        void BuildSections()
        {
            Section movement = AddSection("Movement");
            Choice(movement, "Turning", () => Var.noTurn ? "Off" : Var.smoothTurn ? "Smooth" : "Snap", StepTurn);
            Choice(movement, "Run", () => Var.toggleRun ? "Toggle" : "Hold", step => ToggleRun());

            Section body = AddSection("Body");
            Action(body, "Calibrate Height & Laser", ControllerPatch.StartCalibration);

            Section display = AddSection("Display");
            Toggle(display, "3D Menus", () => Panel3D.On, on => Panel3D.On = on);
            Group(display, "Items in 3D menus");
            Toggle(display, "Drop Shadow", () => ItemVoxels.Shadow, on => ItemVoxels.Shadow = on);
            Toggle(display, "Shaded Sides", () => ItemVoxels.Shading, on => ItemVoxels.Shading = on);
            Toggle(display, "Sway When Pointed At", () => ItemVoxels.Sway, on => ItemVoxels.Sway = on);
            Group(display, "Daggerfall Unity");
            Toggle(display, "Startup Window", () => DaggerfallWorkshop.DaggerfallUnity.Settings.ShowOptionsAtStart, SetStartupWindow);

            // TEMPORARY: live sizes of the window's 3D surface, for testing (not saved)
            Section surface = AddSection("Surface");
            Group(surface, "3D surface test (not saved)");
            Millimetres(surface, "Plate Height", () => Surface3D.PlateHeight, v => Surface3D.PlateHeight = v, 0f, 0.02f, 0.0005f);
            Millimetres(surface, "Button Height", () => Surface3D.ButtonHeight, v => Surface3D.ButtonHeight = v, 0.0015f, 0.02f, 0.0005f);
            Millimetres(surface, "Well Chamfer", () => Surface3D.WellChamfer, v => Surface3D.WellChamfer = v, 0f, 0.004f, 0.00025f);
            Millimetres(surface, "Button Chamfer", () => Surface3D.ButtonChamfer, v => Surface3D.ButtonChamfer = v, 0f, 0.004f, 0.00025f);
            Millimetres(surface, "Edge Chamfer", () => Surface3D.EdgeChamfer, v => Surface3D.EdgeChamfer = v, 0f, 0.006f, 0.00025f);
            Millimetres(surface, "Slot Divider", () => Surface3D.SlotInset, v => Surface3D.SlotInset = v, 0f, 0.004f, 0.00025f);

            Section weapons = AddSection("Weapons");
            Action(weapons, "Adjust Weapon Fit", WeaponFit.StartAdjust, keepOpen: false);
            // Resetting undoes adjustments, so it needs a second press
            Action(weapons, "Reset Weapon Fit", Confirmed("reset the held weapons' fit", WeaponFit.Reset));

            // Gives and equips any weapon in the chosen material
            Section debug = AddSection("Debug", 4);
            foreach (Weapons weapon in DebugWeapons.All)
            {
                Weapons w = weapon;
                Action(debug, DebugWeapons.Label(w), () => DebugWeapons.Give(w));
            }
            Action(debug, "Give Shield", DebugWeapons.GiveShield);
            Action(debug, "Give Gauntlets", DebugWeapons.GiveGauntlets);
            Value(debug, () => HandSkeleton.SkinLabel, HandSkeleton.NextSkinPreview);
            Value(debug, () => "Material: " + DebugWeapons.Material, DebugWeapons.NextMaterial);
            Value(debug, () => DebugWeapons.OffHand ? "Into: Off Hand" : "Into: Both Hands", DebugWeapons.ToggleHand);
            Action(debug, "Remove Given", DebugWeapons.RemoveGiven);
            Action(debug, "Export Pixel Art", DebugWeapons.ExportArt);
            Action(debug, "Reload Pixel Art", DebugWeapons.ReloadArt);

            // The tabs, top down
            for (int i = 0; i < sections.Count; i++)
            {
                Section section = sections[i];
                Entry tab = AddStoneTile(panel, section.name, () => shown = section, () => shown == section && !ControllerPatch.calibrating, true);
                Place(tab.rect, Margin, ContentTop - (i + 1) * RowHeight - i * ButtonGap, TabWidth, RowHeight);
                AddCentredLabel(tab, section.name);
            }
        }

        // Shown in the content area while calibrating: the instructions, the current values, and buttons
        void BuildCalibration()
        {
            calibration = NewSection("Calibration", 1);
            string[] help =
            {
                "Right stick up/down: fine-tune height",
                "Right stick left/right: laser tilt",
                "Hold your off hand where the sheath goes",
                "B or Quick Menu: save and exit",
            };
            foreach (string line in help)
                Line(calibration, line);
            calibration.y -= Gap;
            calibrationStatus = Line(calibration, "");
            calibration.y = ContentBottom + 3 * (RowHeight + Gap);
            Action(calibration, "Auto Height (stand straight)", ControllerPatch.AutoHeight);
            Action(calibration, "Reset Laser Tilt", () => { Var.laserPitchOffset = 0f; });
            Action(calibration, "Save & Exit", ControllerPatch.StopCalibration);
        }

        static string OnOff(bool on) { return on ? "On" : "Off"; }

        #region Building blocks

        Section AddSection(string name, int columns = 1)
        {
            Section section = NewSection(name, columns);
            sections.Add(section);
            return section;
        }

        Section NewSection(string name, int columns)
        {
            Section section = new Section { name = name, columns = columns };
            section.page = AddPage(name);
            return section;
        }

        // The next free cell of a section's grid, in Daggerfall pixels
        Rect NextCell(Section section, float height)
        {
            float cellWidth = (ContentWidth - (section.columns - 1) * ButtonGap) / section.columns;
            Rect cell = new Rect(ContentX + section.column * (cellWidth + ButtonGap), section.y - height, cellWidth, height);
            section.column++;
            if (section.column >= section.columns)
            {
                section.column = 0;
                section.y -= height + ButtonGap;
            }
            return cell;
        }

        void NewRow(Section section)
        {
            if (section.column == 0) return;
            section.column = 0;
            section.y -= ButtonHeight + ButtonGap;
        }

        // A setting with values: its name, then the value between red arrows that step it back and forward
        void Choice(Section section, string name, Func<string> current, Action<int> step)
        {
            Rect cell = NextCell(section, RowHeight);
            float right = cell.xMax;
            float arrowY = cell.y + (cell.height - ArrowHeight) / 2f;
            AddArrow(section.page, ">", DownArrow, () => step(1), right - ArrowWidth, arrowY);
            float valueX = right - ArrowWidth - Gap - ValueWidth;
            AddArrow(section.page, "<", UpArrow, () => step(-1), valueX - Gap - ArrowWidth, arrowY);

            RectTransform valueArea = AddArea(section.page, name + " Value", valueX, cell.y, ValueWidth, cell.height);
            PixelText value = AddPixelText(valueArea, 0.5f, 0f, ValueWidth - 4f, RowHeight - 8f, TextScale);
            choices.Add(new LiveLabel { value = value, current = current });

            float nameWidth = valueX - Gap - ArrowWidth - Gap - cell.x;
            RectTransform nameArea = AddArea(section.page, name, cell.x, cell.y, nameWidth, cell.height);
            Fixed(AddPixelText(nameArea, 0f, 4f, nameWidth - 6f, RowHeight - 8f, TextScale), name);
        }

        // TEMPORARY: a length in metres shown in millimetres, stepped by the arrows between min and max
        void Millimetres(Section section, string name, Func<float> get, Action<float> set, float min, float max, float step)
        {
            Choice(section, name, () => (get() * 1000f).ToString("0.00", CultureInfo.InvariantCulture) + " mm",
                direction => set(Mathf.Clamp(get() + direction * step, min, max)));
        }

        // An On/Off choice; either arrow flips it
        void Toggle(Section section, string name, Func<bool> get, Action<bool> set)
        {
            Choice(section, name, () => OnOff(get()), step => { set(!get()); Var.SaveOptions(); });
        }

        // One of the red scroll arrows, turned on its side to point left (up) or right (down)
        void AddArrow(RectTransform parent, string name, Rect subrect, System.Action onClick, float x, float y)
        {
            Texture2D arrows = DFArt.Img(ArrowsImg);
            Entry entry = AddTile(parent, name, arrows, DFArt.UV(arrows, subrect), onClick, keepOpen: true);
            Place(entry.rect, x, y, ArrowWidth, ArrowHeight);
            entry.block.SolidSides = true;
            // The picture is upright (9 x 16); a quarter turn anticlockwise lays it across the tile
            RectTransform art = entry.art.rectTransform;
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = Vector2.zero;
            art.sizeDelta = new Vector2(ArrowHeight * U, ArrowWidth * U);
            art.localEulerAngles = new Vector3(0f, 0f, 90f);
        }

        // A button whose whole label changes (debug toggles)
        void Value(Section section, Func<string> current, System.Action next)
        {
            Entry entry = AddStoneTile(section.page, "Value", next, null, true);
            Rect cell = ButtonCell(section);
            Place(entry.rect, cell.x, cell.y, cell.width, cell.height);
            PixelText label = AddPixelText(entry.art.rectTransform, 0.5f, 0f, cell.width - 6f, ButtonHeight - 6f, TextScale);
            choices.Add(new LiveLabel { value = label, current = current });
        }

        // A button that does something
        void Action(Section section, string name, System.Action action, bool keepOpen = true)
        {
            Entry entry = AddStoneTile(section.page, name, action, null, keepOpen);
            Rect cell = ButtonCell(section);
            Place(entry.rect, cell.x, cell.y, cell.width, cell.height);
            AddCentredLabel(entry, name);
        }

        // A content button's place: its grid cell, no wider than MaxButtonWidth
        Rect ButtonCell(Section section)
        {
            Rect cell = NextCell(section, ButtonHeight);
            cell.width = Mathf.Min(cell.width, MaxButtonWidth);
            return cell;
        }

        // A heading over the settings below it
        void Group(Section section, string heading)
        {
            NewRow(section);
            RectTransform area = AddArea(section.page, heading, ContentX, section.y - GroupHeight, ContentWidth, GroupHeight);
            Fixed(AddPixelText(area, 0f, 2f, ContentWidth, GroupHeight - 2f, TextScale), heading);
            section.y -= GroupHeight + Gap;
        }

        // A line of text in the content area
        PixelText Line(Section section, string text)
        {
            NewRow(section);
            const float LineHeight = 16f;
            RectTransform area = AddArea(section.page, "Line", ContentX, section.y - LineHeight, ContentWidth, LineHeight);
            PixelText line = AddPixelText(area, 0f, 4f, ContentWidth - 8f, LineHeight - 2f, TextScale);
            if (text.Length > 0) Fixed(line, text);
            section.y -= LineHeight;
            return line;
        }

        Entry AddStoneTile(RectTransform parent, string name, System.Action onClick, Func<bool> isActive, bool keepOpen)
        {
            Entry entry = AddTile(parent, name, stone, DFArt.StonePatch(stone, stoneIndex++, 100f, RowHeight), onClick, isActive: isActive, keepOpen: keepOpen);
            entry.block.SolidSides = true;
            // A dark bevel round the stone, under the labels
            bevels.Add(AddFrame(entry.art.rectTransform, new Color(0f, 0f, 0f, 0.55f), U));
            return entry;
        }

        void AddCentredLabel(Entry entry, string text)
        {
            Rect r = entry.rect.rect;
            Fixed(AddPixelText(entry.art.rectTransform, 0.5f, 0f, r.width / U - 6f, r.height / U - 6f, TextScale), text);
        }

        RectTransform AddArea(RectTransform parent, string name, float x, float y, float width, float height)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform area = (RectTransform)go.transform;
            Place(area, x, y, width, height);
            onSurface.Add(area);
            return area;
        }

        // A rect in Daggerfall pixels (bottom-left origin) inside its parent
        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            Layout(rect, x * U, y * U, width * U, height * U);
        }

        // Pixel text against the left (anchor 0), centre (0.5) or right (1) of its parent, pad pixels in
        PixelText AddPixelText(RectTransform parent, float anchor, float pad, float maxWidth, float maxHeight, float maxScale)
        {
            PixelText text = new PixelText { maxWidth = maxWidth, maxHeight = maxHeight, maxScale = maxScale };
            text.shadow = AddRawImage(parent, null, new Color(0f, 0f, 0f, 0.8f));
            text.face = AddRawImage(parent, null, DaggerfallYellow);
            foreach (RawImage image in new[] { text.shadow, text.face })
            {
                RectTransform r = image.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(anchor, 0.5f);
                r.anchoredPosition = new Vector2(anchor == 0f ? pad * U : anchor == 1f ? -pad * U : 0f, 0f);
                image.enabled = false;
            }
            return text;
        }

        // Text that doesn't change; set again each frame until the font is there
        void Fixed(PixelText text, string value)
        {
            choices.Add(new LiveLabel { value = text, current = () => value });
            SetText(text, value);
        }

        static void SetText(PixelText text, string value)
        {
            if (value == text.text) return;
            Texture2D texture = DFArt.Text(value);
            // The font isn't there yet: try again next time
            if (texture == null) return;
            text.text = value;
            float scale = Mathf.Min(text.maxScale, text.maxWidth / texture.width, text.maxHeight / texture.height);
            Vector2 size = new Vector2(texture.width, texture.height) * scale * U;
            text.face.texture = texture;
            text.shadow.texture = texture;
            text.face.color = DaggerfallYellow;
            text.shadow.color = new Color(0f, 0f, 0f, 0.8f);
            text.face.rectTransform.sizeDelta = size;
            text.shadow.rectTransform.sizeDelta = size;
            Vector2 at = text.face.rectTransform.anchoredPosition;
            text.shadow.rectTransform.anchoredPosition = at + new Vector2(U * scale, -U * scale);
            text.face.enabled = text.shadow.enabled = value.Length > 0;
        }

        #endregion

        // Snap, Smooth, Off, in that order either way round
        static void StepTurn(int step)
        {
            int current = Var.noTurn ? 2 : Var.smoothTurn ? 1 : 0;
            int next = ((current + step) % 3 + 3) % 3;
            Var.smoothTurn = next == 1;
            Var.noTurn = next == 2;
            Var.SaveOptions();
        }

        // DFU's own startup window (the launcher with Mods and Options before the title menu) can be turned off
        // from inside it, which a VR player can't undo there. DFU saves it in its settings.ini, read on the next launch.
        static void SetStartupWindow(bool on)
        {
            DaggerfallWorkshop.DaggerfallUnity.Settings.ShowOptionsAtStart = on;
            DaggerfallWorkshop.DaggerfallUnity.Settings.SaveSettings();
            Plugin.LoggerInstance.LogInfo("DFU startup window " + (on ? "on" : "off") + " (from the next launch)");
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
            if (!open)
            {
                open = true;
                Place();
            }
        }

        public void Close() { open = false; grabHand = -1; SetShown(false); Unparent(); }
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

        // Gripping the window by its edge carries it until grip is let go; the middle stays free for
        // pointing (grip is also the pointing gesture)
        void UpdateGrab()
        {
            if (grabHand >= 0)
            {
                Transform hand = VRUIInput.Pointers[grabHand];
                if (hand == null || !VRControls.Grip((VRHand)grabHand))
                {
                    grabHand = -1;
                    return;
                }
                transform.position = hand.TransformPoint(grabLocalPosition);
                transform.rotation = hand.rotation * grabLocalRotation;
                return;
            }
            for (int h = 0; h < 2; h++)
            {
                Transform hand = VRUIInput.Pointers[h];
                if (hand == null || !VRControls.GripDown((VRHand)h) || !OnEdge(hand)) continue;
                if (PanelGrab.AimingAt(hand, panel.TransformPoint(panel.rect.center), transform,
                    panel.rect.width * 0.5f * Mathf.Abs(panel.lossyScale.x), panel.rect.height * 0.5f * Mathf.Abs(panel.lossyScale.y))) continue;
                grabHand = h;
                grabLocalPosition = hand.InverseTransformPoint(transform.position);
                grabLocalRotation = Quaternion.Inverse(hand.rotation) * transform.rotation;
                VRControls.Haptic((VRHand)h, 0.03f, 0.6f);
                return;
            }
        }

        // The controller (the pointer's parent) is in the grab zone round the window's edge
        bool OnEdge(Transform pointer)
        {
            Vector3 point = pointer.parent != null ? pointer.parent.position : pointer.position;
            Vector3 centre = panel.TransformPoint(panel.rect.center);
            Vector3 offset = point - centre;
            if (Mathf.Abs(Vector3.Dot(offset, transform.forward)) > GrabReach) return false;
            float halfWidth = panel.rect.width * 0.5f * Mathf.Abs(panel.lossyScale.x);
            float halfHeight = panel.rect.height * 0.5f * Mathf.Abs(panel.lossyScale.y);
            float x = Mathf.Abs(Vector3.Dot(offset, transform.right));
            float y = Mathf.Abs(Vector3.Dot(offset, transform.up));
            bool withinOuter = x <= halfWidth + EdgeOutside && y <= halfHeight + EdgeOutside;
            bool inMiddle = x < halfWidth - EdgeInside && y < halfHeight - EdgeInside;
            return withinOuter && !inMiddle;
        }

        // The stone block, and with 3D menus the raised plate with a well round each shown button; the
        // text is lifted onto the plate and the laser's dot onto its surface
        void UpdateBlock()
        {
            bool solid = Panel3D.On;
            float raise = UpdateSurface(block, SlabDepth, FlatDepth);
            foreach (GameObject bevel in bevels)
                if (bevel.activeSelf == solid) bevel.SetActive(!solid);
            float textZ = solid ? -raise - TextLift / Scale : 0f;
            foreach (RectTransform area in onSurface)
                SetZ(area, textZ);
        }

        // Called every frame by WorldMenuDriver (this object is inactive while closed)
        internal void Tick(bool windowOpen)
        {
            bool calibrating = ControllerPatch.calibrating;
            // Calibration shows its instructions here, and comes back to the Body section when it ends
            if (calibrating && !wasCalibrating)
            {
                if (!open) { open = true; Place(); }
            }
            else if (!calibrating && wasCalibrating)
                shown = sections.Find(s => s.name == "Body") ?? sections[0];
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

            UpdateGrab();

            Section current = calibrating ? calibration : shown;
            foreach (Section section in sections)
                section.page.gameObject.SetActive(section == current);
            calibration.page.gameObject.SetActive(current == calibration);
            SetText(title, calibrating ? "Calibration" : "VR Settings: " + current.name);
            UpdateBlock();

            foreach (LiveLabel choice in choices)
                SetText(choice.value, choice.current());
            if (calibrating)
                SetText(calibrationStatus, string.Format(CultureInfo.InvariantCulture,
                    "Height offset {0:0.00} m    Laser tilt {1:0}", Var.heightOffset, Var.laserPitchOffset));

            if (!UpdateButtons())
                Close();
        }
    }
}
