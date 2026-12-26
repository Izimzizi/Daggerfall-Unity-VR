using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Naming a spell where its name stands, in the mod's own looks of the spell maker, instead of in DFU's input box, which
    // hides all of it: the altar's book turns to a page of letters (SpellAltar.Name.cs), the tablet has the stone keyboard come
    // up below it (StoneKeyboard), its name key the box that's typed in. Nothing else about the window changes meanwhile:
    // everything can still be pressed. What's typed goes straight into DFU's own label, so the spell has it at once, however
    // the naming ends: with Done or Enter, with B, by going on to something else.
    static class SpellName
    {
        // As many as DFU's input box takes
        const int Longest = 31;

        static readonly FieldInfo label = AccessTools.Field(typeof(DaggerfallSpellMakerWindow), "spellNameLabel"), cost = AccessTools.Field(typeof(DaggerfallSpellMakerWindow), "totalGoldCost");

        static DaggerfallSpellMakerWindow window;
        static string before = "";
        static int caret, ended = -1;

        // The next letter is a capital: at the start of each word, until the player says otherwise
        public static bool Shift;
        // It came to this by pressing Buy
        public static bool ToBuy { get; private set; }
        public static bool IsNew { get { return before.Length == 0; } }
        public static float LastTyped { get; private set; }

        static bool Handles(object w) { return label != null && (SpellAltar.Shows(w) || Panel3D.TabletFor(w)); }

        // The spell on top is being named
        public static bool On
        {
            get
            {
                if (window == null) return false;
                DaggerfallUI ui = VRUIInput.TrackedUI;
                if (ui != null && ui.UserInterfaceManager != null && ReferenceEquals(ui.UserInterfaceManager.TopWindow, window) && Handles(window)) return true;
                Close();
                return false;
            }
        }

        public static string Text
        {
            get
            {
                TextLabel l = window != null ? label.GetValue(window) as TextLabel : null;
                return l != null && l.Text != null ? l.Text : "";
            }
            private set
            {
                TextLabel l = window != null ? label.GetValue(window) as TextLabel : null;
                if (l != null) l.Text = value;
            }
        }

        public static int Caret { get { return Mathf.Clamp(caret, 0, Text.Length); } }

        // The name's button: starts it, or ends it when it's on. False: DFU's own box is wanted
        public static bool Toggle(DaggerfallSpellMakerWindow w)
        {
            if (On && ReferenceEquals(window, w))
            {
                SpellEffects.Click();
                End();
                return true;
            }
            if (!Handles(w)) return false;
            SpellEffects.Click();
            Begin(w, false);
            return true;
        }

        // Buy, with everything there but a name: DFU would only say so in a box of its own
        public static bool WantedBy(DaggerfallSpellMakerWindow w)
        {
            if (!Handles(w) || cost == null) return false;
            var state = new SpellMakerState();
            state.Read(w);
            if (state.name.Trim().Length > 0 || state.FirstFree == 0 && !state.Filled(1) && !state.Filled(2)) return false;
            var player = GameManager.Instance.PlayerEntity;
            if (player == null || !player.Items.Contains(ItemGroups.MiscItems, (int)MiscItems.Spellbook) || player.GetGoldAmount() < (int)cost.GetValue(w)) return false;
            SpellEffects.Click();
            Begin(w, true);
            return true;
        }

        static void Begin(DaggerfallSpellMakerWindow w, bool toBuy)
        {
            window = w;
            ToBuy = toBuy;
            before = Text;
            caret = before.Length;
            Typed();
        }

        static void Typed()
        {
            string text = Text;
            Shift = Caret == 0 || text[Caret - 1] == ' ';
            LastTyped = Time.unscaledTime;
        }

        // A key by its name in VRKeyboardInput
        public static void Type(string key)
        {
            if (!On) return;
            string text = Text;
            int at = Caret;
            char sign;
            switch (key)
            {
                case "Enter": End(); return;
                case "Back": if (at > 0) text = text.Remove(--at, 1); break;
                case "Delete": if (at < text.Length) text = text.Remove(at, 1); break;
                case "Left": if (at > 0) at--; break;
                case "Right": if (at < text.Length) at++; break;
                default:
                    if (VRKeyboardInput.TryGetCharacter(key, Shift, out sign)) Write(sign);
                    return;
            }
            Text = text;
            caret = at;
            Typed();
        }

        static void Write(char sign)
        {
            string text = Text;
            int at = Caret;
            if (text.Length >= Longest || sign < ' ' || sign > '~' || sign == ' ' && at == 0) return;
            Text = text.Insert(at, sign.ToString());
            caret = at + 1;
            Typed();
        }

        // The PC's own keyboard writes too, as it does in DFU's box: what it typed since the last frame
        public static void TypeFrom(DaggerfallUI ui)
        {
            if (window == null || !On) return;
            switch (ui.LastKeyCode)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter: End(); return;
                case KeyCode.Backspace: Type("Back"); return;
                case KeyCode.Delete: Type("Delete"); return;
                case KeyCode.LeftArrow: Type("Left"); return;
                case KeyCode.RightArrow: Type("Right"); return;
            }
            if (ui.LastCharacterTyped != '\0') Write(ui.LastCharacterTyped);
        }

        public static void End()
        {
            if (window == null) return;
            Close();
            ended = Time.frameCount;
        }

        static void Close()
        {
            string trimmed = Text.Trim();
            if (trimmed != Text) Text = trimmed;
            window = null;
            ToBuy = false;
        }

        // The name it had when this began
        public static void Undo()
        {
            if (window != null) Text = before;
            End();
        }

        // B ends the naming, not the spell maker
        public static bool TakesBack()
        {
            if (ended == Time.frameCount) return true;
            if (!On) return false;
            End();
            return true;
        }

        // As much of it as fits, with the place that's typed at in it, and how far along that is (pixels)
        public static string Part(int width, out int at)
        {
            string text = Text;
            int now = Caret, from = 0, to = text.Length;
            while (from < now && PixelCanvas.Width(text.Substring(from, now - from)) > width) from++;
            while (to > now && PixelCanvas.Width(text.Substring(from, to - from)) > width) to--;
            at = now > from ? PixelCanvas.Width(text.Substring(from, now - from)) + 1 : 0;
            return text.Substring(from, to - from);
        }
    }

    [HarmonyPatch]
    static class SpellNameButtonPatch
    {
        static MethodBase TargetMethod() { return AccessTools.Method(typeof(DaggerfallSpellMakerWindow), "NameSpellButton_OnMouseClick"); }
        static bool Prepare() { return TargetMethod() != null; }
        static bool Prefix(DaggerfallSpellMakerWindow __instance) { return !SpellName.Toggle(__instance); }
    }

    // Its letters aren't the window's shortcuts meanwhile
    [HarmonyPatch(typeof(DaggerfallUI), "ProcessHotKeySequences")]
    static class SpellNameHotkeyPatch
    {
        static bool Prefix(ref HotkeySequence.HotkeySequenceProcessStatus __result)
        {
            if (!SpellName.On) return true;
            __result = HotkeySequence.HotkeySequenceProcessStatus.NotFound;
            return false;
        }
    }

    [HarmonyPatch]
    static class SpellNameBuyPatch
    {
        static MethodBase TargetMethod() { return AccessTools.Method(typeof(DaggerfallSpellMakerWindow), "BuyButton_OnMouseClick"); }
        static bool Prepare() { return TargetMethod() != null; }
        static bool Prefix(DaggerfallSpellMakerWindow __instance) { return !SpellName.WantedBy(__instance); }
    }
}
