using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The spell maker (INFO01I0.IMG, 320x200, the whole screen) and its effect editor (MASK05I0.IMG), as picture windows
    // (Panel3D.Picture): in the art, stone pieces floating inside a thin stone frame with the dimmed world behind. In
    // 3D the frame holds a pane of dark glass and the pieces stand in it, like the spellbook's.
    //
    // That picture makes little sense as a thing: the words Buy, New and Exit are plates beside the buttons with their
    // pictures, and the targets and elements are pictures alone, named only in the top left corner while they're pointed
    // at. So the spell maker has looks of the mod's own (a temporary Debug switch picks one): a floating
    // spellbook with the spell as an orb of light over it (SpellAltar, the default), a tablet laid out anew (SpellTablet), and
    // the picture's.
    public partial class Panel3D
    {
        public static int SpellMakerLook = SpellMakerAltar;
        public const int SpellMakerTablet = 0, SpellMakerAltar = 1;
        static readonly string[] SpellMakerLooks = { "Tablet", "Spellbook", "Classic" };
        public static string SpellMakerLookName { get { return SpellMakerLooks[SpellMakerLook]; } }
        public static void StepSpellMakerLook(int step)
        {
            SpellMakerLook = VRSettingsWindow.Cycle(SpellMakerLook, step, SpellMakerLooks.Length);
            // (one that failed gets another try)
            SpellTablet.Retry();
            SpellPages.Retry();
            SpellAltar.Retry();
        }
        // (the altar's stand-in too, when it can't be shown)
        static bool TabletOn { get { return SpellMakerLook == SpellMakerTablet || SpellMakerLook == SpellMakerAltar && !SpellAltar.Available; } }

        // The tablet is shown for this window (SpellName)
        internal static bool TabletFor(object window) { return On && TabletOn && SpellTablet.Has(window); }

        // The spell maker as a tablet read from top to bottom: the spell's name and icon, its effects (a key each, with what
        // it does, the next one Add Effect), a bar for each target and element with its picture and its name, and below
        // them the costs, Buy, New and Exit. The chosen bars are gold and stay half pushed in, those the effects don't
        // allow are greyed. The picture is painted anew when anything on it changes (SpellMakerState); DFU's own buttons are
        // moved onto its keys, and stay there while a dialog of the window's is open over it.
        static class SpellTablet
        {
            static readonly RectInt NameKey = new RectInt(34, 5, 196, 16), IconBox = new RectInt(276, 3, 22, 20);
            static readonly RectInt PreviousKey = new RectInt(262, 5, 11, 16), NextKey = new RectInt(301, 5, 11, 16);
            static readonly RectInt CostBox = new RectInt(5, 135, 185, 58);
            static RectInt SlotRect(int i) { return new RectInt(5, 37 + 30 * i, 137, 29); }
            static RectInt TargetRect(int i) { return new RectInt(146, 37 + 18 * i, 106, 17); }
            static RectInt ElementRect(int i) { return new RectInt(256, 37 + 18 * i, 59, 17); }
            static RectInt ActionRect(int i) { return new RectInt(194 + 41 * i, 135, 39, 58); }

            static readonly SpellMakerState state = new SpellMakerState();
            static readonly PaintedLayouts painted = new PaintedLayouts();
            static bool failed;
            public static void Retry() { failed = false; }
            public static bool Has(object window) { return !failed && window != null && ReferenceEquals(arranged, window); }

            // The window whose components are moved, the pictures DFU gave its choices, its own picture, and the effects' keys,
            // which DFU has no buttons for
            static DaggerfallSpellMakerWindow arranged;
            static readonly Rearranged moved = new Rearranged();
            static readonly Dictionary<Button, Texture2D> covered = new Dictionary<Button, Texture2D>();
            static Texture2D dfuPicture;
            static readonly Button[] slots = new Button[SpellMakerState.Slots];

            // The window as it is now, or null when it can't be made
            public static PictureLayout LayoutFor(UserInterfaceWindow shown)
            {
                DaggerfallSpellMakerWindow window = shown as DaggerfallSpellMakerWindow;
                if (failed || window == null || window.NativePanel == null) return null;
                try
                {
                    state.Read(window);
                    return painted.For(window, state.hash, Make);
                }
                catch (System.Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Spell maker tablet: " + e);
                    failed = true;
                    return null;
                }
            }

            static PictureLayout Make()
            {
                var sunken = new List<RectInt> { IconBox, CostBox };
                var pieces = new List<PicturePiece>();
                System.Action<RectInt, bool, bool> key = (r, live, latched) =>
                {
                    PicturePiece p = live ? PicturePiece.Key(r, 1, r) : PicturePiece.Platform(r, 1);
                    p.latched = latched;
                    pieces.Add(p);
                };
                foreach (RectInt r in new[] { NameKey, PreviousKey, NextKey }) key(r, true, false);
                int free = state.FirstFree;
                for (int i = 0; i < SpellMakerState.Slots; i++)
                    if (state.Filled(i) || i == free) key(SlotRect(i), true, false);
                    else sunken.Add(SlotRect(i));
                for (int i = 0; i < SpellMakerState.Kinds; i++)
                {
                    key(TargetRect(i), state.targets[i], state.target == i);
                    key(ElementRect(i), state.elements[i], state.element == i);
                }
                for (int i = 0; i < 3; i++) key(ActionRect(i), true, false);
                return new PictureLayout
                {
                    img = "the spell maker's tablet " + state.hash, width = 320, height = 200, pieces = pieces.ToArray(), slope = 1, compose = Paint, sunken = sunken.ToArray(),
                };
            }

            static PixelCanvas Paint()
            {
                var c = new PixelCanvas(320, 200);
                c.Stone(new RectInt(0, 0, 320, 200));
                c.Write(8, 10, "NAME", PixelCanvas.Yellow, PixelCanvas.Shadow);
                state.Name(c, NameKey);
                c.Write(238, 10, "ICON", PixelCanvas.Yellow, PixelCanvas.Shadow);
                SpellMakerState.IconArrow(c, PreviousKey, true);
                SpellMakerState.IconArrow(c, NextKey, false);
                c.Stone(IconBox, 0.6f);
                c.Sunken(IconBox);
                c.WriteCentred(73, 27, "EFFECTS", PixelCanvas.Yellow, PixelCanvas.Shadow);
                c.WriteCentred(199, 27, "TARGET", PixelCanvas.Yellow, PixelCanvas.Shadow);
                c.WriteCentred(286, 27, "ELEMENT", PixelCanvas.Yellow, PixelCanvas.Shadow);
                int free = state.FirstFree;
                for (int i = 0; i < SpellMakerState.Slots; i++)
                    if (state.Filled(i) || i == free) state.Effect(c, SlotRect(i), i);
                    else
                    {
                        c.Stone(SlotRect(i), 0.8f);
                        c.Sunken(SlotRect(i));
                    }
                for (int i = 0; i < SpellMakerState.Kinds; i++)
                {
                    state.Bar(c, TargetRect(i), false, i);
                    state.Bar(c, ElementRect(i), true, i);
                }
                state.Costs(c, CostBox);
                for (int i = 0; i < 3; i++) SpellMakerState.Action(c, ActionRect(i), i);
                return c;
            }

            // Every frame the tablet is shown
            public static void Arrange(UserInterfaceWindow shown, PictureLayout with)
            {
                DaggerfallSpellMakerWindow window = shown as DaggerfallSpellMakerWindow;
                if (window == null || with != painted.layout) return;
                // A window opened by a click in another one (the guild's) is on top for a frame before DFU sets it up, which
                // is what makes its buttons and labels
                if (!window.IsSetup) return;
                try
                {
                    if (arranged != window)
                    {
                        Undo();
                        arranged = window;
                        dfuPicture = window.NativePanel.BackgroundTexture;
                        moved.Place(SpellMakerState.Named(window, "nameSpell"), NameKey);
                        moved.Place(SpellMakerState.Named(window, "previousIcon"), PreviousKey);
                        moved.Place(SpellMakerState.Named(window, "nextIcon"), NextKey);
                        moved.Place(SpellMakerState.Icon(window), new RectInt(IconBox.x + 3, IconBox.y + 2, 16, 16));
                        for (int i = 0; i < SpellMakerState.Kinds; i++)
                        {
                            moved.Place(SpellMakerState.Target(window, i), TargetRect(i));
                            moved.Place(SpellMakerState.Element(window, i), ElementRect(i));
                        }
                        for (int i = 0; i < 3; i++) moved.Place(SpellMakerState.Named(window, SpellMakerState.ActionTags[i]), ActionRect(i));
                        moved.Off(SpellMakerState.Named(window, "addEffect"));
                        // Its labels, and the panels with the effects' names, which edit them when clicked
                        foreach (string name in new[] { "tipLabel", "maxSpellPointsLabel", "moneyLabel", "goldCostLabel", "spellPointCostLabel", "spellNameLabel" })
                            moved.Off(LabelField(AccessTools.Field(typeof(DaggerfallSpellMakerWindow), name), window));
                        foreach (string name in new[] { "effect1NameLabel", "effect2NameLabel", "effect3NameLabel" })
                        {
                            TextLabel label = LabelField(AccessTools.Field(typeof(DaggerfallSpellMakerWindow), name), window);
                            if (label != null) moved.Off(label.Parent);
                        }
                        for (int i = 0; i < slots.Length; i++)
                        {
                            int slot = i;
                            RectInt r = SlotRect(i);
                            slots[i] = new Button { Position = new Vector2(r.x, r.y), Size = new Vector2(r.width, r.height) };
                            slots[i].OnMouseClick += (sender, position) => SpellMakerState.PressSlot(window, slot);
                            window.NativePanel.Components.Add(slots[i]);
                        }
                    }
                    // The chosen ones' gold pictures are the tablet's
                    for (int i = 0; i < SpellMakerState.Kinds; i++)
                    {
                        Cover(SpellMakerState.Target(window, i));
                        Cover(SpellMakerState.Element(window, i));
                    }
                    // Under a dialog, which the window is drawn flat behind, the whole picture with its writing
                    painted.Dress(window.NativePanel);
                }
                catch (System.Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Spell maker tablet: " + e);
                    failed = true;
                    Undo();
                }
            }

            static void Cover(Button button)
            {
                if (button.BackgroundTexture == Nothing) return;
                covered[button] = button.BackgroundTexture;
                button.BackgroundTexture = Nothing;
            }

            // The window as DFU has it, once it isn't shown as the tablet any more
            public static void Check()
            {
                if (arranged != null && (failed || !On || !TabletOn)) Undo();
            }

            static void Undo()
            {
                if (arranged == null) return;
                moved.Undo();
                foreach (KeyValuePair<Button, Texture2D> pair in covered)
                    if (pair.Key.BackgroundTexture == Nothing) pair.Key.BackgroundTexture = pair.Value;
                covered.Clear();
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null) arranged.NativePanel.Components.Remove(slots[i]);
                    slots[i] = null;
                }
                if (dfuPicture != null) arranged.NativePanel.BackgroundTexture = dfuPicture;
                dfuPicture = null;
                arranged = null;
            }

            // A choice the effects don't allow, or an effect's place that's empty: no key
            public static bool Dead(UserInterfaceWindow window, Button button)
            {
                if (window != arranged || !Showing) return false;
                for (int i = 0; i < SpellMakerState.Kinds; i++)
                    if (button == SpellMakerState.Target(window, i)) return !state.targets[i];
                    else if (button == SpellMakerState.Element(window, i)) return !state.elements[i];
                for (int i = 0; i < slots.Length; i++)
                    if (button == slots[i]) return !state.Filled(i) && i != state.FirstFree;
                return false;
            }

            // Such a choice is a target or an element (the others are only out of the way)
            public static bool Greyed(UserInterfaceWindow window, Button button)
            {
                for (int i = 0; i < SpellMakerState.Kinds; i++)
                    if (button == SpellMakerState.Target(window, i) || button == SpellMakerState.Element(window, i)) return true;
                return false;
            }

            // (its picture has all of the window's writing)
            public static bool Showing { get { return painted.Shown; } }
        }

        // How much of what's behind it the dark glass hides (DFU's own dim is 0.75 and 0.65, over the world alone)
        const float SpellGlassDark = 0.6f;

        static PictureLayout MakeSpellMakerLayout()
        {
            // Two panes in the frame: a strip along the top and the rest
            PicturePiece frame = PicturePiece.Platform(new RectInt(0, 0, 320, 200), 1, new RectInt(2, 2, 316, 14), new RectInt(2, 17, 316, 180));
            frame.frame = frame.sloped = true;
            var pieces = new List<PicturePiece> { frame };
            // Max SP, Money, Spell Cost and Casting Cost; Spell Name is a button (DFU's covers its right part)
            pieces.Add(PicturePiece.Platform(new RectInt(7, 147, 60, 9), 1));
            pieces.Add(PicturePiece.Platform(new RectInt(7, 156, 60, 9), 1));
            pieces.Add(PicturePiece.Platform(new RectInt(7, 165, 88, 9), 1));
            pieces.Add(PicturePiece.Platform(new RectInt(7, 174, 88, 9), 1));
            pieces.Add(PicturePiece.Key(new RectInt(7, 183, 195, 9), 1, new RectInt(59, 184, 142, 7)));
            // Buy, New and Exit: the words are plates beside their buttons
            foreach (int y in new[] { 150, 167, 183 })
                pieces.Add(PicturePiece.Platform(new RectInt(221, y, 21, 9), 1));
            pieces.Add(PicturePiece.Platform(new RectInt(285, 80, 21, 9), 1));
            // The icon's frame, a window in it
            PicturePiece icon = PicturePiece.Platform(new RectInt(285, 91, 22, 22), 1, new RectInt(287, 93, 18, 18));
            icon.sloped = true;
            pieces.Add(icon);
            // The painted buttons: next and previous icon, Add Effect, Buy, New and Exit, the targets and elements
            // (gold when chosen)
            var painted = new List<RectInt>
            {
                new RectInt(275, 80, 9, 16), new RectInt(275, 96, 9, 16), new RectInt(244, 114, 28, 28),
                new RectInt(244, 147, 24, 16), new RectInt(244, 163, 24, 16), new RectInt(244, 179, 24, 16),
            };
            for (int k = 0; k < 5; k++)
            {
                painted.Add(new RectInt(275, 114 + 16 * k, 24, 16));
                painted.Add(new RectInt(299, 114 + 16 * k, 16, 16));
            }
            foreach (RectInt r in painted)
            {
                PicturePiece key = PicturePiece.Key(r, 1, r);
                key.painting = true;
                pieces.Add(key);
            }
            return new PictureLayout
            {
                img = "INFO01I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(), plain = painted.ToArray(),
                slope = 1, fillGaps = true, alphaIndex = 12, dark = SpellGlassDark,
            };
        }

        static PictureWindow MakeSpellMakerWindow()
        {
            System.Type t = typeof(DaggerfallSpellMakerWindow);
            var fields = new List<FieldInfo>();
            foreach (string name in new[] { "tipLabel", "maxSpellPointsLabel", "moneyLabel", "goldCostLabel", "spellPointCostLabel", "spellNameLabel" })
                fields.Add(AccessTools.Field(t, name));
            var effects = new List<FieldInfo>();
            foreach (string name in new[] { "effect1NameLabel", "effect2NameLabel", "effect3NameLabel" })
                effects.Add(AccessTools.Field(t, name));
            FieldInfo iconField = AccessTools.Field(t, "selectIconButton");
            PictureLayout layout = MakeSpellMakerLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => ((DaggerfallSpellMakerWindow)w).NativePanel,
                layout = w => (TabletOn ? SpellTablet.LayoutFor(w) : null) ?? layout,
                arrange = SpellTablet.Arrange,
                dead = SpellTablet.Dead,
                greyed = SpellTablet.Greyed,
                labels = w =>
                {
                    var labels = new List<TextLabel>();
                    if (SpellTablet.Showing) return labels;
                    foreach (List<FieldInfo> list in new[] { fields, effects })
                        foreach (FieldInfo f in list)
                        {
                            TextLabel label = LabelField(f, w);
                            if (label != null) labels.Add(label);
                        }
                    return labels;
                },
                centred = (w, label) => false,
                icons = w => new[] { iconField != null ? iconField.GetValue(w) as Panel : null },
                // The icon in its window, and each added effect's name (its panel edits or deletes it)
                touched = w =>
                {
                    var parts = new List<BaseScreenComponent>();
                    if (iconField != null) parts.Add(iconField.GetValue(w) as BaseScreenComponent);
                    foreach (FieldInfo f in effects)
                    {
                        TextLabel label = LabelField(f, w);
                        if (label != null && !string.IsNullOrEmpty(label.Text)) parts.Add(label.Parent);
                    }
                    return parts;
                },
                ground = true,
            };
        }

        // The spinners' places: a row each for duration, chance and magnitude
        static readonly Vector2Int[] SpinnersArt =
        {
            new Vector2Int(64, 94), new Vector2Int(104, 94), new Vector2Int(160, 94),
            new Vector2Int(64, 114), new Vector2Int(104, 114), new Vector2Int(160, 114),
            new Vector2Int(64, 134), new Vector2Int(104, 134), new Vector2Int(144, 134), new Vector2Int(184, 134), new Vector2Int(235, 134),
        };
        // The plates with only writing on them, light grey
        static readonly RectInt[] EditorPlates =
        {
            new RectInt(13, 97, 43, 9), new RectInt(90, 97, 11, 9), new RectInt(135, 97, 19, 9), new RectInt(187, 97, 41, 9),
            new RectInt(13, 117, 32, 9), new RectInt(90, 117, 11, 9), new RectInt(135, 117, 19, 9), new RectInt(187, 117, 41, 9), new RectInt(240, 117, 24, 9),
            new RectInt(13, 137, 49, 9), new RectInt(90, 137, 11, 9), new RectInt(130, 137, 11, 9), new RectInt(170, 137, 11, 9),
            new RectInt(212, 137, 19, 9), new RectInt(263, 137, 41, 9),
        };
        static readonly RectInt EditorExit = new RectInt(281, 94, 24, 16);

        // The effect editor: the frame with the settings, and above it the parchment DFU describes the effect on,
        // lying on the stone (a pixel of its edge off each side, so it's as wide as the frame)
        static PictureLayout MakeEffectEditorLayout()
        {
            PicturePiece frame = PicturePiece.Platform(new RectInt(8, 88, 304, 69), 1, new RectInt(10, 90, 300, 65));
            frame.frame = frame.sloped = true;
            var pieces = new List<PicturePiece> { frame };
            foreach (RectInt r in EditorPlates) pieces.Add(PicturePiece.Platform(r, 1));
            // The cost's box
            pieces.Add(PicturePiece.Platform(new RectInt(267, 114, 38, 16), 1));
            pieces.Add(PicturePiece.Key(EditorExit, 1, EditorExit));
            // Each spinner: a button above and one below its number, all stone while this effect hasn't got it
            foreach (Vector2Int s in SpinnersArt)
            {
                pieces.Add(PicturePiece.Platform(new RectInt(s.x, s.y + 5, 24, 6), 1));
                foreach (int y in new[] { s.y, s.y + 11 })
                {
                    RectInt r = new RectInt(s.x, y, 24, 5);
                    PicturePiece key = PicturePiece.Key(r, 1, r);
                    key.painting = key.platformWhenOff = true;
                    pieces.Add(key);
                }
            }
            var grey = new List<RectInt>(EditorPlates) { EditorExit };
            return new PictureLayout
            {
                img = "MASK05I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(), grey = grey.ToArray(),
                slope = 1, fillGaps = true, alphaIndex = 12, glassIn = new RectInt(11, 91, 298, 63), dark = SpellGlassDark,
                content = new RectInt(8, 19, 304, 138),
            };
        }

        static PictureWindow MakeEffectEditorWindow()
        {
            System.Type t = typeof(DaggerfallEffectSettingsEditorWindow);
            var spinners = new List<FieldInfo>();
            foreach (string name in SpellEffects.SpinnerNames) spinners.Add(AccessTools.Field(t, name));
            FieldInfo value = AccessTools.Field(typeof(UpDownSpinner), "valueLabel"), cost = AccessTools.Field(t, "spellCostLabel");
            PictureLayout layout = MakeEffectEditorLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => ((DaggerfallEffectSettingsEditorWindow)w).NativePanel,
                layout = w => SpellPages.LayoutFor(w) ?? layout,
                arrange = SpellPages.Arrange,
                labels = w =>
                {
                    if (SpellPages.Shows(w)) return SpellPages.Raised(w);
                    var labels = new List<TextLabel>();
                    foreach (FieldInfo f in spinners)
                    {
                        UpDownSpinner spinner = f != null ? f.GetValue(w) as UpDownSpinner : null;
                        TextLabel label = spinner != null && spinner.Enabled ? LabelField(value, spinner) : null;
                        if (label != null) labels.Add(label);
                    }
                    TextLabel costLabel = LabelField(cost, w);
                    if (costLabel != null) labels.Add(costLabel);
                    return labels;
                },
                centred = (w, label) => false,
                ground = true,
            };
        }

        // An effect's settings, or the page it's chosen on, are built in 3D over this window: DFU draws the window it opened
        // from under it, which would show in the settings' glass, and for nothing under the page
        internal static bool HidesUnder(UserInterfaceWindow window)
        {
            Panel3D p = instance;
            return p != null && Shown && p.picturePopup && (p.picWindow is DaggerfallEffectSettingsEditorWindow || SpellPages.Shows(p.picWindow)) && window is DaggerfallSpellMakerWindow;
        }
    }

    [HarmonyPatch(typeof(DaggerfallPopupWindow), "Draw")]
    static class WindowUnderGlassPatch
    {
        static bool Prefix(DaggerfallPopupWindow __instance)
        {
            return !Panel3D.HidesUnder(__instance) && !PanelStandIn.HidesWindow(__instance);
        }
    }
}
