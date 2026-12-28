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
    //     (repeat: true for numbers, so holding an arrow keeps stepping; not for a few named values,
    //     which would flip back and forth)
    //   Toggle(section, "Name", () => on, on => set it)
    //   Action(section, "Name", what it does)
    //   Group(section, "Heading")
    //   AddTopic(section, "Name", "what's there"): a page of its own, opened by a button (the Debug section's)
    // A choice is its name and value as text, with Daggerfall's red scroll arrows (INVE07I0.IMG, turned
    // on their side) to step it; they save through Var.SaveOptions.
    // A page longer than the content area scrolls a row at a time, with a scroll bar like the inventory's
    // (INVE00I0.IMG's column, INVE07I0.IMG's red arrows): its arrows (hold to keep going) or the right
    // stick up and down while pointing at the window. Rows are what overlaps vertically (a choice's name,
    // value and arrows), so nothing is ever cut in half.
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

        // Gripping one of the window's sides carries it by that edge (PanelGrip)
        PanelGrip grip;
        bool Carried { get { return grip != null && grip.Held; } }
        // Open or being carried: grip then belongs to the window (no drawing, sheathing, body slots,
        // activating or climbing), like while a game window is open
        public static bool Blocking { get { return Instance != null && (Instance.open || Instance.Carried); } }
        // The first-start welcome is up (Settings.txt line 5): it opens by itself on the title menu and stays
        // over the game's windows, whose panel is put away meanwhile (PanelGrab, VRUIInput, SPC)
        public static bool Welcoming { get { return Var.fStartMenu && Instance != null && Instance.open; } }

        // Either fingertip presses its buttons
        protected override bool BothHands { get { return true; } }
        bool windowWasOpen;

        // Layout in Daggerfall pixels, bottom-left origin
        const float Width = 400f, Height = 250f;
        const float Margin = 6f, Gap = 3f;
        const float TitleHeight = 18f, FooterHeight = 20f;
        const float TabWidth = 84f, RowHeight = 24f, GroupHeight = 14f;
        // Buttons in the content area are smaller than the section tabs, with wider gaps between them
        const float ButtonHeight = 18f, ButtonGap = 6f, MaxButtonWidth = 150f;
        // The page's box: right of the tabs, under the title, over the footer, framed so it stands apart
        // from them; the page's settings and its scroll bar sit inside it, BoxPadding in from its frame
        const float BoxX = Margin + TabWidth + Margin, BoxRight = Width - Margin;
        const float BoxTop = Height - Margin - TitleHeight - Gap, BoxBottom = Margin + FooterHeight + Gap;
        const float BoxPadding = 5f;
        const float ContentX = BoxX + BoxPadding;
        // The scroll bar, at the right of the page's box (Daggerfall pixels): big enough to press easily
        const float BarWidth = 18f, BarGap = 5f;
        const float BarX = BoxRight - BoxPadding - BarWidth;
        // The arrows sit inside the track's edges (a ninth of its width each) and their wells (a Daggerfall
        // pixel): as tall as Daggerfall's 9 x 16 arrow pictures are for that width
        const float BarArrowInset = BarWidth / 9f + 1f;
        const float BarArrowHeight = (BarWidth - 2f * BarArrowInset) * 16f / 9f;
        // How far the track's well stops short of its ends (the arrows' wells, a Daggerfall pixel, and a wall as thick as the
        // track's edges), Daggerfall pixels: the thumb stays inside it
        const float TrackWellInset = 1f + BarWidth / 9f;
        const float ContentWidth = BarX - BarGap - ContentX;
        const float ContentTop = BoxTop - BoxPadding;
        const float ContentBottom = BoxBottom + BoxPadding;
        // How thick the stone block is, in metres: with 3D menus, and without (just a back)
        const float FlatDepth = 0.002f;
        // With 3D menus the surface is Surface3D's raised plate (WorldMenu.UpdateSurface); the text on it
        // is lifted half a millimetre in front of it (any closer and the depth buffer can't tell them
        // apart at an angle, and the text flickers)
        const float TextLift = 0.0005f;
        // Without 3D menus the flat text is lifted this far off the stone (on it, the depth buffer couldn't tell
        // them apart at an angle and the text vanished)
        const float FlatTextLift = 0.001f;
        // With 3D menus the letters stand this tall (as on the 3D game windows, Panel3D.TextHeight)
        const float TextHeight = 0.0012f;
        static bool voxelText;
        static Material voxelMaterial;
        // The dark bevels drawn round flat stone buttons; in 3D the chamfer does that
        readonly List<GameObject> bevels = new List<GameObject>();
        // Label sizes: buttons, headings, the title
        const float TextScale = 1.5f, TitleScale = 2f, TopicScale = 1.25f;

        class Section
        {
            public string name;
            // The section whose page lists this one, for a page without a tab of its own (AddTopic)
            public Section parent;
            public RectTransform page;
            public int columns;
            public int column;
            public float y = ContentTop;
            // Scrolling: the page's rows (FinishLayout), the first one shown, and the most it can scroll
            public readonly List<Row> rows = new List<Row>();
            public int scroll, maxScroll, applied = -1;
            // Every row, also those hidden by their condition (ShownWhen), and which conditions held at the last layout
            public readonly List<Row> allRows = new List<Row>();
            public int shownMask = -1;
        }

        class Row
        {
            // Where the row is with the hidden rows above it taken out (top, bottom) and as built (baseTop,
            // baseBottom); offset is how far it moved up
            public float top, bottom, baseTop, baseBottom, offset;
            // Shown only while this holds (ShownWhen); null: always
            public Func<bool> shown;
            public readonly List<RectTransform> items = new List<RectTransform>();
            public readonly List<Vector2> positions = new List<Vector2>();
        }

        // A line of pixel text whose words can change (a choice's value)
        class PixelText
        {
            public RawImage face, shadow;
            public string text;
            public float maxWidth, maxHeight, maxScale;
            // With 3D menus: the letters' sides as voxels standing on the surface, the flat (smoothed) picture their
            // top; the drop shadow stays flat on the surface, as in the game's art
            public MeshFilter voxels;
            // On a text area lifted onto the plate (AddArea), not on a button
            public bool onPlate;
        }
        readonly List<PixelText> pixelTexts = new List<PixelText>();

        class LiveLabel
        {
            public PixelText value;
            public Func<string> current;
        }

        bool open;
        Texture2D stone;
        Block3D slab;
        StoneBlock block;
        int stoneIndex;
        // Text that lies on the surface, lifted onto the plate
        readonly List<RectTransform> onSurface = new List<RectTransform>();
        // The sections with a tab, and every page
        readonly List<Section> sections = new List<Section>(), pages = new List<Section>();
        readonly List<LiveLabel> choices = new List<LiveLabel>();
        // Items shown only while a condition holds (ShownWhen), and the rows below move up while they're hidden
        readonly Dictionary<RectTransform, Func<bool>> conditions = new Dictionary<RectTransform, Func<bool>>();
        Section shown, player, welcome;
        readonly List<GameObject> tabs = new List<GameObject>();
        // Out of a topic's page to the list it's in: where the title starts, over the tabs
        GameObject back;
        PixelText title;
        // The scroll bar, always there like the inventory's: its arrows green while the page can scroll that
        // way (red otherwise), and the white thumb only while it can scroll
        // With 3D menus the track is a well in the plate (its housing, sunk to the face) and the thumb a
        // block standing Surface3D.ButtonHeight out of it, flush with the buttons
        RectTransform thumb, track;
        readonly List<Block3D> thumbPieces = new List<Block3D>();
        Block3D thumbArt;
        int thumbArtHeight;
        Entry scrollUp, scrollDown;
        Texture2D greenArrows, redArrows;
        float nextStickScroll;
        bool stickHeld;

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

            Entry backButton = AddStoneTile(frame, "Back", () => { if (shown.parent != null) shown = shown.parent; }, null, true);
            Place(backButton.rect, Margin, Height - Margin - TitleHeight, TabWidth, TitleHeight);
            AddCentredLabel(backButton, "Back");
            back = backButton.rect.gameObject;

            BuildScrollBar(frame);
            BuildSections();
            BuildWelcome();
            foreach (Section page in pages)
                FinishLayout(page);
            shown = sections[0];
            SetShown(false);
        }

        // Every section and setting. A new setting is one line in the section it belongs to.
        void BuildSections()
        {
            Section movement = AddSection("Movement");
            Choice(movement, "Turning", () => Var.noTurn ? "Off" : Var.smoothTurn ? "Smooth" : "Snap", StepTurn);
            Choice(movement, "Run", () => Var.toggleRun ? "Toggle" : "Hold", step => ToggleRun());

            // You: your size and height, main hand, laser and sheath. Everything takes effect and is saved
            // straight away.
            player = AddSection("Player");
            // Match World Scale: stand straight; you're scaled to the character's size, feet on its floor.
            // Auto Height: your eyes at the character's at your own size (world scale back to 1), seated or standing.
            player.columns = 2;
            Action(player, "Match World Scale", ControllerPatch.FitToCharacter);
            Action(player, "Auto Height", ControllerPatch.AutoHeightAndSave);
            player.columns = 1;
            NewRow(player);
            Choice(player, "World Scale", () => Var.worldScale.ToString("0.00", CultureInfo.InvariantCulture) + "x", ControllerPatch.StepWorldScale, repeat: true);
            Choice(player, "Floor", () => (Var.heightOffset * 100.0).ToString("+0;-0;0", CultureInfo.InvariantCulture) + " cm",
                ControllerPatch.StepHeight, repeat: true);
            Group(player, "Hands");
            Choice(player, "Main Hand", () => Var.leftHanded ? "Left" : "Right", step => Var.SetMainHand(!Var.leftHanded));
            // The menus' laser comes out when a trigger is pulled and goes again (MenuLaser), or is always there
            Choice(player, "Laser", () => MenuLaser.Name, step => { MenuLaser.Always = !MenuLaser.Always; Var.SaveOptions(); });
            Choice(player, "Laser Tilt", () => Var.laserPitchOffset.ToString("+0;-0;0", CultureInfo.InvariantCulture) + " deg",
                ControllerPatch.StepLaserTilt, repeat: true);
            // Steadies the menu laser's aim like SteamVR's (SPC.SmoothAim)
            Toggle(player, "Laser Smoothing", () => Var.laserSmoothing, on => Var.laserSmoothing = on);
            // Place Sheath closes the window: grip the sheath to move it, Quick Menu saves (SheathPlacer)
            player.columns = 2;
            Action(player, "Place Sheath", SheathPlacer.Begin, keepOpen: false);
            Action(player, "Reset Sheath", SheathPlacer.Reset);
            player.columns = 1;

            Section display = AddSection("Display");
            Toggle(display, "3D Menus", () => Panel3D.On, on => Panel3D.On = on);
            Group(display, "Items in 3D menus");
            Toggle(display, "Drop Shadow", () => ItemVoxels.Shadow, on => ItemVoxels.Shadow = on);
            Toggle(display, "Shaded Sides", () => ItemVoxels.Shading, on => ItemVoxels.Shading = on);
            Toggle(display, "Sway When Pointed At", () => ItemVoxels.Sway, on => ItemVoxels.Sway = on);
            Group(display, "Travel Map");
            Choice(display, "Map Dots", () => TravelMapVR.DotSizeName, TravelMapVR.StepDotSize);
            Group(display, "World");
            Toggle(display, "Sprites Face You", () => VRShaders.TreesFaceYou, VRShaders.SetTreesFaceYou);
            Group(display, "Daggerfall Unity");
            Toggle(display, "Startup Window", () => DaggerfallWorkshop.DaggerfallUnity.Settings.ShowOptionsAtStart, SetStartupWindow);

            // Anti-aliasing (Settings.txt lines 15 and 16)
            Section graphics = AddSection("Graphics");
            // Post-process AA first, so the rows that come and go with DLAA are below the one that switches it
            Choice(graphics, "Post-process AA", () => VRPostProcess.Name, VRPostProcess.Step);
            ShownWhen(graphics, () => VRPostProcess.DlaaChosen,
                () => Choice(graphics, "DLSS Preset", () => Dlss.PresetName, Dlss.StepPreset));
            Choice(graphics, "MSAA", () => Antialiasing.Name, Antialiasing.Step);
            // With MSAA alpha-to-coverage; under DLAA (no world MSAA) or TAA without MSAA, dithered (VRShaders)
            Choice(graphics, "Smooth Sprite Edges", () => VRShaders.Name, step => VRShaders.Toggle());
            Toggle(graphics, "Smooth Pixel Art", () => DFArt.SmoothOn, on => DFArt.SmoothOn = on);
            Toggle(graphics, "Mipmaps", () => DFArt.MipsOn, on => DFArt.MipsOn = on);
            Choice(graphics, "Render Path", () => Antialiasing.PathName, Antialiasing.StepPath);

            // The automap's console and globe (ConsolePose, Settings.txt line 19): everything changes live while the map is
            // open
            Section automap = AddSection("Automap");
            Group(automap, "Globe");
            Console(automap, "Map Angle", ConsolePose.Value.MapAngle, "deg", 5f);
            Console(automap, "Globe Angle", ConsolePose.Value.GlobeAngle, "deg", 2f);
            Console(automap, "Globe Height", ConsolePose.Value.GlobeHeight, "cm", 1f);
            Console(automap, "Globe Size", ConsolePose.Value.GlobeSize, "cm", 2f);
            Group(automap, "Console");
            Console(automap, "Console Tilt", ConsolePose.Value.RestTilt, "deg", 2f);
            Console(automap, "Below Eyes", ConsolePose.Value.Below, "cm", 2f);
            Console(automap, "Distance", ConsolePose.Value.Ahead, "cm", 2f);
            Action(automap, "Reset Automap", () =>
            {
                ConsolePose.Reset();
                Var.SaveOptions();
                AutomapConsole.Recenter();
            });

            // TEMPORARY: live sizes of the window's 3D surface, for testing (not saved)
            Section surface = AddSection("Surface");
            Group(surface, "3D surface test (not saved)");
            Millimetres(surface, "Plate Height", () => Surface3D.PlateHeight, v => Surface3D.PlateHeight = v, 0f, 0.02f, 0.0005f);
            Millimetres(surface, "Slab Depth", () => Surface3D.SlabDepth, v => Surface3D.SlabDepth = v, 0.002f, 0.03f, 0.0005f);
            Millimetres(surface, "Well Chamfer", () => Surface3D.WellChamfer, v => Surface3D.WellChamfer = v, 0f, 0.004f, 0.00025f);
            Millimetres(surface, "Button Chamfer", () => Surface3D.ButtonChamfer, v => Surface3D.ButtonChamfer = v, 0f, 0.004f, 0.00025f);
            Millimetres(surface, "Edge Chamfer", () => Surface3D.EdgeChamfer, v => Surface3D.EdgeChamfer = v, 0f, 0.006f, 0.00025f);
            Millimetres(surface, "Slot Divider", () => Surface3D.SlotInset, v => Surface3D.SlotInset = v, 0f, 0.004f, 0.00025f);

            Section weapons = AddSection("Weapons");
            Action(weapons, "Adjust Weapon Fit", WeaponFit.StartAdjust, keepOpen: false);
            // Resetting undoes adjustments, so it needs a second press
            Action(weapons, "Reset Weapon Fit", Confirmed("reset the held weapons' fit", WeaponFit.Reset));

            BuildDebug(AddSection("Debug"));

            // The tabs, top down, as tall as RowHeight but no taller than lets them all fit beside the page's box
            float tabGap = Gap;
            float tabHeight = Mathf.Min(RowHeight, (BoxTop - BoxBottom - (sections.Count - 1) * tabGap) / sections.Count);
            for (int i = 0; i < sections.Count; i++)
            {
                Section section = sections[i];
                Entry tab = AddStoneTile(panel, section.name, () => shown = section, () => shown == section || shown.parent == section, true);
                Place(tab.rect, Margin, BoxTop - (i + 1) * tabHeight - i * tabGap, TabWidth, tabHeight);
                AddCentredLabel(tab, section.name);
                tabs.Add(tab.rect.gameObject);
            }
        }

        // The debug tools, by topic: the tab lists them, each opens a page of its own with a Back button. Settings are Choices, as
        // everywhere (none of them saved, most of them temporary), buttons do something at once.
        void BuildDebug(Section debug)
        {
            // Each is equipped as it's given (the material and the hand are the weapons')
            Section gear = AddTopic(debug, "Gear", "Weapons, shields, gauntlets");
            Choice(gear, "Material", () => DebugWeapons.Material.ToString(), DebugWeapons.StepMaterial);
            Choice(gear, "Put Into", () => DebugWeapons.OffHand ? "Off Hand" : "Both Hands", step => DebugWeapons.ToggleHand());
            gear.columns = 3;
            foreach (Weapons weapon in DebugWeapons.All)
            {
                Weapons w = weapon;
                Action(gear, DebugWeapons.Label(w), () => DebugWeapons.Give(w));
            }
            Action(gear, "Next Shield", DebugWeapons.GiveShield);
            Action(gear, "Gauntlets", DebugWeapons.GiveGauntlets);
            Action(gear, "Remove Given", DebugWeapons.RemoveGear);

            Section magic = AddTopic(debug, "Magic", "Spells and the spell maker");
            magic.columns = 2;
            Action(magic, "Give Random Spell", DebugWeapons.GiveRandomSpell);
            Action(magic, "Open Spell Maker", DebugWeapons.OpenSpellMaker, keepOpen: false);
            Value(magic, () => DebugWeapons.InMagesGuild ? "Leave Mages Guild" : "Join Mages Guild", DebugWeapons.ToggleMagesGuild);
            Action(magic, "Remove Given", DebugWeapons.RemoveSpells);
            magic.columns = 1;
            Choice(magic, "Spells Cost 1 Point", () => OnOff(DebugWeapons.CheapSpells), step => DebugWeapons.ToggleCheapSpells());
            Choice(magic, "Spell Maker", () => Panel3D.SpellMakerLookName, Panel3D.StepSpellMakerLook);
            Choice(magic, "Altar Effects", () => SpellAltar.MotionName, SpellAltar.StepMotion);

            Section potions = AddTopic(debug, "Potions", "Recipes and ingredients");
            Choice(potions, "Potion Maker", () => Panel3D.PotionMakerLookName, Panel3D.StepPotionMakerLook);
            Choice(potions, "Potion's Name", () => PotionCauldron.NameEffectName, PotionCauldron.StepNameEffect);
            Choice(potions, "Name's Speed", () => PotionCauldron.NameSpeedName, PotionCauldron.StepNameSpeed, repeat: true);
            Choice(potions, "Book Nearer", () => PotionCauldron.BookNearerName, PotionCauldron.StepBookNearer, repeat: true);
            potions.columns = 2;
            Action(potions, "Give Recipe", DebugWeapons.GiveRecipe);
            Action(potions, "Give Ingredients", DebugWeapons.GiveIngredients);
            Action(potions, "Open Potion Maker", DebugWeapons.OpenPotionMaker, keepOpen: false);
            Action(potions, "Remove Given", DebugWeapons.RemovePotionItems);
            potions.columns = 1;
            Line(potions, "Ingredients: for your recipes, and others.");

            Section character = AddTopic(debug, "Character", "Gold and skin colour");
            Choice(character, "Skin", () => HandSkeleton.SkinLabel, HandSkeleton.StepSkinPreview);
            character.columns = 2;
            Action(character, "Give Gold", DebugWeapons.GiveGold);

            Section menus = AddTopic(debug, "3D Menus", "Glass, slots and icons");
            Choice(menus, "Glass", () => Panel3D.GlassStyleName, Panel3D.StepGlassStyle);
            Choice(menus, "Item Slots", () => Panel3D.SlotStyleName, step => Panel3D.ToggleSlotStyle());
            Choice(menus, "Spell Icons", () => Panel3D.IconsName, step => Panel3D.ToggleIcons());
            Choice(menus, "Icon Boost", () => Panel3D.IconBoostName, Panel3D.StepIconBoost);
            Choice(menus, "Panel Smoothing", () => OnOff(PanelGrip.Smoothing), step => PanelGrip.Smoothing = !PanelGrip.Smoothing);

            Section map = AddTopic(debug, "Map", "Globe or stone tablet");
            Choice(map, "Automap", () => AutomapVR.LookName, step => AutomapVR.ToggleLook());
            Choice(map, "Hologram", () => AutomapVR.StyleName, AutomapVR.StepStyle);

            Section drawing = AddTopic(debug, "Technical", "DLSS, shaders and pixel art");
            Choice(drawing, "DLSS Jitter", () => Dlss.JitterName, Dlss.StepJitter);
            Choice(drawing, "DLSS Motion", () => Dlss.MotionName, step => Dlss.ToggleMotion());
            drawing.columns = 2;
            Action(drawing, "Log Shaders", VRShaders.LogShaders);
            NewRow(drawing);
            Action(drawing, "Export Pixel Art", DebugWeapons.ExportArt);
            Action(drawing, "Reload Pixel Art", DebugWeapons.ReloadArt);
        }

        // The first-start welcome: the few choices that matter before playing, all live and saved straight away.
        // Done (or Close, or the settings hold) ends it; everything here is also in the sections.
        void BuildWelcome()
        {
            welcome = NewSection("Welcome", 1);
            // (it has to fit the page's box without scrolling: Done sits on its bottom line)
            Line(welcome, "Hold grip to point and press. Or pull a trigger for a laser.");
            Choice(welcome, "Main Hand", () => Var.leftHanded ? "Left" : "Right", step => Var.SetMainHand(!Var.leftHanded));
            Choice(welcome, "Turning", () => Var.noTurn ? "Off" : Var.smoothTurn ? "Smooth" : "Snap", StepTurn);
            Choice(welcome, "Run", () => Var.toggleRun ? "Toggle" : "Hold", step => ToggleRun());
            Line(welcome, "Standing: stand straight and press World Scale (your size).");
            Line(welcome, "Seated: press Auto Height. More: floor, laser, sheath.");
            welcome.columns = 3;
            Action(welcome, "World Scale", ControllerPatch.FitToCharacter);
            Action(welcome, "Auto Height", ControllerPatch.AutoHeightAndSave);
            // Ends the welcome and opens the Player page
            Action(welcome, "More", () => { FinishWelcome(); shown = player; });
            welcome.columns = 1;
            NewRow(welcome);
            MoveDown(welcome, ContentBottom + ButtonHeight);
            Action(welcome, "Done", FinishWelcome, keepOpen: false);
        }

        // Ends the first-start welcome: saved as shown, and the game's title menu comes back in front
        void FinishWelcome()
        {
            if (!Var.fStartMenu) return;
            Var.fStartMenu = false;
            Var.SaveOptions();
            shown = sections[0];
            if (PanelGrab.Instance != null) PanelGrab.Instance.Recenter();
            Plugin.LoggerInstance.LogInfo("First-start welcome done");
        }


        static string OnOff(bool on) { return on ? "On" : "Off"; }

        #region Scrolling

        // The scroll bar at the right of the page's box, like the inventory's: the stone column between
        // its arrows (green INVE06I0.IMG where it can scroll, red INVE07I0.IMG where it can't), and a solid
        // white scroll thumb (ThumbPicture) showing where the page is
        void BuildScrollBar(RectTransform frame)
        {
            // The page's box: a dark frame round it
            RectTransform box = AddArea(frame, "Page Box", BoxX, BoxBottom, BoxRight - BoxX, BoxTop - BoxBottom);
            AddFrame(box, new Color(0f, 0f, 0f, 0.6f), U * 1.5f);

            Texture2D inventory = DFArt.Img("INVE00I0.IMG");
            float trackBottom = ContentBottom + BarArrowHeight, trackTop = ContentTop - BarArrowHeight;
            track = AddArea(frame, "Scroll Track", BarX, trackBottom, BarWidth, trackTop - trackBottom);
            onSurface.Remove(track);
            RawImage column = AddRawImage(track, inventory, Color.white);
            Stretch(column.rectTransform);
            // The column between the inventory list's arrows (163, 64), 9 x 120
            column.uvRect = DFArt.UV(inventory, new Rect(163, 64, 9, 120));
            // Its bevelled edges (the picture's outer pixel columns) stay up on the plate, as round the
            // inventory's slots and scroll bar; the well is cut inside them (AddWells)
            // (they run the whole height, past the arrows, which sit between them in wells of their own)
            float rim = BarWidth / 9f;
            RectTransform left = AddArea(frame, "Scroll Track Left", BarX, ContentBottom, rim, ContentTop - ContentBottom);
            RawImage leftEdge = AddRawImage(left, inventory, Color.white);
            Stretch(leftEdge.rectTransform);
            leftEdge.uvRect = DFArt.UV(inventory, new Rect(163, 64, 1, 120));
            RectTransform right = AddArea(frame, "Scroll Track Right", BarX + BarWidth - rim, ContentBottom, rim, ContentTop - ContentBottom);
            RawImage rightEdge = AddRawImage(right, inventory, Color.white);
            Stretch(rightEdge.rectTransform);
            rightEdge.uvRect = DFArt.UV(inventory, new Rect(171, 64, 1, 120));

            thumb = AddArea(frame, "Scroll Thumb", BarX + 2f, trackBottom + TrackWellInset, BarWidth - 4f, 20f);
            onSurface.Remove(thumb);
            // A solid white bar with a bevel, like DFU's thumb as the inventory shows it: one block (pieces
            // would show their inner sides through each other), its picture redrawn for its height (ApplyScroll)
            thumbArt = AddPicture<Block3D>(thumb, null, Color.white);
            Stretch(thumbArt.rectTransform);
            thumbPieces.Add(thumbArt);

            greenArrows = DFArt.Img("INVE06I0.IMG");
            redArrows = DFArt.Img(ArrowsImg);
            Entry up = AddTile(frame, "Scroll Up", redArrows, DFArt.UV(redArrows, UpArrow), () => ScrollBy(-1), keepOpen: true);
            // Inside the track's channel, between its edges, their wells too
            float inset = BarArrowInset;
            Place(up.rect, BarX + inset, ContentTop - BarArrowHeight, BarWidth - 2f * inset, BarArrowHeight);
            Entry down = AddTile(frame, "Scroll Down", redArrows, DFArt.UV(redArrows, DownArrow), () => ScrollBy(1), keepOpen: true);
            Place(down.rect, BarX + inset, ContentBottom, BarWidth - 2f * inset, BarArrowHeight);
            foreach (Entry arrow in new[] { up, down })
            {
                arrow.repeat = true;
                arrow.block.SolidSides = true;
            }
            scrollUp = up;
            scrollDown = down;
        }

        // The scroll thumb's picture, solid, ThumbPixels wide and height tall: a light face, its left and top
        // edges lighter and its right and bottom edges darker
        const int ThumbPixels = 7;

        static Texture2D ThumbPicture(int height)
        {
            Color face = new Color(0.82f, 0.82f, 0.8f, 1f), light = new Color(0.97f, 0.97f, 0.95f, 1f), dark = new Color(0.52f, 0.52f, 0.5f, 1f);
            Texture2D picture = new Texture2D(ThumbPixels, height, TextureFormat.RGBA32, DFArt.Mipmapped)
            {
                name = "Scroll Thumb", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < ThumbPixels; x++)
                {
                    // Rows count from the bottom
                    Color c = face;
                    if (x == 0 || y == height - 1) c = light;
                    if (x == ThumbPixels - 1 || (y == 0 && x > 0)) c = dark;
                    picture.SetPixel(x, y, c);
                }
            picture.Apply(DFArt.Mipmapped, true);
            DFArt.Register(picture);
            return picture;
        }

        static void Anchor(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        // Green (INVE06I0.IMG) while it can scroll that way, red (INVE07I0.IMG) when it can't, as in the inventory
        void SetArrow(Entry arrow, bool canScroll)
        {
            Texture texture = canScroll ? greenArrows : redArrows;
            if (arrow.art.texture != texture) arrow.art.texture = texture;
        }

        // Builds rows (build) that show only while shown holds; the rows below move up while they're hidden
        void ShownWhen(Section section, Func<bool> shown, System.Action build)
        {
            int before = section.page.childCount;
            build();
            for (int i = before; i < section.page.childCount; i++)
                conditions[(RectTransform)section.page.GetChild(i)] = shown;
        }

        // Splits a built page into rows (what overlaps vertically) and works out how far it can scroll
        void FinishLayout(Section section)
        {
            List<RectTransform> items = new List<RectTransform>();
            foreach (Transform child in section.page)
                items.Add((RectTransform)child);
            items.Sort((a, b) => Top(b).CompareTo(Top(a)));
            Row row = null;
            foreach (RectTransform item in items)
            {
                float top = Top(item), bottom = item.anchoredPosition.y / U;
                if (row == null || top <= row.baseBottom + 0.01f)
                {
                    row = new Row { baseTop = top, baseBottom = bottom };
                    section.allRows.Add(row);
                }
                row.baseBottom = Mathf.Min(row.baseBottom, bottom);
                row.items.Add(item);
                row.positions.Add(item.anchoredPosition);
                Func<bool> shown;
                if (conditions.TryGetValue(item, out shown)) row.shown = shown;
            }
            Relayout(section, ShownMask(section));
        }

        // Which of the page's conditional rows are shown, one bit each
        static int ShownMask(Section section)
        {
            int mask = 0, bit = 0;
            foreach (Row row in section.allRows)
                if (row.shown != null)
                {
                    if (row.shown()) mask |= 1 << bit;
                    bit++;
                }
            return mask;
        }

        // Takes the hidden rows out (the rows below move up into their room) and works out how far the page can scroll
        void Relayout(Section section, int mask)
        {
            section.shownMask = mask;
            section.rows.Clear();
            float lift = 0f;
            for (int i = 0; i < section.allRows.Count; i++)
            {
                Row row = section.allRows[i];
                if (row.shown != null && !row.shown())
                {
                    float room = i + 1 < section.allRows.Count ? row.baseTop - section.allRows[i + 1].baseTop : row.baseTop - row.baseBottom;
                    lift += room;
                    foreach (RectTransform item in row.items)
                        if (item.gameObject.activeSelf) item.gameObject.SetActive(false);
                    continue;
                }
                row.offset = lift;
                row.top = row.baseTop + lift;
                row.bottom = row.baseBottom + lift;
                section.rows.Add(row);
            }
            section.applied = -1;
            section.maxScroll = 0;
            if (section.rows.Count == 0) return;
            float lowest = section.rows[section.rows.Count - 1].bottom;
            while (section.maxScroll < section.rows.Count - 1 && lowest + Shift(section, section.maxScroll) < ContentBottom - 0.01f)
                section.maxScroll++;
        }

        static float Top(RectTransform item) { return (item.anchoredPosition.y + item.sizeDelta.y) / U; }

        // How far up the page moves to show row k first
        static float Shift(Section section, int k) { return section.rows[0].top - section.rows[k].top; }

        void ScrollBy(int rows)
        {
            Section current = Var.fStartMenu ? welcome : shown;
            if (current == null) return;
            current.scroll = Mathf.Clamp(current.scroll + rows, 0, current.maxScroll);
        }

        // The right stick up and down scrolls while pointing at the window (Menu Scroll while a game window
        // is open, as on the title menu); held, it keeps going
        void ScrollWithStick(Section section)
        {
            float y = VRControls.Turn.y;
            if (Mathf.Abs(y) < 0.1f) y = VRControls.MenuScroll.y;
            if (!Hovered || section.maxScroll == 0 || Mathf.Abs(y) < 0.6f)
            {
                stickHeld = false;
                return;
            }
            float now = Time.unscaledTime;
            if (stickHeld && now < nextStickScroll) return;
            nextStickScroll = now + (stickHeld ? 0.15f : 0.4f);
            stickHeld = true;
            ScrollBy(y > 0f ? -1 : 1);
        }

        // The thumb's track (between the arrows' wells) and its height, Daggerfall pixels
        static void ThumbTrack(Section section, out float trackTop, out float track, out float height)
        {
            float trackBottom = ContentBottom + BarArrowHeight + TrackWellInset;
            trackTop = ContentTop - BarArrowHeight - TrackWellInset;
            track = trackTop - trackBottom;
            int shownRows = section.rows.Count - section.maxScroll;
            height = Mathf.Max(8f, track * shownRows / Mathf.Max(1, section.rows.Count));
        }

        // Dragging: the thumb (grabbed where it was held; a press elsewhere on the track jumps its middle
        // there) or the page itself from a spot without a button (tablet style, the rows following the
        // pointer), with the trigger held on the laser or the dominant fingertip pressed in. The drag
        // follows the pointer off the window until it's let go.
        enum Drag { None, Thumb, Page }
        Drag drag;
        bool lastOnThumb;
        float dragGrab;
        int dragStartScroll;
        // A fingertip drag ends this far back out of the window (metres)
        const float DragRelease = 0.01f;

        void UpdateDrag(Section section)
        {
            Vector2 at;
            bool finger = dragFinger;
            if (drag == Drag.None)
            {
                // A fingertip takes the thumb as soon as it touches its surface (TouchDepth into it), as it
                // isn't a button that sinks; elsewhere on the track, and on the page, the press is at the face
                bool onBar = false;
                Vector2 tipAt;
                float tipDepth;
                if (section.maxScroll > 0 && FingerOnWindow(out tipAt, out tipDepth))
                {
                    float surface = BarSurface(section, tipAt);
                    // Touching its top from the front, or sliding onto the thumb from a press or drag elsewhere
                    bool slidOn = surface > 0f && !lastOnThumb && lastTipDepth <= Surface3D.ButtonHeight + 0.008f;
                    onBar = surface >= 0f && (lastTipDepth > surface || slidOn) && tipDepth <= surface;
                    lastTipDepth = tipDepth;
                    lastOnThumb = surface > 0f;
                    if (onBar) dragSurface = surface;
                }
                else
                {
                    lastTipDepth = float.MaxValue;
                    lastOnThumb = false;
                }
                bool laser = !onBar && Hovered && !PokingHere && MenuLaser.Down(VRControls.Dominant);
                bool start = onBar || laser || PokePressStarted;
                finger = !laser;
                if (!onBar) dragSurface = 0f;
                if (!start || section.maxScroll == 0 || (!onBar && HoveredEntry != null) || !PointerOnWindow(finger, out at)) return;
                float trackTop, track, height;
                ThumbTrack(section, out trackTop, out track, out height);
                if (at.x >= BarX && at.x <= BarX + BarWidth && at.y <= trackTop && at.y >= trackTop - track)
                {
                    float top = trackTop - (track - height) * section.scroll / section.maxScroll;
                    bool onThumb = at.y <= top && at.y >= top - height;
                    drag = Drag.Thumb;
                    dragGrab = onThumb ? top - at.y : height * 0.5f;
                }
                else if (at.x >= ContentX && at.x <= BarX && at.y >= ContentBottom && at.y <= ContentTop)
                {
                    drag = Drag.Page;
                    dragGrab = at.y;
                    dragStartScroll = section.scroll;
                }
                else return;
                dragFinger = finger;
                VRControls.Haptic(VRControls.Dominant, 0.02f, 0.4f);
            }
            else if (!(finger ? StillPressed(dragSurface) : MenuLaser.Held(VRControls.Dominant)) || !PointerOnWindow(finger, out at))
            {
                drag = Drag.None;
                return;
            }

            int scroll = section.scroll;
            if (drag == Drag.Thumb)
            {
                float trackTop, track, height;
                ThumbTrack(section, out trackTop, out track, out height);
                float top = at.y + dragGrab;
                float free = Mathf.Max(0.01f, track - height);
                scroll = Mathf.RoundToInt((trackTop - top) / free * section.maxScroll);
            }
            else
            {
                // Moving up shows later rows: the row whose shift is nearest to how far the pointer moved
                float want = Shift(section, dragStartScroll) + (at.y - dragGrab);
                float best = float.MaxValue;
                for (int k = 0; k <= section.maxScroll; k++)
                {
                    float d = Mathf.Abs(Shift(section, k) - want);
                    if (d < best) { best = d; scroll = k; }
                }
            }
            scroll = Mathf.Clamp(scroll, 0, section.maxScroll);
            if (scroll != section.scroll)
            {
                section.scroll = scroll;
                VRControls.Haptic(VRControls.Dominant, 0.01f, 0.2f);
            }
        }

        bool dragFinger;
        Section dragSection;
        // Where a fingertip drag started, metres out from the window's face (the thumb's top, or 0), and the
        // fingertip's depth last frame
        float dragSurface, lastTipDepth = float.MaxValue;
        // How far into the thumb's top a fingertip goes before it takes it (metres)
        const float TouchDepth = 0.0015f;

        // The dominant fingertip still on the window (grip held), within DragRelease of where its drag started
        bool StillPressed(float surface)
        {
            Vector2 at;
            float depth;
            return FingerOnWindow(out at, out depth) && depth <= surface + DragRelease;
        }

        // The pointing dominant fingertip on the window's plane (Daggerfall pixels) and its depth in front
        // of the face, in the menu's metres
        bool FingerOnWindow(out Vector2 at, out float depth)
        {
            at = Vector2.zero;
            depth = float.MaxValue;
            Vector3 tip;
            if (!VRUIInput.Pointing(VRControls.Dominant) || !HandSkeleton.TryGetPokePoint(VRControls.Dominant, -transform.forward, out tip)) return false;
            depth = Vector3.Dot(tip - transform.position, -transform.forward) / Var.worldScale;
            return PointerOnWindow(true, out at);
        }

        // Where a fingertip takes the scroll bar at this point (metres in front of the face): just into the
        // thumb's top (it stands Surface3D.ButtonHeight out with 3D menus), the face elsewhere on the track;
        // negative off the track
        // A finger dragging the page or thumb doesn't press the buttons it slides over
        protected override bool SlideBlocked { get { return drag != Drag.None; } }
        protected override void EndSlide() { drag = Drag.None; }

        // The scroll thumb stands Surface3D.ButtonHeight out of its well: the drawn hand stops on its top
        public override float SurfaceAt(Vector3 worldPoint, bool keys = false)
        {
            if (SurfaceLift > 0f && thumb != null && thumb.gameObject.activeInHierarchy)
            {
                Vector3 local = panel.InverseTransformPoint(worldPoint);
                if (PanelRect(thumb, 0f).Contains(new Vector2(local.x, local.y)))
                    return Surface3D.ButtonHeight * Var.worldScale;
            }
            return base.SurfaceAt(worldPoint, keys);
        }

        float BarSurface(Section section, Vector2 at)
        {
            float trackTop, track, height;
            ThumbTrack(section, out trackTop, out track, out height);
            if (at.x < BarX || at.x > BarX + BarWidth || at.y > trackTop || at.y < trackTop - track) return -1f;
            float top = trackTop - (track - height) * section.scroll / section.maxScroll;
            bool onThumb = at.y <= top && at.y >= top - height;
            return onThumb && Panel3D.On ? Mathf.Max(0f, Surface3D.ButtonHeight - TouchDepth) : 0f;
        }

        // Where the laser or the dominant fingertip is on the window's plane, in Daggerfall pixels from its
        // bottom-left corner (also off its edges, so a drag keeps going)
        bool PointerOnWindow(bool finger, out Vector2 at)
        {
            at = Vector2.zero;
            Vector3 world;
            if (finger)
            {
                if (!HandSkeleton.TryGetFingertip(VRControls.Dominant, out world)) return false;
            }
            else
            {
                Transform pointer = VRUIInput.AimOf(VRControls.Dominant);
                if (pointer == null) return false;
                Ray ray = new Ray(pointer.position, pointer.forward);
                float distance;
                // On the surface that's seen, like WorldMenu's laser hit
                Vector3 lift = -transform.forward * SurfaceLift * Var.worldScale;
                if (!new Plane(transform.forward, transform.position + lift).Raycast(ray, out distance)) return false;
                world = ray.GetPoint(distance) - lift;
            }
            Vector3 local = panel.InverseTransformPoint(world);
            at = new Vector2((local.x - panel.rect.xMin) / U, (local.y - panel.rect.yMin) / U);
            return true;
        }

        // Moves the page's rows to its scroll position, hides those outside the content area, and shows
        // the scroll bar if it can scroll
        void ApplyScroll(Section section)
        {
            int mask = ShownMask(section);
            if (mask != section.shownMask) Relayout(section, mask);
            bool scrolls = section.maxScroll > 0;
            if (thumb.gameObject.activeSelf != scrolls) thumb.gameObject.SetActive(scrolls);
            section.scroll = Mathf.Clamp(section.scroll, 0, section.maxScroll);
            SetArrow(scrollUp, section.scroll > 0);
            SetArrow(scrollDown, section.scroll < section.maxScroll);
            if (scrolls)
            {
                float trackTop, track, height;
                ThumbTrack(section, out trackTop, out track, out height);
                float top = trackTop - (track - height) * section.scroll / section.maxScroll;
                Vector3 at = thumb.anchoredPosition3D;
                thumb.anchoredPosition3D = new Vector3((BarX + 2f) * U, (top - height) * U, at.z);
                thumb.sizeDelta = new Vector2((BarWidth - 4f) * U, height * U);
                // Its picture's pixels as big across as up
                int pixels = Mathf.Max(4, Mathf.RoundToInt(height * ThumbPixels / (BarWidth - 4f)));
                if (thumbArt != null && pixels != thumbArtHeight)
                {
                    if (thumbArt.texture != null) Destroy(thumbArt.texture);
                    thumbArt.texture = ThumbPicture(pixels);
                    thumbArt.color = Color.white;
                    thumbArtHeight = pixels;
                }
            }
            if (section.applied == section.scroll) return;
            section.applied = section.scroll;
            float shift = section.rows.Count > 0 ? Shift(section, section.scroll) : 0f;
            foreach (Row row in section.rows)
            {
                bool visible = row.top + shift <= section.rows[0].top + 0.01f && row.bottom + shift >= ContentBottom - 0.01f;
                for (int i = 0; i < row.items.Count; i++)
                {
                    row.items[i].anchoredPosition = row.positions[i] + new Vector2(0f, (shift + row.offset) * U);
                    if (row.items[i].gameObject.activeSelf != visible) row.items[i].gameObject.SetActive(visible);
                }
            }
        }

        #endregion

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
            pages.Add(section);
            return section;
        }

        // A page opened from a button on a section's page, with what's there in a few words beside it, instead of from a
        // tab; Back or the section's tab goes back to the list
        Section AddTopic(Section section, string name, string about)
        {
            Section topic = NewSection(name, 1);
            topic.parent = section;
            Entry entry = AddStoneTile(section.page, name, () => shown = topic, null, true);
            Rect cell = NextCell(section, ButtonHeight);
            Place(entry.rect, cell.x, cell.y, TabWidth, cell.height);
            AddCentredLabel(entry, name);
            float x = cell.x + TabWidth + ButtonGap, width = cell.xMax - x;
            RectTransform area = AddArea(section.page, name + " About", x, cell.y, width, cell.height);
            Fixed(AddPixelText(area, 0f, 0f, width, cell.height - 4f, TopicScale), about);
            return topic;
        }

        // The next of count values either way round (a Choice's step)
        internal static int Cycle(int at, int step, int count) { return ((at + step) % count + count) % count; }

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

        // Jumps a section's next row down to y (e.g. to put buttons on the bottom line); warns if that is
        // above what's already there, which would overlap it
        void MoveDown(Section section, float y)
        {
            NewRow(section);
            // (the row above already left a ButtonGap under it; using some of that is fine)
            if (y > section.y + ButtonGap + 0.01f)
                Plugin.LoggerInstance.LogWarning("VR settings layout: the " + section.name + " page's bottom rows overlap what's above them by "
                    + (y - section.y).ToString("0") + " px; move it or use columns");
            else
                section.y = y;
        }

        void NewRow(Section section)
        {
            if (section.column == 0) return;
            section.column = 0;
            section.y -= ButtonHeight + ButtonGap;
        }

        // A setting with values: its name, then the value between red arrows that step it back and forward
        void Choice(Section section, string name, Func<string> current, Action<int> step, bool repeat = false)
        {
            Rect cell = NextCell(section, RowHeight);
            float right = cell.xMax;
            float arrowY = cell.y + (cell.height - ArrowHeight) / 2f;
            AddArrow(section.page, ">", DownArrow, () => step(1), right - ArrowWidth, arrowY, repeat);
            float valueX = right - ArrowWidth - Gap - ValueWidth;
            AddArrow(section.page, "<", UpArrow, () => step(-1), valueX - Gap - ArrowWidth, arrowY, repeat);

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
                direction => set(Mathf.Clamp(get() + direction * step, min, max)), repeat: true);
        }

        // One of the numbers for the automap's console, stepped by the arrows
        void Console(Section section, string name, ConsolePose.Value value, string unit, float step)
        {
            bool place = value == ConsolePose.Value.Below || value == ConsolePose.Value.Ahead, signed = value == ConsolePose.Value.GlobeAngle || value == ConsolePose.Value.RestTilt;
            Choice(section, name, () => ConsolePose.Get(value).ToString(signed ? "+0;-0;0" : "0", CultureInfo.InvariantCulture) + " " + unit, direction =>
            {
                ConsolePose.Step(value, direction * step);
                Var.SaveOptions();
                if (place) AutomapConsole.Recenter();
            }, repeat: true);
        }

        // An On/Off choice; either arrow flips it
        void Toggle(Section section, string name, Func<bool> get, Action<bool> set)
        {
            Choice(section, name, () => OnOff(get()), step => { set(!get()); Var.SaveOptions(); });
        }

        // One of the red scroll arrows, turned on its side to point left (up) or right (down)
        void AddArrow(RectTransform parent, string name, Rect subrect, System.Action onClick, float x, float y, bool repeat)
        {
            Texture2D arrows = DFArt.Img(ArrowsImg);
            Entry entry = AddTile(parent, name, arrows, DFArt.UV(arrows, subrect), onClick, keepOpen: true);
            entry.repeat = repeat;
            Place(entry.rect, x, y, ArrowWidth, ArrowHeight);
            entry.block.SolidSides = true;
            // The picture is upright (9 x 16); a quarter turn anticlockwise lays it across the tile
            RectTransform art = entry.art.rectTransform;
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = Vector2.zero;
            art.sizeDelta = new Vector2(ArrowHeight * U, ArrowWidth * U);
            art.localEulerAngles = new Vector3(0f, 0f, 90f);
        }

        // A button whose label changes with what it would do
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
            PixelText text = new PixelText { maxWidth = maxWidth, maxHeight = maxHeight, maxScale = maxScale, onPlate = onSurface.Contains(parent) };
            pixelTexts.Add(text);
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
            Color32[] pixels = DFArt.TextPixels(texture);
            text.voxels = BuildVoxels(text.voxels, text.face, pixels, texture.width, texture.height, TextHeight / Scale, DaggerfallYellow);
            ShowText(text);
        }

        // Flat text without 3D menus, voxels with them
        static void ShowText(PixelText text)
        {
            bool any = !string.IsNullOrEmpty(text.text);
            if (text.face.enabled != any) text.face.enabled = text.shadow.enabled = any;
            if (text.voxels != null)
            {
                MeshRenderer renderer = text.voxels.GetComponent<MeshRenderer>();
                if (renderer.enabled != (any && voxelText)) renderer.enabled = any && voxelText;
            }
        }

        // The sides of the text's opaque pixels as boxes height tall (canvas units) behind the picture's plane, over
        // the picture's rect, lit from the top left and shaded on the bottom right; the picture itself is their top,
        // drawn after them (queue 2995, before the canvas), so its smoothed edges blend over them
        static MeshFilter BuildVoxels(MeshFilter filter, RawImage image, Color32[] pixels, int width, int height, float depth, Color colour)
        {
            if (pixels == null || pixels.Length < width * height) return filter;
            if (filter == null)
            {
                GameObject go = new GameObject("Voxels", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(image.transform, false);
                go.layer = image.gameObject.layer;
                filter = go.GetComponent<MeshFilter>();
                filter.sharedMesh = new Mesh { name = "DFUVR Settings Text" };
                MeshRenderer renderer = go.GetComponent<MeshRenderer>();
                if (voxelMaterial == null)
                    voxelMaterial = VRShaders.SolidMaterial("DFUVR Settings Text", 2995, 0f, "UI/Default");
                renderer.sharedMaterial = voxelMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
            }
            Rect r = image.rectTransform.rect;
            // From the surface (depth behind the picture) to the picture's plane
            float sx = r.width / width, sy = r.height / height, zb = depth, zf = 0f;
            Color lit = colour * 0.8f, shaded = colour * 0.55f;
            lit.a = shaded.a = 1f;
            var vertices = new List<Vector3>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            Func<int, int, bool> on = (x, y) => x >= 0 && y >= 0 && x < width && y < height && pixels[y * width + x].a > 127;
            Action<Vector3, Vector3, Vector3, Vector3, Color> face = (a, b, c, d, col) =>
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (int k = 0; k < 4; k++) colours.Add(col);
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (!on(x, y)) continue;
                    float x0 = r.xMin + x * sx, x1 = x0 + sx, y0 = r.yMin + y * sy, y1 = y0 + sy;
                    if (!on(x, y + 1)) face(new Vector3(x0, y1, zb), new Vector3(x1, y1, zb), new Vector3(x1, y1, zf), new Vector3(x0, y1, zf), lit);
                    if (!on(x - 1, y)) face(new Vector3(x0, y0, zb), new Vector3(x0, y1, zb), new Vector3(x0, y1, zf), new Vector3(x0, y0, zf), lit);
                    if (!on(x + 1, y)) face(new Vector3(x1, y0, zb), new Vector3(x1, y1, zb), new Vector3(x1, y1, zf), new Vector3(x1, y0, zf), shaded);
                    if (!on(x, y - 1)) face(new Vector3(x0, y0, zb), new Vector3(x1, y0, zb), new Vector3(x1, y0, zf), new Vector3(x0, y0, zf), shaded);
                }
            Mesh mesh = filter.sharedMesh;
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return filter;
        }

        #endregion

        // Snap, Smooth, Off, in that order either way round
        static void StepTurn(int step)
        {
            int current = Var.noTurn ? 2 : Var.smoothTurn ? 1 : 0;
            int next = Cycle(current, step, 3);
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

        // Closing it during the welcome ends that
        public void Close()
        {
            FinishWelcome();
            open = false; if (grip != null) grip.Release(); aside = hasMiddle = false; SetShown(false); Unparent();
        }
        public void Toggle() { if (open) Close(); else Open(); }

        // Off the VR rig while closed: the rig is rebuilt when a game loads and would take the window with it
        void Unparent()
        {
            if (transform.parent == null) return;
            transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
        }

        // Placed again, if it's open (after recentring): a middle it was moved aside from no longer applies
        public void Replace()
        {
            if (!open) return;
            hasMiddle = false;
            Place();
        }

        // In front of the eyes, or beside the game's panel on the main hand's side while a game window is open; on
        // VRParent so it stays with the player
        void Place()
        {
            if (Var.VRParent != null && transform.parent != Var.VRParent.transform)
                transform.SetParent(Var.VRParent.transform, true);
            if (VRUIInput.IsUIOpen() && !Var.fStartMenu) PlaceBeside(true);
            else PlaceInFront();
        }

        void PlaceInFront()
        {
            aside = false;
            PanelGrab.PlaceInFront(transform, Var.VRCamera.transform, Distance);
        }

        // Moved aside for a game window (and not carried since): back to the middle when the windows close. Where it
        // was before (VRParent space), if it was in the middle then; otherwise in front of the eyes.
        bool aside, hasMiddle;
        // When to line it up again with the panel (0: not waiting)
        const float SettleSeconds = 0.5f;
        float settleAt;
        Vector3 middlePosition;
        Quaternion middleRotation;

        // A game window opened while it was open: remember the middle, then aside
        void MoveAside()
        {
            if (!aside)
            {
                hasMiddle = true;
                middlePosition = transform.localPosition;
                middleRotation = transform.localRotation;
            }
            PlaceBeside(false);
        }

        // The game windows closed: back to the middle
        void MoveBack()
        {
            if (hasMiddle)
            {
                transform.localPosition = middlePosition;
                transform.localRotation = middleRotation;
                aside = false;
            }
            else PlaceInFront();
            hasMiddle = false;
        }

        // The gap between the game panel's corner and this window's, in metres
        const float BesideGap = 0.02f;
        // The game windows' size (DFU's 320x200 native panel, PanelGrab's 0.42 m tall): every full window is this
        // size, so the settings window keeps one place beside them, whatever is on top (messages included)
        const float PanelHalfWidth = 0.336f, PanelHalfHeight = 0.21f;

        // Beside the game panel on the main hand's side, like a second monitor on a desk: its nearest corner (the
        // bottom one by the panel, on the front of its stone plate) BesideGap past the panel's bottom outer corner (on
        // the front of the panel's plate), along the panel's bottom edge, and turned about that corner until it faces
        // the eyes, tilted like the panel. Tilted back and turned in, every other part of the two edges is further
        // apart than those corners. Beside the panel where it is (fromPanel), or where it's about to be put (in front
        // of the eyes) as a window opens.
        void PlaceBeside(bool fromPanel)
        {
            Transform head = Var.VRCamera.transform;
            PanelGrab grab = PanelGrab.Instance;
            Vector3 centre;
            Quaternion panelRotation;
            if (fromPanel && grab != null && grab.ShownArea(out centre, out panelRotation)) { }
            else
            {
                // Where PanelGrab.PlaceInFront will put it
                Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(head.up, Vector3.up);
                centre = head.position + flat.normalized * PanelGrab.DefaultDistance * Var.worldScale - Vector3.up * PanelGrab.BelowEyes * Var.worldScale;
                panelRotation = Quaternion.LookRotation(centre - head.position, Vector3.up);
            }
            float scale = Var.worldScale;
            float halfWidth = PanelHalfWidth * scale, halfHeight = PanelHalfHeight * scale;
            float ownHalf = Width * U * Scale * 0.5f * scale;
            float ownHalfHeight = Height * U * Scale * 0.5f * scale;
            // Both windows' stone plates stand this far in front of their faces (none without 3D menus)
            float plate = Panel3D.On ? Surface3D.PlateHeight * scale : 0f;
            float side = Var.leftHanded ? -1f : 1f;
            Vector3 outward = panelRotation * Vector3.right * side;
            Vector3 panelUp = panelRotation * Vector3.up;
            Vector3 panelForward = panelRotation * Vector3.forward;
            // The panel's bottom outer corner on the front of its plate, and this window's corner the gap further on
            Vector3 corner = centre + outward * (halfWidth + BesideGap * scale) - panelUp * halfHeight - panelForward * plate;

            // Seen from above: this window's bottom edge runs from the corner along d, and faces the eyes when d is
            // square to (its middle - eyes): d.(corner - eyes) = -half width
            Vector3 v = Vector3.ProjectOnPlane(corner - head.position, Vector3.up);
            float length = v.magnitude;
            Vector3 flatOut = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            Vector3 d = flatOut;
            if (length > 1e-3f)
            {
                Vector3 u = v / length;
                Vector3 across = Vector3.Cross(Vector3.up, u);
                float cos = Mathf.Clamp(-ownHalf / length, -1f, 1f);
                float sin = Mathf.Sqrt(1f - cos * cos);
                Vector3 a = u * cos + across * sin, b = u * cos - across * sin;
                d = Vector3.Dot(a, flatOut) >= Vector3.Dot(b, flatOut) ? a : b;
            }
            Vector3 flatFacing = Vector3.Cross(d, Vector3.up);
            if (Vector3.Dot(flatFacing, corner + d * ownHalf - head.position) < 0f) flatFacing = -flatFacing;
            float flatPart = new Vector2(panelForward.x, panelForward.z).magnitude;
            Quaternion rotation = Quaternion.LookRotation(flatFacing.normalized * flatPart + Vector3.up * panelForward.y, Vector3.up);
            // From the corner on the front of the plate to this window's middle on its face
            Vector3 right = rotation * Vector3.right * side, up = rotation * Vector3.up, forward = rotation * Vector3.forward;
            transform.position = corner + right * ownHalf + up * ownHalfHeight + forward * plate;
            transform.rotation = rotation;
            aside = true;
        }

        // Gripping one of the window's sides carries it until grip is let go; in front of it the hand stays free for
        // pointing (grip is also the pointing gesture)
        void UpdateGrab()
        {
            if (grip == null) grip = new PanelGrip(transform, TryGetBox);
            if (!grip.Update()) return;
            // Carried: it stays where it's put, and doesn't go back to the middle by itself
            aside = false;
            hasMiddle = false;
        }

        readonly List<HandContact.SolidBox> boxes = new List<HandContact.SolidBox>();

        bool TryGetBox(out HandContact.SolidBox box)
        {
            boxes.Clear();
            AddSolidBoxes(boxes);
            box = boxes[0];
            return box.width > 0f && box.height > 0f;
        }

        // The stone block, and with 3D menus the raised plate with a well round each shown button; the
        // text is lifted onto the plate and the laser's dot onto its surface
        void UpdateBlock()
        {
            bool solid = Panel3D.On;
            float raise = UpdateSurface(block, Surface3D.SlabDepth, FlatDepth);
            foreach (GameObject bevel in bevels)
                if (bevel.activeSelf == solid) bevel.SetActive(!solid);
            float textZ = solid ? -raise - TextLift / Scale : -FlatTextLift / Scale;
            foreach (RectTransform area in onSurface)
                SetZ(area, textZ);
            // Text: flat and lifted off the stone without 3D menus; voxels standing on the plate (their area's lift
            // undone) or on their button with them
            voxelText = solid;
            foreach (PixelText text in pixelTexts)
            {
                // The surface the text stands on, in its area's space: the plate is TextLift behind a lifted area
                float surface = text.onPlate ? TextLift / Scale : 0f;
                // With 3D menus the picture is the letters' top, TextHeight off the surface (the voxels, its children,
                // reach back to the surface), and the shadow stays on the surface (a lifted area's, or the button's face)
                float faceZ = solid ? surface - TextHeight / Scale : text.onPlate ? 0f : -FlatTextLift / Scale;
                SetZ(text.face.transform, faceZ);
                SetZ(text.shadow.transform, solid || text.onPlate ? 0f : -FlatTextLift / Scale);
                ShowText(text);
            }
            // The scroll bar: its track at the bottom of its well (just off the face), its thumb a block as
            // high as the buttons
            float thumbHeight = solid ? Surface3D.ButtonHeight / Scale : 0f;
            SetZ(track, solid ? -TextLift / Scale : -FlatLift / Scale);
            SetZ(thumb, solid ? -thumbHeight : -2f * FlatLift / Scale);
            foreach (Block3D piece in thumbPieces)
                piece.Depth = thumbHeight;
        }

        // The scroll bar's housing: a well inside its track's bevelled edges, stopping short of the arrows'
        // wells by a wall as thick as those edges
        protected override void AddWells(List<Rect> wells)
        {
            if (track == null) return;
            Rect r = PanelRect(track, 0f);
            float x = BarWidth / 9f * U, y = TrackWellInset * U;
            wells.Add(Rect.MinMaxRect(r.xMin + x, r.yMin + y, r.xMax - x, r.yMax - y));
        }

        // Called every frame by WorldMenuDriver (this object is inactive while closed)
        internal void Tick(bool windowOpen)
        {
            // The first-start welcome opens by itself, over the title menu's window, once the head is tracked
            // (an untracked head sits at the rig's origin, and the window would be placed there)
            if (Var.fStartMenu && !open && Recenter.HeadTracked && Recenter.Done)
            {
                open = true;
                Place();
            }
            // A game window opening while it's open moves it aside to the main hand's side (the game panel opens in
            // front, as usual); it stays open and both take the lasers and fingertips
            if (windowOpen && !windowWasOpen && open && !Var.fStartMenu && !Carried)
            {
                MoveAside();
                settleAt = Time.unscaledTime + SettleSeconds;
            }
            // ...and back to the middle when the game windows have all closed (unless it was carried since)
            else if (!windowOpen && windowWasOpen && open && aside && !Carried)
                MoveBack();
            windowWasOpen = windowOpen;
            // Beside a game window: again once the panel is in place (it's placed a moment after it opens)
            if (settleAt > 0f && Time.unscaledTime >= settleAt)
            {
                settleAt = 0f;
                if (open && aside && windowOpen && !Carried) PlaceBeside(true);
            }
            SetShown(open);
            if (!open)
            {
                drag = Drag.None;
                Unparent();
                return;
            }

            UpdateGrab();

            bool welcoming = Var.fStartMenu;
            Section current = welcoming ? welcome : shown;
            foreach (Section page in pages)
                page.page.gameObject.SetActive(page == current);
            if (back.activeSelf != (current.parent != null)) back.SetActive(current.parent != null);
            if (drag != Drag.None && dragSection != current) drag = Drag.None;
            UpdateDrag(current);
            dragSection = current;
            ScrollWithStick(current);
            ApplyScroll(current);
            foreach (GameObject tab in tabs)
                if (tab.activeSelf == Var.fStartMenu) tab.SetActive(!Var.fStartMenu);
            SetText(title, welcoming ? "Welcome to Daggerfall Unity VR" : current.parent != null ? current.parent.name + ": " + current.name : "VR Settings: " + current.name);
            UpdateBlock();

            foreach (LiveLabel choice in choices)
                SetText(choice.value, choice.current());

            if (!UpdateButtons())
                Close();
        }
    }
}
