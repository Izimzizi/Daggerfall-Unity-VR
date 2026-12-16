using System.Reflection;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // Wrist quick menu: floats above the off-hand wrist facing the player, opened with the Quick Menu
    // action (View on Steam Frame, hold Menu elsewhere). Game shortcuts only, for controllers with fewer
    // buttons than DFU has actions; how VR looks and feels is in the VR settings window (VRSettingsWindow).
    //
    // It is Daggerfall's own large HUD bar (MAIN00I0.IMG), with its buttons where the game has them (the
    // rects are HUDLarge's): the face opens the character sheet, the bars show health, fatigue and magicka,
    // OPTIONS pauses, and the 2x4 icons are spellbook, interaction mode, inventory, draw weapon, use magic
    // item, transport, travel map and rest. The interaction mode button opens the four mode icons
    // (MAIN01I0.IMG) beside the bar. A strip below adds what the bar lacks: journal, automap, quick save,
    // quick load and the VR settings window. All of it comes from the player's game files at run time.
    public class QuickMenu : WorldMenu
    {
        public static QuickMenu Instance { get; private set; }
        public bool IsOpen { get { return open; } }

        // Panel units per Daggerfall pixel, and metres per unit: the bar is about 22 cm wide
        const float U = 4f;
        const float Scale = 0.0002f;
        // Gap between the off hand and the bottom edge of the menu, in metres
        const float AboveWrist = 0.06f;
        // Tilted back from facing the head, top away, so the buttons' sides show
        const float Tilt = 8f;

        const string MainImg = "MAIN00I0.IMG";
        const string ModesImg = "MAIN01I0.IMG";
        const string StoneImg = "MAIN02I0.IMG";

        // Layout in Daggerfall pixels, bottom-left origin: the strip, then the bar, the mode buttons to its right
        const float BarWidth = 272f, BarHeight = 46f;   // the bar without its movement arrows
        const float StripHeight = 16f, Gap = 3f, TooltipHeight = 12f;
        const float BarY = StripHeight + Gap;
        const float FlyoutX = BarWidth + Gap, FlyoutWidth = 94f;
        const float TotalWidth = FlyoutX + FlyoutWidth;
        const float TotalHeight = BarY + BarHeight + Gap + TooltipHeight;

        // HUDLarge's rects, in the bar picture's pixels (top-left origin)
        static readonly Rect HeadRect = new Rect(7, 8, 33, 30);
        static readonly Rect HealthRect = new Rect(49, 7, 4, 32);
        static readonly Rect FatigueRect = new Rect(57, 7, 4, 32);
        static readonly Rect MagickaRect = new Rect(65, 7, 4, 32);
        static readonly Rect OptionsRect = new Rect(71, 0, 12, 46);
        static readonly Rect SpellbookRect = new Rect(84, 0, 47, 23);
        static readonly Rect ModeRect = new Rect(131, 0, 47, 23);
        static readonly Rect InventoryRect = new Rect(178, 0, 47, 23);
        static readonly Rect SheathRect = new Rect(225, 0, 47, 23);
        static readonly Rect MagicItemRect = new Rect(84, 23, 47, 23);
        static readonly Rect TransportRect = new Rect(131, 23, 47, 23);
        static readonly Rect MapRect = new Rect(178, 23, 47, 23);
        static readonly Rect RestRect = new Rect(225, 23, 47, 23);
        // The mode icons in MAIN01I0.IMG
        static readonly Rect StealSubrect = new Rect(0, 0, 47, 23);
        static readonly Rect TalkSubrect = new Rect(0, 23, 47, 23);
        static readonly Rect GrabSubrect = new Rect(0, 46, 47, 23);
        static readonly Rect InfoSubrect = new Rect(0, 69, 47, 23);

        static readonly MethodInfo updateHeadTexture = AccessTools.Method(typeof(HUDLarge), "UpdateHeadTexture");

        bool open;
        bool flyoutOpen;
        RectTransform bar, strip, flyout, tooltip;
        RawImage head, health, fatigue, magicka;
        RawImage tooltipText;
        // The bar's picture: a slab with 3D menus on
        Block3D barPicture;
        Entry modeEntry;
        PlayerActivateModes shownMode = (PlayerActivateModes)(-1);

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("QuickMenu");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<QuickMenu>();
        }

        void Awake()
        {
            BuildPanel(Scale, new Vector2(BarWidth / 2f / TotalWidth, 0f), Color.clear);
            panel.sizeDelta = new Vector2(TotalWidth * U, TotalHeight * U);
            BuildBar();
            BuildFlyout();
            BuildStrip();
            BuildTooltip();
            SetShown(false);
        }

        // A rect in Daggerfall pixels (bottom-left origin) inside the panel
        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            Layout(rect, x * U, y * U, width * U, height * U);
        }

        // A rect of the bar picture (top-left origin) inside the bar
        static void PlaceOnBar(RectTransform rect, Rect r)
        {
            Layout(rect, r.x * U, (BarHeight - r.yMax) * U, r.width * U, r.height * U);
        }

        RectTransform AddArea(string name, float x, float y, float width, float height)
        {
            RectTransform area = AddPage(name);
            Place(area, x, y, width, height);
            return area;
        }

        void BuildBar()
        {
            bar = AddArea("Bar", 0, BarY, BarWidth, BarHeight);
            Texture2D main = DFArt.Img(MainImg);
            barPicture = AddPicture<Block3D>(bar, main, Color.white);
            barPicture.uvRect = DFArt.UV(main, new Rect(0, 0, BarWidth, BarHeight));
            Stretch(barPicture.rectTransform);

            Entry character = AddTile(bar, "Character", null, new Rect(0, 0, 1, 1), () => SendAction(Actions.CharacterSheet), "Character Sheet");
            PlaceOnBar(character.rect, HeadRect);
            head = character.art;
            head.color = Color.clear;

            health = AddBar(HealthRect, "MAIN04I0.IMG");
            fatigue = AddBar(FatigueRect, "MAIN03I0.IMG");
            magicka = AddBar(MagickaRect, "MAIN05I0.IMG");

            AddBarTile("Options", OptionsRect, () => SendAction(Actions.Escape), "Pause Menu");
            AddBarTile("Spellbook", SpellbookRect, () => SendAction(Actions.CastSpell), "Spellbook");
            modeEntry = AddBarTile("Interaction Mode", ModeRect, () => flyoutOpen = !flyoutOpen, "Interaction Mode", keepOpen: true);
            AddBarTile("Inventory", InventoryRect, () => SendAction(Actions.Inventory), "Inventory");
            AddBarTile("Weapon", SheathRect, () => SendAction(Actions.ReadyWeapon), "Draw / Sheathe Weapon", keepOpen: true);
            AddBarTile("Use Magic Item", MagicItemRect, () => SendAction(Actions.UseMagicItem), "Use Magic Item");
            AddBarTile("Transport", TransportRect, () => SendAction(Actions.Transport), "Transport");
            AddBarTile("Travel Map", MapRect, () => SendAction(Actions.TravelMap), "Travel Map");
            AddBarTile("Rest", RestRect, () => SendAction(Actions.Rest), "Rest");
        }

        Entry AddBarTile(string name, Rect rect, System.Action onClick, string tip, bool keepOpen = false)
        {
            Texture2D main = DFArt.Img(MainImg);
            Entry entry = AddTile(bar, name, main, DFArt.UV(main, rect), onClick, tip, keepOpen: keepOpen);
            PlaceOnBar(entry.rect, rect);
            return entry;
        }

        // A vital's bar, filled from the bottom (Tick sets how far)
        RawImage AddBar(Rect rect, string img)
        {
            RawImage image = AddRawImage(bar, DFArt.Img(img), Color.white);
            PlaceOnBar(image.rectTransform, rect);
            return image;
        }

        void BuildFlyout()
        {
            flyout = AddArea("Modes", FlyoutX, BarY, FlyoutWidth, BarHeight);
            AddModeTile("Steal", StealSubrect, PlayerActivateModes.Steal, 0, 0);
            AddModeTile("Talk", TalkSubrect, PlayerActivateModes.Talk, 1, 0);
            AddModeTile("Grab", GrabSubrect, PlayerActivateModes.Grab, 0, 1);
            AddModeTile("Info", InfoSubrect, PlayerActivateModes.Info, 1, 1);
            flyout.gameObject.SetActive(false);
        }

        void AddModeTile(string name, Rect subrect, PlayerActivateModes mode, int column, int row)
        {
            Texture2D modes = DFArt.Img(ModesImg);
            Entry entry = AddTile(flyout, name, modes, DFArt.UV(modes, subrect),
                () =>
                {
                    if (GameManager.Instance.PlayerActivate != null) GameManager.Instance.PlayerActivate.ChangeInteractionMode(mode);
                    flyoutOpen = false;
                },
                name + " Mode",
                () => CurrentMode() == mode,
                keepOpen: true);
            Layout(entry.rect, column * 47f * U, (1 - row) * 23f * U, 47f * U, 23f * U);
        }

        void BuildStrip()
        {
            strip = AddArea("Strip", 0, 0, BarWidth, StripHeight);
            string[] labels = { "Journal", "Automap", "Quick Save", "Quick Load", "VR Settings" };
            System.Action[] actions =
            {
                () => SendAction(Actions.LogBook),
                () => SendAction(Actions.AutoMap),
                () => SendAction(Actions.QuickSave),
                () => SendAction(Actions.QuickLoad),
                () => VRSettingsWindow.Instance.Open(),
            };
            int count = labels.Length;
            float width = (BarWidth - (count - 1) * Gap) / count;
            for (int i = 0; i < count; i++)
            {
                // Plain stone from the bar's background picture, a different patch for each button
                Texture2D stone = DFArt.Img(StoneImg);
                Entry entry = AddTile(strip, labels[i], stone, DFArt.UV(stone, new Rect(20 + i * 28, 15, Mathf.Floor(width), StripHeight)), actions[i]);
                Layout(entry.rect, i * (width + Gap) * U, 0, width * U, StripHeight * U);
                entry.block.SolidSides = true;
                // Bevel: dark edge around the stone, under the hover frame
                GameObject edge = AddFrame(entry.art.rectTransform, new Color(0f, 0f, 0f, 0.55f), U);
                edge.transform.SetAsLastSibling();
                AddLabel(entry.art.rectTransform, labels[i], width - 4f, StripHeight - 4f, U);
            }
        }

        void BuildTooltip()
        {
            tooltip = AddPage("Tooltip");
            AddFill(tooltip, new Color(0f, 0f, 0f, 0.85f));
            tooltipText = AddRawImage(tooltip, null, DaggerfallYellow);
            RectTransform r = tooltipText.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            tooltip.gameObject.SetActive(false);
        }

        static PlayerActivateModes CurrentMode()
        {
            return GameManager.Instance.PlayerActivate != null ? GameManager.Instance.PlayerActivate.CurrentMode : PlayerActivateModes.Steal;
        }

        // It floats over the off hand's wrist and goes with it
        public override bool RidesOn(VRHand hand) { return hand == VRControls.OffHand; }

        // Only what's drawn: the bar's slab, the strip's buttons and, when it's out, the mode buttons (tiles with
        // nothing behind them), not the empty panel round them
        public override void AddSolidBoxes(System.Collections.Generic.List<HandContact.SolidBox> boxes)
        {
            float slab = Panel3D.On ? Surface3D.SlabDepth : 0.002f, tile = Panel3D.On ? TileHeight : 0f, small = Panel3D.On ? SmallTileHeight : 0f;
            boxes.Add(SolidBoxOf(BarPixels(0f, BarY, BarWidth, BarHeight), slab, 0f, tile));
            boxes.Add(SolidBoxOf(BarPixels(0f, 0f, BarWidth, StripHeight), 0.001f, small, small));
            if (flyoutOpen)
                boxes.Add(SolidBoxOf(BarPixels(FlyoutX, BarY, FlyoutWidth, BarHeight), 0.001f, tile, tile));
        }

        // Daggerfall pixels from the panel's bottom left, in panel units
        Rect BarPixels(float x, float y, float width, float height)
        {
            return new Rect(panel.rect.xMin + x * U, panel.rect.yMin + y * U, width * U, height * U);
        }

        protected override bool HitArea(Vector2 local)
        {
            // Panel-local coordinates are around the pivot; make them Daggerfall pixels from the bottom-left
            float x = (local.x - panel.rect.xMin) / U, y = (local.y - panel.rect.yMin) / U;
            if (x < 0 || y < 0) return false;
            if (x <= BarWidth && y <= BarY + BarHeight) return y <= StripHeight || y >= BarY;
            return flyoutOpen && x >= FlyoutX && x <= TotalWidth && y >= BarY && y <= BarY + BarHeight;
        }

        public void Toggle() { if (open) Close(); else open = true; }
        public void Close() { open = false; flyoutOpen = false; SetShown(false); }

        // Called every frame by WorldMenuDriver (this object is inactive while closed)
        internal void Tick(bool windowOpen)
        {
            // A DFU window closes the menu
            if (windowOpen || WeaponFit.Adjusting || SheathPlacer.Active)
                open = false;
            if (!open) flyoutOpen = false;
            SetShown(open);
            if (!open) return;

            Place();
            Refresh();
            flyout.gameObject.SetActive(flyoutOpen);
            barPicture.Depth = Panel3D.On ? Surface3D.SlabDepth / Scale : 0f;
            if (!UpdateButtons())
                Close();
            UpdateTooltip();
        }

        // Face, vitals and the current interaction mode's icon
        void Refresh()
        {
            HUDLarge large = VRUIInput.TrackedUI != null && VRUIInput.TrackedUI.DaggerfallHUD != null ? VRUIInput.TrackedUI.DaggerfallHUD.LargeHUD : null;
            if (large != null && (head.texture == null || head.texture != large.HeadTexture))
            {
                if (large.HeadTexture == null && updateHeadTexture != null)
                {
                    try { updateHeadTexture.Invoke(large, null); }
                    catch (System.Exception e) { Plugin.LoggerInstance.LogWarning("Quick menu face: " + e.Message); }
                }
                if (large.HeadTexture != null)
                {
                    large.HeadTexture.filterMode = FilterMode.Point;
                    head.texture = large.HeadTexture;
                    head.color = Color.white;
                }
            }

            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player != null)
            {
                SetBar(health, HealthRect, player.CurrentHealth, player.MaxHealth);
                SetBar(fatigue, FatigueRect, player.CurrentFatigue, player.MaxFatigue);
                SetBar(magicka, MagickaRect, player.CurrentMagicka, player.MaxMagicka);
            }

            PlayerActivateModes mode = CurrentMode();
            if (mode != shownMode)
            {
                shownMode = mode;
                Rect subrect = mode == PlayerActivateModes.Steal ? StealSubrect : mode == PlayerActivateModes.Talk ? TalkSubrect :
                    mode == PlayerActivateModes.Grab ? GrabSubrect : InfoSubrect;
                Texture2D modes = DFArt.Img(ModesImg);
                if (modes != null)
                {
                    modeEntry.art.texture = modes;
                    modeEntry.art.uvRect = DFArt.UV(modes, subrect);
                }
            }
        }

        static void SetBar(RawImage image, Rect rect, float current, float max)
        {
            float amount = max > 0 ? Mathf.Clamp01(current / max) : 0f;
            RectTransform r = image.rectTransform;
            r.sizeDelta = new Vector2(rect.width * U, rect.height * amount * U);
            image.uvRect = new Rect(0, 0, 1, amount);
        }

        // The hovered button's name above the bar, over the button
        void UpdateTooltip()
        {
            Entry entry = HoveredEntry;
            Texture2D text = entry != null && entry.tooltip != null ? DFArt.Text(entry.tooltip) : null;
            tooltip.gameObject.SetActive(text != null);
            if (text == null) return;
            tooltipText.texture = text;
            tooltipText.color = DaggerfallYellow;
            tooltipText.rectTransform.sizeDelta = new Vector2(text.width, text.height) * U;
            float width = text.width + 6f;
            // Centred over the button, kept within the panel
            Vector3 centre = panel.InverseTransformPoint(entry.rect.TransformPoint(entry.rect.rect.center));
            float x = (centre.x - panel.rect.xMin) / U - width / 2f;
            x = Mathf.Clamp(x, 0f, TotalWidth - width);
            Place(tooltip, x, BarY + BarHeight + Gap, width, TooltipHeight);
        }

        void Place()
        {
            Transform hand = (VRControls.OffHand == VRHand.Left ? Var.leftHand : Var.rightHand).transform;
            Vector3 headPosition = Var.VRCamera.transform.position;
            Vector3 position = hand.position + Vector3.up * AboveWrist * Var.worldScale;
            Vector3 toMenu = position - headPosition;
            transform.position = position;
            // uGUI faces -Z, so the canvas looks away from the head
            transform.rotation = Quaternion.LookRotation(toMenu.sqrMagnitude > 1e-4f ? toMenu : Vector3.forward, Vector3.up) * Quaternion.Euler(Tilt, 0f, 0f);
        }
    }
}
