using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // The spell's name is written in the book itself (SpellName): a page turns to a spread with the letters on it, a slip
    // each, laid out like a keyboard parted at the fold, five to a row on either page, the digits beside the circle. A hand
    // near the pages points on its own then, and both of them write; the laser does too. The targets, the elements and the
    // effects stay round the orb all the while, and can be pressed. Done or B turns the page back; whatever has been
    // written is the spell's name already.
    partial class SpellAltar
    {
        const int KeyWide = 21, KeyHigh = 17, KeyAcross = 23, KeyDown = 19, KeysAt = 78, FirstKey = 12;
        // How far off the pages a hand begins to point (the player's metres)
        const float WriteReach = 0.1f, WriteBehind = 0.08f, WriteBeside = 0.01f;

        Stone nameSlip, shiftSlip;
        bool caretShown;

        // A key: what it's called in VRKeyboardInput, and what's on it
        Stone Key(Stone page, string key, string says, RectInt r)
        {
            Stone s = Slip(page, "Key " + key + (key == "Space" && page.holder.localPosition.x > 0f ? " Right" : ""), r,
                (c, at) => BookArt.Key(c, at, says, key == "Shift" && SpellName.Shift), () =>
                {
                    if (key == "Shift") SpellName.Shift = !SpellName.Shift;
                    else SpellName.Type(key);
                    nameSlip.dirty = shiftSlip.dirty = true;
                }, false);
            s.key = () => key == "Shift" && SpellName.Shift ? 2 : 1;
            return s;
        }

        void MakeNamePages()
        {
            Stone left = Page(SpellEffects.Step.Name, true, c => BookArt.Rule(c, 12, 26, 84, BookArt.Ink), () => 1);
            // (where the name is on the page before)
            nameSlip = Slip(left, "Written Name", new RectInt(10, 9, 88, 16), (c, r) =>
            {
                BookArt.Slip(c, r, 2, true);
                int at;
                string shown = SpellName.Part(r.width - 14, out at);
                if (shown.Length > 0) c.Inscribe(7, 5, shown, BookArt.Red);
                else c.Inscribe(10, 5, "Its name...", BookArt.Faint);
                if (caretShown)
                    for (int y = 4; y < 12; y++) c.Set(6 + at, y, BookArt.Ink);
            }, SpellName.End, false);
            nameSlip.key = () => { unchecked { return (SpellName.Text.GetHashCode() * 31 + SpellName.Caret) * 2 + (caretShown ? 1 : 0); } };
            for (int i = 0; i < 10; i++)
                Key(left, "D" + (i + 1) % 10, ((i + 1) % 10).ToString(), new RectInt(12 + 17 * (i % 5), 33 + 19 * (i / 5), 15, KeyHigh));

            Stone right = Page(SpellEffects.Step.Name, false, c => BookArt.Flow(c, new List<KeyValuePair<string, Color32>>
            {
                SpellName.ToBuy ? Words("Give it a name, then buy it.", BookArt.Red) : Words("Write its name, letter by letter.", BookArt.Ink),
            }, 10, 32, RightLine), () => SpellName.ToBuy ? 1 : 2);
            Seal(right, "Named", 64, 53, () => "DONE", GreenWax, SpellName.End, true);
            Seal(right, "Not Named", 106, 53, () => SpellName.IsNew ? "BACK" : "UNDO", BlueWax, SpellName.Undo, true);

            string[] rows = { "QWERTYUIOP", "ASDFGHJKL'", "ZXCVBNM,.-" };
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 10; i++)
                {
                    char sign = rows[row][i];
                    string key = sign == '\'' ? "Quote" : sign == ',' ? "Comma" : sign == '.' ? "Period" : sign == '-' ? "Minus" : sign.ToString();
                    Key(i < 5 ? left : right, key, sign.ToString(), new RectInt(FirstKey + KeyAcross * (i % 5), KeysAt + KeyDown * row, KeyWide, KeyHigh));
                }
            const int Two = KeyAcross + KeyWide, Three = 2 * KeyAcross + KeyWide, Last = KeysAt + 3 * KeyDown;
            shiftSlip = Key(left, "Shift", "Shift", new RectInt(FirstKey, Last, Two, KeyHigh));
            Key(left, "Space", "Space", new RectInt(FirstKey + 2 * KeyAcross, Last, Three, KeyHigh));
            Key(right, "Space", "Space", new RectInt(FirstKey, Last, Three, KeyHigh));
            Key(right, "Back", "Erase", new RectInt(FirstKey + 3 * KeyAcross, Last, Two, KeyHigh)).repeats = true;
        }

        void UpdateName()
        {
            if (spread != (int)SpellEffects.Step.Name) return;
            bool caret = Mathf.Repeat(Time.unscaledTime - SpellName.LastTyped, 1f) < 0.55f;
            if (caret == caretShown) return;
            caretShown = caret;
            nameSlip.dirty = true;
        }

        protected override bool PointsBy(VRHand hand, Vector3 tip) { return AutoPoints(hand, tip); }

        // Near the letters: this hand points without grip being held (HandSkeleton shows it)
        internal static bool AutoPoints(VRHand hand, Vector3 tip)
        {
            if (instance == null || instance.grown < 1f || instance.spread != (int)SpellEffects.Step.Name || VRControls.Grip(hand) || PanelGrip.Holding(hand)) return false;
            Vector3 p = instance.book.InverseTransformPoint(tip);
            return Mathf.Abs(p.x) < PageWide + WriteBeside && Mathf.Abs(p.y) < PageHigh / 2f + WriteBeside && p.z > -WriteReach && p.z < WriteBehind;
        }
    }
}
