using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The small tablets that ask what to do: the guilds' (join, talk, their service), the shops' (talk, sell or repair),
    // the tavern's, the witches' coven's, the way to travel and the mages' teleport. They're picture windows (Panel3D.Picture):
    // each choice is a key over its whole painted bar, light and dark edges included (122x9 pixels; DFU's buttons are
    // the 120x7 inside them), the bars side by side in a painted sunken frame, and the red Exit a framed button
    // standing on the tablet.
    public partial class Panel3D
    {
        const int ChoiceLeft = 4, ChoiceTop = 4, ChoiceWidth = 122, ChoiceHeight = 9, ChoicesWide = 130;

        // What the painted writing's shadow is on this stone
        static readonly Color32 LetterShadow = new Color32(36, 36, 40, 255);

        static RectInt ChoiceBar(int i) { return new RectInt(ChoiceLeft, ChoiceTop + i * ChoiceHeight, ChoiceWidth, ChoiceHeight); }

        // A red or green button painted in a well inside a raised frame, all of the same make: two pixels of frame, one
        // of well, then the button
        static PicturePiece FramedButton(int x, int y, int width, int height)
        {
            return PicturePiece.Framed(new RectInt(x, y, width, height), new RectInt(x + 2, y + 2, width - 4, height - 4),
                new RectInt(x + 3, y + 3, width - 6, height - 6));
        }

        // A tablet of bars. exit: its Exit's top (0: none, its last bar is the red Goodbye); lettered: a bar with writing
        // painted on it, which a label DFU writes on an empty one is coloured like; greyed: bars that can't be chosen,
        // plain platforms whose grey letters stand where likeImg's yellow ones do
        static PictureLayout MakeChoicesLayout(string img, int height, int bars, int exit, int lettered, string likeImg = null, params int[] greyed)
        {
            var pieces = new List<PicturePiece>();
            // The frame's own sunken edge is a pixel round the bars
            RectInt inside = new RectInt(ChoiceLeft - 1, ChoiceTop - 1, ChoiceWidth + 2, bars * ChoiceHeight + 2);
            const int ExitLeft = 44, ExitWidth = 43, ExitHeight = 15;
            pieces.Add(PicturePiece.Platform(new RectInt(0, 0, ChoicesWide, height), 2,
                exit > 0 ? new[] { new RectInt(ExitLeft, exit, ExitWidth, ExitHeight) } : new RectInt[0], new[] { inside }));
            for (int i = 0; i < bars; i++)
            {
                PicturePiece bar = PicturePiece.Key(ChoiceBar(i), 1);
                bar.platformWhenOff = System.Array.IndexOf(greyed, i) >= 0;
                bar.ownSides = exit == 0 && i == bars - 1;
                pieces.Add(bar);
            }
            if (exit > 0)
            {
                PicturePiece button = FramedButton(ExitLeft, exit, ExitWidth, ExitHeight);
                button.lifted = true;
                pieces.Add(button);
            }
            var layout = new PictureLayout
            {
                img = img, width = ChoicesWide, height = height, pieces = pieces.ToArray(), slope = 1,
                labelLike = ChoiceBar(lettered), labelShadow = LetterShadow, labelDown = 1,
            };
            if (greyed.Length > 0)
            {
                layout.greyedLike = likeImg;
                layout.greyed = new RectInt[greyed.Length];
                for (int i = 0; i < greyed.Length; i++) layout.greyed[i] = ChoiceBar(greyed[i]);
            }
            return layout;
        }

        // The labels DFU writes on a panel's buttons and strips
        static List<TextLabel> LabelsIn(Panel panel)
        {
            var labels = new List<TextLabel>();
            if (panel != null)
                foreach (BaseScreenComponent c in panel.Components)
                {
                    Panel inner = c as Panel;
                    if (inner == null) continue;
                    foreach (BaseScreenComponent on in inner.Components)
                        if (on is TextLabel) labels.Add((TextLabel)on);
                }
            return labels;
        }

        // layout: for a window and its panel; only used while the panel is its picture's size (it's set up, and not a
        // mod's own window)
        static PictureWindow MakePopupWindow(System.Type type, System.Func<UserInterfaceWindow, Panel, PictureLayout> layout,
            System.Func<UserInterfaceWindow, Button, bool> dead = null)
        {
            FieldInfo panelField = AccessTools.Field(type, "mainPanel");
            System.Func<UserInterfaceWindow, Panel> panel = w => panelField != null ? panelField.GetValue(w) as Panel : null;
            return new PictureWindow
            {
                type = type,
                panel = panel,
                layout = w =>
                {
                    Panel p = panel(w);
                    PictureLayout l = p != null ? layout(w, p) : null;
                    return l != null && Mathf.Abs(p.Size.x - l.width) < 0.5f && Mathf.Abs(p.Size.y - l.height) < 0.5f ? l : null;
                },
                labels = w => LabelsIn(panel(w)),
                centred = (w, label) => false,
                dead = dead,
            };
        }

        static PictureWindow MakeGuildWindow()
        {
            System.Type t = typeof(DaggerfallGuildServicePopupWindow);
            FieldInfo joinField = AccessTools.Field(t, "joinButton");
            PictureLayout stranger = MakeChoicesLayout("GILD00I0.IMG", 51, 3, 33, 1);
            // A member's has no Join Guild button, only its grey letters
            PictureLayout member = MakeChoicesLayout("GILD01I0.IMG", 51, 3, 33, 1, "GILD00I0.IMG", 0);
            return MakePopupWindow(t, (w, panel) =>
            {
                Button join = joinField != null ? joinField.GetValue(w) as Button : null;
                return join != null && join.Parent == panel ? stranger : member;
            });
        }

        static PictureWindow MakeChoicesWindow(System.Type type, string img, int height, int bars, int exit, int lettered)
        {
            PictureLayout layout = MakeChoicesLayout(img, height, bars, exit, lettered);
            return MakePopupWindow(type, (w, panel) => layout);
        }

        // On foot, by horse, cart or ship: DFU lays a grey picture over the ways the player hasn't got (MOVE01I0.IMG, the
        // bars alone), whose buttons do nothing
        static PictureWindow MakeTransportWindow()
        {
            System.Type t = typeof(DaggerfallTransportWindow);
            FieldInfo[] ways = { AccessTools.Field(t, "horseButton"), AccessTools.Field(t, "cartButton"), AccessTools.Field(t, "shipButton") };
            var layouts = new PictureLayout[1 << ways.Length];
            return MakePopupWindow(t, (w, panel) =>
            {
                int missing = 0;
                for (int i = 0; i < ways.Length; i++)
                {
                    Button button = ways[i] != null ? ways[i].GetValue(w) as Button : null;
                    if (button != null && button.BackgroundTexture != null) missing |= 1 << i;
                }
                if (layouts[missing] == null)
                {
                    var bars = new List<int>();
                    var patches = new List<FlatPicture.Patch>();
                    for (int i = 0; i < ways.Length; i++)
                    {
                        if ((missing & 1 << i) == 0) continue;
                        RectInt bar = ChoiceBar(i + 1);
                        bars.Add(i + 1);
                        patches.Add(new FlatPicture.Patch { img = "MOVE01I0.IMG", from = new RectInt(0, (i + 1) * ChoiceHeight, bar.width, bar.height), to = bar.position });
                    }
                    PictureLayout layout = MakeChoicesLayout("MOVE00I0.IMG", 60, 4, 42, 0, "MOVE00I0.IMG", bars.ToArray());
                    layout.patches = patches.ToArray();
                    layouts[missing] = layout;
                }
                return layouts[missing];
            },
            (w, button) => button.BackgroundTexture != null);
        }

        // The mages' teleport: a raised strip with the place's name, and a green Yes and a red No, on a plain tablet
        static PictureWindow MakeTeleportWindow()
        {
            PictureLayout layout = new PictureLayout
            {
                img = "TELE00I0.IMG", width = 171, height = 57, slope = 1,
                pieces = new[] { PicturePiece.Platform(new RectInt(4, 14, 163, 10), 1), FramedButton(4, 38, 52, 15), FramedButton(115, 38, 52, 15) },
                // The question's letters
                labelLike = new RectInt(0, 28, 171, 5), labelShadow = LetterShadow,
            };
            return MakePopupWindow(typeof(DaggerfallTeleportPopUp), (w, panel) => layout);
        }

        static PictureWindow[] MakePopupWindows()
        {
            return new[]
            {
                MakeGuildWindow(),
                MakeChoicesWindow(typeof(DaggerfallMerchantRepairPopupWindow), "REPR01I0.IMG", 51, 3, 33, 1),
                MakeChoicesWindow(typeof(DaggerfallMerchantServicePopupWindow), "GNRC01I0.IMG", 42, 2, 24, 0),
                MakeChoicesWindow(typeof(DaggerfallTavernWindow), "TVRN00I0.IMG", 44, 4, 0, 1),
                MakeChoicesWindow(typeof(DaggerfallWitchesCovenPopupWindow), "DAED00I0.IMG", 51, 3, 33, 0),
                MakeTransportWindow(),
                MakeTeleportWindow(),
            };
        }
    }
}
