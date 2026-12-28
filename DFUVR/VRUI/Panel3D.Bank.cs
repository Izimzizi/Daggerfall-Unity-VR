using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The potion maker and the bank, as picture windows (Panel3D.Picture).
    //
    // The potion maker (MASK00I0.IMG, 320x200, the whole screen) is made like the classic spell maker: a stone frame
    // round two panes of glass (palette index 12 is see-through), with its pieces standing in them. Its item slots are
    // painted (28x28, a bevel of one pixel), so they're the layout's platforms rather than tiles at DFU's buttons
    // (PictureLayout.paintedSlots). The items' names are raised under them on the glass.
    //
    // The bank (BANK00I0.IMG, 225x181) is a tablet of raised bars round sunken areas: the four amounts are plates in
    // the top one, each kind of business has its name in one and two framed buttons beside it, and what's typed goes in
    // the bottom one. DFU has no buttons while an amount is typed (nor Repay without a loan): they turn into the stone
    // they're painted as (PicturePiece.off), so they look the same but don't go in. Choosing a house or a ship
    // (BANK01I0.IMG, 225x129) is the same stone: the prices in one sunken area, what's chosen in the other.
    public partial class Panel3D
    {
        static readonly RectInt PotionHeader = new RectInt(16, 20, 140, 9);
        // The slots' columns, three of ingredients and two of the cauldron, and the room each has for its items' names under
        // its slots (first column and width): beside the scroll bar, short of Recipes and Mix, and of the frame
        static readonly int[] PotionSlots = { 16, 72, 128, 221, 277 };
        static readonly Vector2Int[] PotionNames = { new Vector2Int(15, 49), new Vector2Int(66, 49), new Vector2Int(117, 49), new Vector2Int(208, 53), new Vector2Int(263, 53) };
        const int PotionTop = 30, PotionSlot = 28, PotionApart = 38;

        static PictureLayout MakePotionMakerLayout()
        {
            PicturePiece frame = PicturePiece.Platform(new RectInt(0, 0, 320, 200), 1, new RectInt(2, 2, 316, 14), new RectInt(2, 17, 316, 180));
            frame.frame = frame.sloped = true;
            var pieces = new List<PicturePiece>
            {
                frame,
                // Available Ingredients and Mixing Cauldron
                PicturePiece.Platform(PotionHeader, 1),
                PicturePiece.Platform(new RectInt(221, 20, 84, 9), 1),
                // Name, Cost and Gold
                PicturePiece.Platform(new RectInt(6, 183, 141, 9), 1),
                PicturePiece.Platform(new RectInt(147, 183, 63, 9), 1),
                PicturePiece.Platform(new RectInt(210, 183, 74, 9), 1),
                // Recipes, Mix and Exit
                PicturePiece.Key(new RectInt(169, 26, 36, 16), 1, new RectInt(169, 26, 36, 16)),
                PicturePiece.Key(new RectInt(169, 42, 36, 16), 1, new RectInt(169, 42, 36, 16)),
                PicturePiece.Key(new RectInt(290, 178, 24, 16), 1, new RectInt(290, 178, 24, 16)),
            };
            foreach (int x in PotionSlots)
                for (int row = 0; row < 4; row++)
                {
                    PicturePiece slot = PicturePiece.Platform(new RectInt(x, PotionTop + PotionApart * row, PotionSlot, PotionSlot), 1, new RectInt[0], new RectInt[0]);
                    slot.slot = true;
                    pieces.Add(slot);
                }
            return new PictureLayout
            {
                img = "MASK00I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(), slope = 1,
                fillGaps = true, alphaIndex = 12, dark = SpellGlassDark, surfaceSlots = true, paintedSlots = true,
                labelLike = PotionHeader, labelShadow = LetterShadow,
            };
        }

        // How the potion maker looks: a temporary choice for the Debug page. The cauldron is PotionCauldron, and the tablet stands
        // in for it when it can't be shown
        public static int PotionMakerLook = PotionMakerCauldron;
        public const int PotionMakerCauldron = 0, PotionMakerTablet = 1;
        static readonly string[] PotionMakerLooks = { "Cauldron", "Tablet" };
        public static string PotionMakerLookName { get { return PotionMakerLooks[PotionMakerLook]; } }
        public static void StepPotionMakerLook(int step)
        {
            PotionMakerLook = VRSettingsWindow.Cycle(PotionMakerLook, step, PotionMakerLooks.Length);
            // (one that failed gets another try)
            PotionCauldron.Retry();
        }

        static PictureWindow MakePotionMakerWindow()
        {
            System.Type t = typeof(DaggerfallPotionMakerWindow);
            FieldInfo name = AccessTools.Field(t, "nameLabel"), gold = AccessTools.Field(t, "goldLabel");
            FieldInfo[] lists = { AccessTools.Field(t, "ingredientsListScroller"), AccessTools.Field(t, "cauldronListScroller") };
            FieldInfo itemNames = AccessTools.Field(typeof(ItemListScroller), "itemMiscLabels");
            PictureLayout layout = MakePotionMakerLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => ((DaggerfallPotionMakerWindow)w).NativePanel,
                layout = w => layout,
                labels = w =>
                {
                    var labels = new List<TextLabel>();
                    foreach (FieldInfo f in new[] { name, gold })
                    {
                        TextLabel label = LabelField(f, w);
                        if (label != null) labels.Add(label);
                    }
                    foreach (FieldInfo f in lists)
                    {
                        object list = f != null ? f.GetValue(w) : null;
                        TextLabel[] names = list != null && itemNames != null ? itemNames.GetValue(list) as TextLabel[] : null;
                        if (names != null)
                            foreach (TextLabel label in names)
                                if (label != null) labels.Add(label);
                    }
                    return labels;
                },
                centred = (w, label) => false,
                // An item's name: DFU hangs it over its slot's bottom edge, the middle column's lower than the others so that
                // long ones pass each other. These are in one row on the glass between the slots, long ones smaller
                room = (w, label) =>
                {
                    Button button = label.Parent as Button;
                    if (button == null) return null;
                    for (int l = 0; l < lists.Length; l++)
                    {
                        object list = lists[l] != null ? lists[l].GetValue(w) : null;
                        TextLabel[] names = list != null && itemNames != null ? itemNames.GetValue(list) as TextLabel[] : null;
                        int at = names != null ? System.Array.IndexOf(names, label) : -1;
                        if (at < 0) continue;
                        int columns = l == 0 ? 3 : 2, column = (l == 0 ? 0 : 3) + at % columns;
                        Vector2Int across = PotionNames[column];
                        return new KeyValuePair<RectInt, int>(new RectInt(across.x, PotionTop + PotionSlot + PotionApart * (at / columns), across.y, PotionApart - PotionSlot),
                            PotionSlots[column] + PotionSlot / 2);
                    }
                    return null;
                },
                ground = true,
            };
        }

        // A stone button painted in a raised frame: its frame, its well and itself; while DFU has no button there, the
        // frame and the button in it as platforms
        static PicturePiece BankButton(int x, int y)
        {
            PicturePiece button = FramedButton(x, y, 52, 15);
            button.platformWhenOff = true;
            button.off = new[]
            {
                PicturePiece.Platform(button.art, 1, new RectInt[0], new[] { button.well.Value }),
                PicturePiece.Platform(button.button, 1),
            };
            return button;
        }

        // The red Exit, and the house and ship picker's Buy: two pixels of frame and its edge, one of well, the button
        static PicturePiece BankFramed(int x, int y)
        {
            return PicturePiece.Framed(new RectInt(x, y, 39, 19), new RectInt(x + 3, y + 3, 33, 13), new RectInt(x + 4, y + 4, 31, 11));
        }

        static PictureLayout MakeBankLayout()
        {
            // The raised bars run round these (their edge pixels are the slopes): the amounts, each kind of business's
            // name, the buttons, and what's typed
            const int Kinds = 5, First = 54, Apart = 18;
            var holes = new List<RectInt> { new RectInt(3, 11, 219, 42) };
            for (int i = 0; i < Kinds; i++) holes.Add(new RectInt(3, First + Apart * i, 112, 17));
            holes.Add(new RectInt(116, First, 106, 89));
            holes.Add(new RectInt(3, 144, 219, 12));
            // The Exit stands on them, over a hole it's pushed into
            PicturePiece exit = BankFramed(93, 159);
            exit.lifted = true;
            var pieces = new List<PicturePiece> { PicturePiece.Platform(new RectInt(0, 0, 225, 181), 1, new[] { exit.art }, holes.ToArray()) };
            for (int i = 0; i < 4; i++) pieces.Add(PicturePiece.Platform(new RectInt(4, 12 + 10 * i, 217, 10), 1));
            for (int i = 0; i < Kinds; i++)
                foreach (int x in new[] { 117, 169 })
                    pieces.Add(BankButton(x, First + 1 + Apart * i));
            pieces.Add(exit);
            return new PictureLayout
            {
                img = "BANK00I0.IMG", width = 225, height = 181, pieces = pieces.ToArray(), slope = 1,
                labelLike = new RectInt(4, 12, 217, 10), labelShadow = LetterShadow,
            };
        }

        static PictureWindow MakeBankWindow()
        {
            System.Type t = typeof(DaggerfallBankingWindow);
            var fields = new List<FieldInfo>();
            foreach (string name in new[] { "accountAmount", "inventoryAmount", "loanAmountDue", "loanDueBy" })
                fields.Add(AccessTools.Field(t, name));
            PictureLayout layout = MakeBankLayout();
            PictureWindow made = MakePopupWindow(t, (w, panel) => layout);
            made.labels = w =>
            {
                var labels = new List<TextLabel>();
                foreach (FieldInfo f in fields)
                {
                    TextLabel label = LabelField(f, w);
                    if (label != null) labels.Add(label);
                }
                return labels;
            };
            return made;
        }

        static PictureWindow MakeBankPurchaseWindow()
        {
            RectInt up = new RectInt(105, 23, 9, 16), down = new RectInt(105, 87, 9, 16);
            PicturePiece buy = BankFramed(39, 106), exit = BankFramed(150, 106);
            buy.lifted = exit.lifted = true;
            PicturePiece tablet = PicturePiece.Platform(new RectInt(0, 0, 225, 129), 1, new[] { buy.art, exit.art },
                new[] { new RectInt(3, 11, 112, 10), new RectInt(3, 22, 112, 82), new RectInt(116, 11, 106, 93) });
            PicturePiece upKey = PicturePiece.Key(up, 1, up), downKey = PicturePiece.Key(down, 1, down);
            // (their pictures are DFU's, red or green arrows)
            upKey.painting = downKey.painting = true;
            var layout = new PictureLayout
            {
                img = "BANK01I0.IMG", width = 225, height = 129, slope = 1,
                pieces = new[] { tablet, buy, exit, upKey, downKey }, track = new RectInt(105, 39, 9, 48),
            };
            return MakePopupWindow(typeof(DaggerfallBankPurchasePopUp), (w, panel) => layout);
        }
    }
}
