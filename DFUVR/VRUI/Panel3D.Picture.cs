using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Game windows built as the 3D object their picture draws (3D menus on), from a description of the picture's
    // pieces (PictureWindow, PictureLayout): the character sheet, the spellbook, the inventory and the talk window.
    //
    // A layout lists the picture's pieces by their painted bevels' outer edges (art pixels, measured from the
    // picture: DFU's button rects are usually smaller). A platform stands PicturePlatformHeight (a key's
    // ButtonChamfer) above the plate, its bevel a chamfer, with holes down to the plate: straight walls, or a
    // slope over their painted sunken bevel (PictureLayout.slope pixels wide). A key is a button: DFU's button is
    // moved onto its piece (PictureButtons; matched by its exact rect, or by its middle lying in the piece) so the
    // key is as big as its painting; keys in a liftKeys platform's holes stand level with it. Buttons that match
    // no key stay flat (the spellbook's Sort, painted as plain writing). The picture keeps its painting
    // (KeepShading); its writing stands out as voxels (FlatPicture.plain rects aren't writing), each key's riding
    // it, and DFU's labels are drawn as voxels with their drop shadows instead of flat (PictureLabelDrawPatch).
    public partial class Panel3D
    {
        static float PicturePlatformHeight { get { return Surface3D.ButtonChamfer; } }


        // A piece of a picture: a platform (with holes), or a key (a button)
        class PicturePiece
        {
            public RectInt art;
            public bool key;
            // DFU's button rect, to match exactly (else a button whose middle is in art)
            public RectInt? match;
            public RectInt[] holes;
            public int ring;
            // Keys in its holes stand level with it (the character sheet's stat boxes in their column)
            public bool liftKeys;
            // Its holes slope down over their painted sunken bevel (else straight walls)
            public bool sloped;
            // An item slot's tile: raised, its middle a tray while TraySlots is on
            public bool slot;
            // Per hole, when its holes differ (else sloped for all)
            public bool[] holeSloped;

            public bool Sloped(int hole)
            {
                return holeSloped != null ? holeSloped[hole] : sloped;
            }

            // A platform with straight holes (keys, slots) and sloped ones (painted sunken areas)
            public static PicturePiece Platform(RectInt art, int ring, RectInt[] straight, RectInt[] slopedHoles)
            {
                var all = new List<RectInt>(straight);
                all.AddRange(slopedHoles);
                var flags = new bool[all.Count];
                for (int i = straight.Length; i < flags.Length; i++) flags[i] = true;
                return new PicturePiece { art = art, ring = ring, holes = all.ToArray(), holeSloped = flags };
            }
            // Its slope's width (art pixels), when not the layout's
            public int slope;

            // A button painted in a sunken well inside a raised frame (an Exit): a key over the whole frame, built
            // with its well and the button inside (Panel3D.FramedParts, ExitFrame)
            public static PicturePiece Framed(RectInt frame, RectInt well, RectInt button, RectInt? match = null)
            {
                return new PicturePiece { art = frame, ring = 1, key = true, match = match, well = well, button = button };
            }

            // A framed key's well and button (art pixels)
            public RectInt? well;
            public RectInt button;

            // A key whose picture is a painting (the spell maker's purse, its gold target when chosen): none of its
            // yellows are writing
            public bool painting;
            // A key shaped like the grey pixels in its rect, not the rect (the quest log's arrows, on its parchment)
            public bool shaped;
            // A key whose sides are its own picture's edge, not grey stone (the quest log's red Exit)
            public bool ownSides;
            // A key that's a raised platform while DFU has no button there (a spinner this effect hasn't)
            public bool platformWhenOff;
            // The platforms it is then, when they aren't just its rect (a framed button: its frame and itself)
            public PicturePiece[] off;
            // A platform round the whole window: its holes are the window's middle, not windows of its own (ClearGlass)
            public bool frame;
            // A choice that's on: it stays part way down, like a latched switch
            public bool latched;
            // A key standing on the platform round it, a platform's height over the others (a small tablet's Exit)
            public bool lifted;

            public bool InHoles(int x, int y)
            {
                if (holes != null)
                    foreach (RectInt h in holes)
                        if (InArt(h, x, y)) return true;
                return false;
            }

            public static PicturePiece Platform(RectInt art, int ring, params RectInt[] holes)
            {
                return new PicturePiece { art = art, ring = ring, holes = holes };
            }

            public static PicturePiece Key(RectInt art, int ring, RectInt? match = null)
            {
                return new PicturePiece { art = art, ring = ring, key = true, match = match };
            }
        }

        // A picture and its pieces
        class PictureLayout
        {
            public string img;
            public int width, height;
            public PicturePiece[] pieces;
            // Rects whose yellows and reds aren't writing (a gold or red button, a painting)
            public RectInt[] plain;
            // How wide a sloped hole's slope is (art pixels)
            public int slope = 1;
            // The picture's see-through gaps between its pieces are glass, cut through the window's block
            // (FlatPicture.gaps); specks too small for that, and any inside a key, are filled with stone (the
            // biggest piece's)
            public bool fillGaps;
            // Its item slots are raised tiles (or trays, Panel3D.TraySlots), not wells
            public bool surfaceSlots;
            // Its item lists' slots are painted in the picture, and pieces of it (else each is a tile at DFU's button)
            public bool paintedSlots;
            // Its scroll bar's painted track, when that isn't a pixel round DFU's bar (TrackRect)
            public RectInt? track;
            // How FlatPicture reads it (alphaIndex, grey, glassIn there)
            public int alphaIndex;
            public RectInt[] grey;
            public RectInt? glassIn;
            // How dark its glass is, 0 to 1: DFU dims the world behind these windows, whose writing lies on the gaps
            public float dark;
            // The part of the native panel the window fills (art pixels), when its picture leaves the rest empty
            public RectInt? content;
            // A parchment scroll, not a stone tablet (Panel3D.Scroll)
            public bool scroll;
            // Where the picture's writing is that DFU's labels are coloured like (null: on the piece each is on)
            public RectInt? labelLike;
            // Labels are to pass for the picture's own writing: this colour's shadow, as it's painted, and this many
            // pixels lower than DFU puts them (its button moved up onto the whole painted bar)
            public Color32? labelShadow;
            public int labelDown;
            // What's done to the picture first (patches, wipes, greyed there)
            public FlatPicture.Patch[] patches;
            public FlatPicture.Wipe[] wipes;
            public RectInt[] greyed;
            public string greyedLike;
            // A picture the mod paints itself (FlatPicture.compose; img is then only its name), and its parts sunk into
            // the plate, their bevels a pixel wide
            public System.Func<PixelCanvas> compose;
            public RectInt[] sunken;
            FlatPicture made;

            public bool Sunken(int x, int y)
            {
                if (sunken != null)
                    foreach (RectInt r in sunken)
                        if (InArt(r, x, y)) return true;
                return false;
            }

            public FlatPicture Art { get { return made ?? (made = Make()); } }

            // Pieces standing on the plate (not inside another piece)
            public bool OnPlate(PicturePiece piece)
            {
                foreach (PicturePiece other in pieces)
                    if (other != piece && !other.key && other.holes != null)
                        foreach (RectInt h in other.holes)
                            if (Overlaps(h, piece.art)) return false;
                return true;
            }

            // Whether a platform's top is at an art pixel (not one of its holes), of this frame's Platforms (asked for
            // every label and bit of writing each frame, so without an iterator)
            public bool OnPlatform(int x, int y, HashSet<PicturePiece> live)
            {
                foreach (PicturePiece p in pieces)
                {
                    if (!InArt(p.art, x, y) || !IsPlatform(p, live)) continue;
                    if (!p.key || p.off == null)
                    {
                        if (!p.InHoles(x, y)) return true;
                        continue;
                    }
                    foreach (PicturePiece part in p.off)
                        if (InArt(part.art, x, y) && !part.InHoles(x, y)) return true;
                }
                return false;
            }

            // This frame's platforms, those of its key pieces that DFU has no button for included
            public IEnumerable<PicturePiece> Platforms(HashSet<PicturePiece> live)
            {
                foreach (PicturePiece p in pieces)
                {
                    if (!IsPlatform(p, live)) continue;
                    if (p.key && p.off != null)
                        foreach (PicturePiece part in p.off) yield return part;
                    else
                        yield return p;
                }
            }

            public static bool IsPlatform(PicturePiece p, HashSet<PicturePiece> live)
            {
                return !p.key || p.platformWhenOff && !live.Contains(p);
            }

            FlatPicture Make()
            {
                // Only the writing is covered (KeepShading): each piece is an area, so the stone over its letters
                // comes from its own; the pieces inside a platform's holes after it
                var areas = new List<RectInt> { new RectInt(0, 0, width, height) };
                var rings = new List<int> { 0 };
                foreach (PicturePiece p in pieces)
                    if (OnPlate(p)) { areas.Add(p.art); rings.Add(p.ring); }
                foreach (PicturePiece p in pieces)
                    if (!OnPlate(p)) { areas.Add(p.art); rings.Add(p.ring); }
                var sources = new int[areas.Count];
                for (int i = 0; i < sources.Length; i++) sources[i] = -1;
                if (fillGaps)
                {
                    int biggest = 1;
                    for (int i = 1; i < areas.Count; i++)
                        if (areas[i].width * areas[i].height > areas[biggest].width * areas[biggest].height) biggest = i;
                    sources[0] = biggest;
                }
                var art = new FlatPicture(img, width, height, areas.ToArray(), rings.ToArray(), sources);
                art.plain = plain;
                art.fillGaps = fillGaps;
                art.alphaIndex = alphaIndex;
                art.grey = grey;
                art.glassIn = glassIn;
                art.patches = patches;
                art.greyed = greyed;
                art.greyedLike = greyedLike;
                art.wipes = wipes;
                art.compose = compose;
                art.wipeKeeps = (x, y) =>
                {
                    foreach (PicturePiece p in pieces)
                        if (p.key && KeyPixel(p, art, x, y)) return true;
                    return false;
                };
                var keys = new List<RectInt>();
                foreach (PicturePiece p in pieces)
                    if (p.key) keys.Add(p.art);
                art.solid = keys.ToArray();
                return art;
            }
        }

        // A window built from a picture: its type, the panel showing the picture, the layout for the picture it
        // shows, the labels drawn as voxels, and which of them are centred in their parent panel
        class PictureWindow
        {
            public System.Type type;
            public System.Func<UserInterfaceWindow, Panel> panel;
            public System.Func<UserInterfaceWindow, PictureLayout> layout;
            public System.Func<UserInterfaceWindow, List<TextLabel>> labels;
            public System.Func<UserInterfaceWindow, TextLabel, bool> centred;
            // The part of the picture a label is to stay in (art pixels), and the x it's centred on there (may be null, or give
            // none: where DFU has it)
            public System.Func<UserInterfaceWindow, TextLabel, KeyValuePair<RectInt, int>?> room;
            // A box DFU adds on the bare stone with a picture of its own, painted as sunken (may be null), and that
            // picture's size in pixels: sunk into the plate, its painted bevel the slope (PictureInset)
            public System.Func<UserInterfaceWindow, Panel> inset;
            public Vector2 insetArt;
            // Panels DFU lays over the picture with pictures of their own (may be null): shown with their writing
            // covered, the writing as voxels on the piece under them (SkinPanelLetters)
            public System.Func<UserInterfaceWindow, Panel[]> skinned;
            // Panels and buttons whose pictures are icons in the glass (may be null): the spell's, its target's and its
            // element's, in that order (UpdateSpellIcons)
            public System.Func<UserInterfaceWindow, Panel[]> icons;
            // Parts that click but aren't keys (may be null): pressed as a fingertip touches the glass or stone they're
            // on, not pushed through it to the panel's face
            public System.Func<UserInterfaceWindow, IEnumerable<BaseScreenComponent>> touched;
            // The window's panel has a colour of its own under its picture, which the dark glass stands for
            public bool ground;
            // Buttons that do nothing as the window stands (may be null): no keys, and the picture DFU lays over them is
            // part of the layout's (PictureLayout.patches), so it isn't drawn
            public System.Func<UserInterfaceWindow, Button, bool> dead;
            // Which of those show a choice that can't be made, and answer a press all the same (Refused). May be null: all
            public System.Func<UserInterfaceWindow, Button, bool> greyed;
            // Called every frame it's shown, before its buttons are matched (may be null): puts DFU's components where a
            // layout of the mod's own has them (SpellTablet)
            public System.Action<UserInterfaceWindow, PictureLayout> arrange;
        }

        // A press on a greyed button (PictureWindow.dead) of the window that's shown: two knocks in the hand
        internal static void Refused(Vector2 cursor, VRHand hand)
        {
            if (instance == null || !Shown || instance.picWindow == null || instance.picDef == null) return;
            if (instance.OnOffKey(cursor)) { ButtonPressEffect.Refuse(hand); return; }
            if (instance.picDef.dead == null) return;
            foreach (Button button in instance.picDead.Keys)
            {
                if (!button.Enabled || !button.Rectangle.Contains(cursor) || !instance.picDef.dead(instance.picWindow, button)) continue;
                if (instance.picDef.greyed == null || instance.picDef.greyed(instance.picWindow, button)) ButtonPressEffect.Refuse(hand);
                return;
            }
        }

        // On a framed button DFU has turned off, which stands there as stone (PicturePiece.off)
        bool OnOffKey(Vector2 cursor)
        {
            if (!picturePopup || picPanel == null || picLayout == null) return false;
            Rect panel = picPanel.Rectangle;
            float px = panel.width / picLayout.width, py = panel.height / picLayout.height;
            foreach (PicturePiece p in picLayout.pieces)
                if (p.off != null && !livePieces.Contains(p) && ArtRect(panel, px, py, p.art).Contains(cursor)) return true;
            return false;
        }

        static bool Overlaps(RectInt a, RectInt b)
        {
            return a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;
        }

        static TextLabel LabelField(FieldInfo field, object window)
        {
            return field != null ? field.GetValue(window) as TextLabel : null;
        }

        // ---- The character sheet (INFO00I0.IMG, 320x200, the whole screen) ----
        // The info strips (name to encumbrance) and Affiliations, the Skills box with its four buttons in a sunken
        // area, Inventory, Spellbook, Log, History and Exit on the left; the stat column with a box per stat; the
        // paper doll in a frame on the right, its opening sloping down to the picture

        static readonly RectInt SheetExit = new RectInt(50, 179, 39, 19);
        static readonly RectInt PortraitHole = new RectInt(196, 6, 116, 188);

        static PictureLayout MakeSheetLayout()
        {
            var pieces = new List<PicturePiece>
            {
                PicturePiece.Key(new RectInt(2, 1, 132, 11), 2, new RectInt(4, 3, 132, 8)),
                PicturePiece.Platform(new RectInt(2, 12, 132, 10), 1),
                PicturePiece.Platform(new RectInt(2, 22, 132, 10), 1),
                PicturePiece.Key(new RectInt(2, 32, 132, 10), 1, new RectInt(4, 33, 132, 8)),
                PicturePiece.Key(new RectInt(2, 42, 132, 10), 1, new RectInt(4, 43, 132, 8)),
                PicturePiece.Platform(new RectInt(2, 52, 132, 10), 1),
                PicturePiece.Key(new RectInt(2, 62, 132, 10), 1, new RectInt(4, 63, 128, 8)),
                PicturePiece.Platform(new RectInt(2, 72, 132, 11), 1),
                PicturePiece.Key(new RectInt(2, 83, 132, 10), 1, new RectInt(3, 84, 130, 8)),
            };
            PicturePiece skills = PicturePiece.Platform(new RectInt(2, 93, 132, 57), 2, new RectInt(8, 103, 121, 44));
            skills.sloped = true;
            pieces.Add(skills);
            PicturePiece frame = PicturePiece.Platform(new RectInt(192, 1, 125, 198), 2, PortraitHole);
            frame.sloped = true;
            pieces.Add(frame);
            for (int k = 0; k < 4; k++)
                pieces.Add(PicturePiece.Key(new RectInt(10, 105 + 10 * k, 117, 10), 1, new RectInt(11, 106 + 10 * k, 115, 8)));
            var cells = new RectInt[8];
            for (int i = 0; i < 8; i++)
                cells[i] = new RectInt(140, 5 + 24 * i, 30, 22);
            PicturePiece column = PicturePiece.Platform(new RectInt(136, 1, 38, 198), 2, cells);
            column.liftKeys = true;
            pieces.Add(column);
            for (int i = 0; i < 8; i++)
                pieces.Add(PicturePiece.Key(cells[i], 1, new RectInt(141, 6 + 24 * i, 28, 20)));
            pieces.Add(PicturePiece.Key(new RectInt(1, 150, 67, 14), 2, new RectInt(3, 151, 65, 12)));
            pieces.Add(PicturePiece.Key(new RectInt(68, 150, 66, 14), 2, new RectInt(69, 151, 65, 12)));
            pieces.Add(PicturePiece.Key(new RectInt(1, 164, 67, 14), 2, new RectInt(3, 165, 65, 12)));
            pieces.Add(PicturePiece.Key(new RectInt(68, 164, 66, 14), 2, new RectInt(69, 165, 65, 12)));
            // Exit: a gold button in a groove round it, inside its frame
            pieces.Add(PicturePiece.Framed(SheetExit, new RectInt(53, 182, 33, 13), new RectInt(54, 183, 31, 11), SheetExit));
            return new PictureLayout
            {
                img = "INFO00I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(),
                plain = new[] { SheetExit, PortraitHole }, slope = 2,
            };
        }

        static readonly string[] SheetLabelNames =
        {
            "nameLabel", "raceLabel", "classLabel", "levelLabel", "goldLabel", "fatigueLabel", "healthLabel", "encumbranceLabel",
        };

        static PictureWindow MakeSheetWindow()
        {
            System.Type t = typeof(DaggerfallCharacterSheetWindow);
            var fields = new List<FieldInfo>();
            foreach (string name in SheetLabelNames) fields.Add(AccessTools.Field(t, name));
            FieldInfo statsField = AccessTools.Field(t, "statLabels");
            PictureLayout layout = MakeSheetLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => ((DaggerfallCharacterSheetWindow)w).NativePanel,
                layout = w => layout,
                labels = w =>
                {
                    var labels = new List<TextLabel>();
                    foreach (FieldInfo f in fields)
                    {
                        TextLabel label = LabelField(f, w);
                        if (label != null) labels.Add(label);
                    }
                    TextLabel[] stats = statsField != null ? statsField.GetValue(w) as TextLabel[] : null;
                    if (stats != null) labels.AddRange(stats);
                    return labels;
                },
                // The stats are centred in their boxes (their panels), whatever their labels' rects say
                centred = (w, label) =>
                {
                    TextLabel[] stats = statsField != null ? statsField.GetValue(w) as TextLabel[] : null;
                    return stats != null && System.Array.IndexOf(stats, label) >= 0;
                },
            };
        }

        // ---- The spellbook (SPBK00I0.IMG, or SPBK01I0.IMG when buying; 259x164 at native 23,18) ----
        // The spell list's panel with its sunken list area, the scroll column's arrows, a strip along the top, the
        // three icon boxes and three effect panels (each with a sunken opening), and the bottom bar's sections with
        // a sunken well round each button; Exit stands alone. Black between the pieces is the window's gaps

        static readonly RectInt SpellExit = new RectInt(216, 149, 43, 15);

        static PictureLayout MakeSpellbookLayout(bool buying)
        {
            var pieces = new List<PicturePiece>
            {
                PicturePiece.Platform(new RectInt(0, 0, 120, 148), 1, new RectInt(3, 11, 114, 134)),
                PicturePiece.Platform(new RectInt(121, 0, 138, 9), 1),
                PicturePiece.Key(new RectInt(121, 11, 9, 16), 1),
                PicturePiece.Key(new RectInt(121, 132, 9, 16), 1),
                PicturePiece.Platform(new RectInt(146, 11, 22, 22), 1, new RectInt(148, 13, 18, 18)),
                PicturePiece.Platform(new RectInt(179, 11, 30, 22), 1, new RectInt(181, 13, 26, 18)),
                PicturePiece.Platform(new RectInt(220, 11, 22, 22), 1, new RectInt(222, 13, 18, 18)),
                PicturePiece.Platform(new RectInt(134, 36, 125, 36), 1, new RectInt(137, 39, 119, 30)),
                PicturePiece.Platform(new RectInt(134, 74, 125, 36), 1, new RectInt(137, 77, 119, 30)),
                PicturePiece.Platform(new RectInt(134, 112, 125, 36), 1, new RectInt(137, 115, 119, 30)),
                // Delete or Buy, in its well
                PicturePiece.Platform(new RectInt(0, 149, buying ? 43 : 45, 15), 1, new RectInt(2, 151, buying ? 38 : 40, 11)),
                PicturePiece.Key(new RectInt(3, 152, buying ? 36 : 38, 9), 1),
            };
            // Exit: its button in a well inside its frame
            pieces.Add(PicturePiece.Framed(SpellExit, new RectInt(218, 151, 39, 11), new RectInt(219, 152, 37, 9)));
            if (buying)
                pieces.Add(PicturePiece.Platform(new RectInt(45, 149, 128, 15), 1));
            else
            {
                // Up and Down in their wells; Sort between them is only writing
                pieces.Add(PicturePiece.Platform(new RectInt(45, 149, 128, 15), 1, new RectInt(47, 151, 40, 11), new RectInt(131, 151, 40, 11)));
                pieces.Add(PicturePiece.Key(new RectInt(48, 152, 38, 9), 1));
                pieces.Add(PicturePiece.Key(new RectInt(132, 152, 38, 9), 1));
            }
            foreach (PicturePiece p in pieces)
                if (!p.key) p.sloped = p.holes != null && p.holes.Length > 0;
            return new PictureLayout
            {
                img = buying ? "SPBK01I0.IMG" : "SPBK00I0.IMG", width = 259, height = 164, pieces = pieces.ToArray(),
                plain = new[] { SpellExit }, slope = 1, fillGaps = true,
            };
        }

        static PictureWindow MakeSpellbookWindow()
        {
            System.Type t = typeof(DaggerfallSpellBookWindow);
            FieldInfo panelField = AccessTools.Field(t, "mainPanel");
            FieldInfo buyField = AccessTools.Field(t, "buyMode");
            var fields = new List<FieldInfo>();
            foreach (string name in new[] { "spellNameLabel", "spellPointsLabel", "spellCostLabel", "goldLabel" })
                fields.Add(AccessTools.Field(t, name));
            FieldInfo effectsField = AccessTools.Field(t, "spellEffectLabels");
            var iconFields = new List<FieldInfo>();
            foreach (string name in new[] { "spellIconPanel", "spellTargetIconPanel", "spellElementIconPanel" })
                iconFields.Add(AccessTools.Field(t, name));
            PictureLayout normal = MakeSpellbookLayout(false), buying = MakeSpellbookLayout(true);
            return new PictureWindow
            {
                type = t,
                panel = w => panelField != null ? panelField.GetValue(w) as Panel : null,
                layout = w => buyField != null && (bool)buyField.GetValue(w) ? buying : normal,
                labels = w =>
                {
                    var labels = new List<TextLabel>();
                    foreach (FieldInfo f in fields)
                    {
                        TextLabel label = LabelField(f, w);
                        if (label != null) labels.Add(label);
                    }
                    TextLabel[] effects = effectsField != null ? effectsField.GetValue(w) as TextLabel[] : null;
                    if (effects != null)
                        foreach (TextLabel label in effects)
                            if (label != null) labels.Add(label);
                    return labels;
                },
                centred = (w, label) => false,
                icons = w =>
                {
                    var icons = new Panel[iconFields.Count];
                    for (int i = 0; i < icons.Length; i++) icons[i] = iconFields[i] != null ? iconFields[i].GetValue(w) as Panel : null;
                    return icons;
                },
                // The spell's icon opens the icon picker
                touched = w => iconFields[0] != null ? new[] { iconFields[0].GetValue(w) as BaseScreenComponent } : new BaseScreenComponent[0],
            };
        }

        // ---- The inventory (INVE00I0.IMG, 320x200, the whole screen) ----
        // A mosaic of stone tiles lit from the top right, each a platform: the accessory cells (each a slot; the
        // names between them lie on the plate), the paper doll's tile round its sunken picture, the
        // two target tiles and the action column (Wagon to Gold, a groove round each button, the button level with
        // it). The four tabs are keys; Exit is a red button in its groove inside its frame. The tabs' and action
        // buttons' pictures are DFU's (a gold copy when chosen): shown with their writing covered (PictureSkin),
        // the writing as voxels on the key. Item lists and scroll bars are built as in any window. Only the
        // inventory itself: the trade window (a subclass) has its own picture

        static readonly RectInt InventoryExit = new RectInt(222, 178, 39, 22);
        static readonly RectInt DollHole = new RectInt(48, 12, 113, 186);
        static readonly RectInt[] InventoryTabs =
        {
            new RectInt(0, 0, 92, 10), new RectInt(93, 0, 69, 10), new RectInt(163, 0, 91, 10), new RectInt(255, 0, 65, 10),
        };
        // Wagon, Info, Equip, Remove, Use, Gold
        static readonly int[] InventoryActionRows = { 14, 36, 58, 80, 103, 126 };

        // The item slots are tiles, raised as painted (or trays, TraySlots): the accessory cells, and
        // each item list slot where DFU shows it (PictureSlotTiles)
        static PictureLayout MakeInventoryLayout()
        {
            var none = new RectInt[0];
            var pieces = new List<PicturePiece>();
            foreach (RectInt tab in InventoryTabs)
                pieces.Add(PicturePiece.Key(tab, 1, tab));
            for (int k = 0; k < 6; k++)
                foreach (int x in new[] { 0, 23 })
                {
                    PicturePiece cell = PicturePiece.Platform(new RectInt(x, 10 + 31 * k, 23, 22), 1, none, none);
                    cell.slot = true;
                    pieces.Add(cell);
                }
            pieces.Add(PicturePiece.Platform(new RectInt(46, 10, 117, 190), 1, none, new[] { DollHole }));
            pieces.Add(PicturePiece.Platform(new RectInt(163, 10, 59, 38), 1, none, none));
            pieces.Add(PicturePiece.Platform(new RectInt(261, 10, 59, 38), 1, none, none));
            var grooves = new RectInt[InventoryActionRows.Length];
            for (int i = 0; i < grooves.Length; i++)
            {
                var button = new RectInt(226, InventoryActionRows[i], 31, 14);
                grooves[i] = new RectInt(button.x - 1, button.y - 1, button.width + 2, button.height + 2);
                pieces.Add(PicturePiece.Key(button, 1, button));
            }
            pieces.Add(PicturePiece.Platform(new RectInt(222, 10, 39, 134), 1, grooves, none));
            pieces.Add(PicturePiece.Framed(InventoryExit, new RectInt(225, 181, 33, 16), new RectInt(226, 182, 31, 14), InventoryExit));
            return new PictureLayout
            {
                img = "INVE00I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(),
                plain = new[] { InventoryExit, DollHole }, slope = 1, surfaceSlots = true,
            };
        }

        static PictureWindow MakeInventoryWindow()
        {
            System.Type t = typeof(DaggerfallInventoryWindow);
            var fields = new List<FieldInfo> { AccessTools.Field(t, "localTargetIconLabel"), AccessTools.Field(t, "remoteTargetIconLabel") };
            // The item info box between Gold and Exit isn't in the inventory's picture: DFU lays a piece of the item
            // maker's (ITEM00I0.IMG, 50x37) there, at (223, 145) 37x32, dark along the top and right: sunken
            FieldInfo infoBox = AccessTools.Field(t, "itemInfoPanel");
            PictureLayout layout = MakeInventoryLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => ((DaggerfallInventoryWindow)w).NativePanel,
                layout = w => w.GetType() == t ? layout : null,
                labels = w =>
                {
                    var labels = new List<TextLabel>();
                    foreach (FieldInfo f in fields)
                    {
                        TextLabel label = LabelField(f, w);
                        if (label != null) labels.Add(label);
                    }
                    return labels;
                },
                centred = (w, label) => false,
                inset = w => infoBox != null ? infoBox.GetValue(w) as Panel : null, insetArt = new Vector2(50f, 37f),
            };
        }

        // ---- The talk window (TALK01I0.IMG, 320x200, the whole screen) ----
        // Three stone tiles lit from the top right, each a platform with its sunken areas cut in: the left one
        // with the six buttons in it and the topic list (Okay standing in it), the top right with what you say
        // and the tone box, the bottom right with the portrait, the conversation, Copy To Logbook and the red
        // Goodbye. Tell Me About, Where Is and the four categories are keys whose pictures DFU swaps (lit, gold or
        // greyed): shown with their writing covered (PictureSkin), the writing as voxels on the key. The tone
        // squares, arrows and scroll bars are on DFU's native panel, built as in any window

        static readonly RectInt TalkPortrait = new RectInt(118, 64, 66, 66);
        static readonly RectInt TalkGoodbye = new RectInt(118, 183, 67, 10);
        static readonly RectInt TalkCopy = new RectInt(118, 158, 67, 18);
        static readonly RectInt TalkOkay = new RectInt(4, 186, 107, 10);
        static readonly RectInt[] TalkButtons =
        {
            new RectInt(4, 4, 107, 10), new RectInt(4, 14, 107, 10), new RectInt(4, 26, 107, 10),
            new RectInt(4, 36, 107, 10), new RectInt(4, 46, 107, 10), new RectInt(4, 56, 107, 10),
        };

        static PictureLayout MakeTalkLayout()
        {
            var none = new RectInt[0];
            var pieces = new List<PicturePiece>
            {
                PicturePiece.Platform(new RectInt(0, 0, 115, 200), 1, TalkButtons, new[] { new RectInt(3, 68, 109, 129) }),
                PicturePiece.Platform(new RectInt(115, 0, 205, 50), 1, none, new[] { new RectInt(122, 7, 126, 40), new RectInt(254, 15, 59, 32) }),
                PicturePiece.Platform(new RectInt(115, 50, 205, 150), 1, new[] { TalkCopy, TalkGoodbye },
                    new[] { TalkPortrait, new RectInt(187, 63, 126, 130) }),
            };
            foreach (RectInt r in TalkButtons)
                pieces.Add(PicturePiece.Key(r, 1, r));
            pieces.Add(PicturePiece.Key(TalkCopy, 1, TalkCopy));
            pieces.Add(PicturePiece.Key(TalkGoodbye, 1, TalkGoodbye));
            pieces.Add(PicturePiece.Key(TalkOkay, 1, TalkOkay));
            return new PictureLayout
            {
                img = "TALK01I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(),
                plain = new[] { TalkPortrait }, slope = 1,
            };
        }

        static PictureWindow MakeTalkWindow()
        {
            System.Type t = typeof(DaggerfallTalkWindow);
            FieldInfo panelField = AccessTools.Field(t, "mainPanel");
            PictureLayout layout = MakeTalkLayout();
            return new PictureWindow
            {
                type = t,
                panel = w => panelField != null ? panelField.GetValue(w) as Panel : null,
                layout = w => layout,
                // Everything DFU writes here stays flat, in its own font: the conversation, what you say and the name.
                // Only the picture's own writing is raised
                labels = w => new List<TextLabel>(),
                centred = (w, label) => false,
            };
        }

        // ---- The automaps (AMAP00I0.IMG, 320x200, the whole screen; the dungeon and interior map and the exterior one) ----
        // The map is drawn over the top (1,1 318x169), on the plate. Below it a bar of stone tiles lit from the top
        // left: the compass's tile, then the buttons, each a tile of its own (grooves between their groups), and the
        // red Exit in its groove inside its frame; under the bar a strip, where the interior map writes what's
        // pointed at (flat, DFU's font) and the exterior map lays its legend (TOWN00I0.IMG), whose writing is raised
        // (PictureWindow.skinned). The buttons' yellow arrows stand out like writing; the grid button's picture is
        // DFU's (2D or 3D grid)

        static readonly RectInt AutomapExit = new RectInt(281, 171, 39, 18);
        static readonly int[] AutomapButtonX = { 105, 126, 149, 170, 193, 214, 237, 258 };

        static PictureLayout MakeAutomapLayout()
        {
            var pieces = new List<PicturePiece>
            {
                PicturePiece.Platform(new RectInt(0, 171, 78, 19), 1),
                PicturePiece.Platform(new RectInt(0, 190, 320, 10), 1),
                PicturePiece.Key(new RectInt(78, 171, 27, 19), 1, new RectInt(78, 171, 27, 19)),
            };
            foreach (int x in AutomapButtonX)
                pieces.Add(PicturePiece.Key(new RectInt(x, 171, 21, 19), 1, new RectInt(x, 171, 21, 19)));
            pieces.Add(PicturePiece.Framed(AutomapExit, new RectInt(284, 174, 33, 12), new RectInt(285, 175, 31, 10), new RectInt(281, 171, 28, 19)));
            return new PictureLayout
            {
                img = "AMAP00I0.IMG", width = 320, height = 200, pieces = pieces.ToArray(),
                plain = new[] { AutomapExit }, slope = 1,
            };
        }

        static PictureWindow MakeAutomapWindow(System.Type t, PictureLayout layout, string captionField)
        {
            FieldInfo caption = captionField != null ? AccessTools.Field(t, captionField) : null;
            return new PictureWindow
            {
                type = t,
                panel = w => { DaggerfallBaseWindow b = w as DaggerfallBaseWindow; return b != null ? b.NativePanel : null; },
                layout = w => layout,
                // What the interior map writes under the bar stays flat, in DFU's font
                labels = w => new List<TextLabel>(),
                centred = (w, label) => false,
                skinned = caption == null ? (System.Func<UserInterfaceWindow, Panel[]>)null : w =>
                {
                    Panel p = caption.GetValue(w) as Panel;
                    return p != null ? new[] { p } : new Panel[0];
                },
            };
        }

        static PictureWindow[] pictureWindowsMade;
        static PictureWindow[] PictureWindows
        {
            get
            {
                if (pictureWindowsMade == null)
                {
                    PictureLayout automap = MakeAutomapLayout();
                    var made = new List<PictureWindow>
                    {
                        MakeSheetWindow(), MakeSpellbookWindow(), MakeInventoryWindow(), MakeTalkWindow(),
                        MakeAutomapWindow(typeof(DaggerfallAutomapWindow), automap, null),
                        MakeAutomapWindow(typeof(DaggerfallExteriorAutomapWindow), automap, "panelCaption"),
                        MakeQuestLogWindow(), MakeHistoryWindow(), MakeSpellMakerWindow(), MakeEffectEditorWindow(), MakeEffectPickerWindow(), MakeIconPickerWindow(),
                    };
                    made.Add(MakePotionMakerWindow());
                    made.Add(MakeBankWindow());
                    made.Add(MakeBankPurchaseWindow());
                    made.AddRange(MakePopupWindows());
                    pictureWindowsMade = made.ToArray();
                }
                return pictureWindowsMade;
            }
        }

        // ---- Building them ----

        // The shown picture window: its description, window, layout and panel, and DFU's picture it replaced
        PictureWindow picDef;
        UserInterfaceWindow picWindow;
        PictureLayout picLayout;
        Panel picPanel;
        Texture2D picOriginal;
        // The panel's own colour under it, taken off while its glass stands for it (PictureWindow.ground)
        Color? picGround;
        // This frame's key pieces with a button (the others may be platforms: PicturePiece.platformWhenOff)
        readonly HashSet<PicturePiece> livePieces = new HashSet<PicturePiece>();
        // Platforms standing in another's hole, with their own holes (root space)
        class Island
        {
            public Rect rect;
            public List<Rect> holes;
        }
        readonly List<Island> islands = new List<Island>();
        // Parts pressed at the plate's surface this frame (layout pixels, PictureWindow.touched)
        readonly List<Rect> touchRects = new List<Rect>();
        Voxels picText;
        readonly Dictionary<int, Key> picSlopes = new Dictionary<int, Key>();
        readonly List<Key> picPlatforms = new List<Key>();
        readonly Dictionary<Button, Voxels> picKeyText = new Dictionary<Button, Voxels>();
        // DFU's labels as voxels (and their shadows), by label
        readonly Dictionary<TextLabel, Voxels[]> picLabels = new Dictionary<TextLabel, Voxels[]>();
        // Labels drawn as voxels: still enabled, so DFU keeps laying them out, but not drawn (PictureLabelDrawPatch)
        internal static readonly HashSet<TextLabel> pictureHidden = new HashSet<TextLabel>();
        // DFU's buttons moved onto their keys' pieces: where they were, and the piece
        readonly Dictionary<Button, Rect> picMoved = new Dictionary<Button, Rect>();
        readonly Dictionary<Button, PicturePiece> picPieces = new Dictionary<Button, PicturePiece>();
        // Dead buttons (PictureWindow.dead) and the pictures they had
        readonly Dictionary<Button, Texture2D> picDead = new Dictionary<Button, Texture2D>();
        static Texture2D nothing;
        static Texture2D Nothing
        {
            get
            {
                if (nothing == null)
                {
                    nothing = new Texture2D(1, 1, TextureFormat.ARGB32, false) { name = "DFUVR nothing" };
                    nothing.SetPixel(0, 0, Color.clear);
                    nothing.Apply(false, false);
                }
                return nothing;
            }
        }
        // Where keys are lifted (root space): a liftKeys platform, a lifted key
        readonly List<Rect> picLiftAreas = new List<Rect>();
        // The picture's see-through gaps (root space), cut right through the window's block
        // (StoneBlock.Holes), and filled with a block of glass: panes flush with the plate in front and at the
        // block's back, and its sides at the block's edge, all in the same texture (alpha-blended without writing
        // depth, after the keys, GlassQueue). What DFU draws in the gaps (the spell icons) is drawn again just
        // behind the front pane (IconBehindGlass), so it sits in the glass rather than down on the panel's face
        readonly List<Rect> picHoles = new List<Rect>();
        // Each hole's art rect, the root points of its art top-left and bottom-right corners, and the UI texture's
        // UVs there
        readonly List<RectInt> picHoleArt = new List<RectInt>();
        readonly List<Vector2> picHoleA = new List<Vector2>(), picHoleB = new List<Vector2>();
        readonly List<Vector2> picHoleUVA = new List<Vector2>(), picHoleUVB = new List<Vector2>();
        Key picGlass, picIcons;
        static Material glassMaterial, paneMaterial, iconMaterial;
        // The icons' layer is this far behind the front pane (metres)
        const float IconBehindGlass = 0.001f;
        // A temporary Debug switch: off, the icons' layer is in the middle of the glass block, just in front of
        // the panel's face (IconOnFace, so the panel's own drawing there stays hidden behind it)
        const float IconOnFace = 0.0005f;
        public static bool IconsNearFront = true;
        public static string IconsName { get { return IconsNearFront ? "Behind Front" : "Middle"; } }
        public static void ToggleIcons() { IconsNearFront = !IconsNearFront; }
        // The spellbook's icons (the spell's, its target's and its element's) are drawn from their own pictures
        // rather than the UI texture (SpellIcons), their black ground cut out so the glass shows round them.
        // Daggerfall's own pictures (ICON00I0.IMG, MASK04I0.IMG, dull beside an icon pack's) are drawn this much
        // brighter (a temporary Debug switch, not saved)
        static readonly float[] IconBoosts = { 1f, 1.25f, 1.5f, 1.75f, 2f };
        public static int IconBoost = 2;
        public static string IconBoostName { get { return IconBoost == 0 ? "Off" : "x" + IconBoosts[IconBoost].ToString(System.Globalization.CultureInfo.InvariantCulture); } }
        public static void StepIconBoost(int step) { IconBoost = VRSettingsWindow.Cycle(IconBoost, step, IconBoosts.Length); }
        // A pixel this dark in every channel is the icon's ground
        const float IconBlack = 0.06f;
        static readonly string[] ClassicIconLists = { "spellIcons", "spellTargetIcons", "spellElementIcons" };
        readonly Key[] spellIcons = new Key[3];
        readonly Material[] spellIconMaterials = new Material[3];
        // The icons' panels whose picture and black ground DFU doesn't draw (SpellIconGroundPatch; still drawn
        // otherwise, so their tooltips show); cleared every frame
        internal static readonly HashSet<Panel> SpellIconGrounds = new HashSet<Panel>();
        static readonly Dictionary<Texture2D, Texture2D> cutIcons = new Dictionary<Texture2D, Texture2D>();
        // Their smooth copies (DFArt.SmoothCopy), drawn while DFArt.SmoothOn so the icons don't crawl
        static readonly Dictionary<Texture2D, Texture2D> smoothIcons = new Dictionary<Texture2D, Texture2D>();


        // How the glass looks (a temporary Debug switch, not saved): Streaks, the old tiled sheen; the rest are
        // pixel art painted for the picture's own gaps (a bright rim, a glint in the top-right corner, streaks
        // down the body), so nothing repeats: Smoky, Clear (rim and glints only), Emerald, and Smoky's tinted
        // like gems: Ruby, Sapphire, Amethyst and Amber
        public static int GlassStyle = 1;
        static readonly string[] GlassStyles = { "Streaks", "Smoky", "Clear", "Emerald", "Ruby", "Sapphire", "Amethyst", "Amber" };
        public static string GlassStyleName { get { return GlassStyles[GlassStyle]; } }
        public static void StepGlassStyle(int step) { GlassStyle = VRSettingsWindow.Cycle(GlassStyle, step, GlassStyles.Length); }

        // The window's block's glass sides (StoneBlock.GlassMaterial), in the panes' texture (UpdateGlass)
        static Material GlassMaterial
        {
            get
            {
                if (glassMaterial == null) glassMaterial = new Material(GlassShader) { name = "DFUVR Glass", renderQueue = GlassQueue };
                return glassMaterial;
            }
        }
        // After the panel (3000) and keys (3001), so a key behind glass, like the spellbook's Exit seen from the
        // side, is seen through it; depth-tested without writing depth
        const int GlassQueue = 3002;
        static Shader GlassShader { get { return Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default"); } }
        // The Streaks style's sheen repeats this often (metres)
        const float GlassTile = 0.25f;

        // Before the block is built: the shown picture window's gaps, when they're glass
        void PictureHoles(UserInterfaceWindow window)
        {
            picHoles.Clear();
            picHoleArt.Clear();
            picHoleA.Clear();
            picHoleB.Clear();
            picHoleUVA.Clear();
            picHoleUVB.Clear();
            Panel shown = picturePopup && window == picWindow ? picPanel : null;
            FlatPicture art = picLayout != null ? picLayout.Art : null;
            if (shown != null && shown.Enabled && art != null && art.glass != null)
            {
                Rect panel = shown.Rectangle;
                float px = panel.width / art.width, py = panel.height / art.height;
                foreach (RectInt gap in art.gaps)
                {
                    Rect r = ArtRect(panel, px, py, gap);
                    Vector3 a, b;
                    Vector2 uvA, uvB;
                    if (ToRoot(r.xMin, r.yMin, out a, out uvA) & ToRoot(r.xMax, r.yMax, out b, out uvB))
                    {
                        picHoles.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
                        picHoleArt.Add(gap);
                        picHoleA.Add(a);
                        picHoleB.Add(b);
                        picHoleUVA.Add(uvA);
                        picHoleUVB.Add(uvB);
                    }
                }
            }
            UpdateGlass(art);
        }

        // A pixel-art style's picture of all the gaps, at the art's pixels: the front pane's on the left half, the
        // back pane's (the body only, no rims or glints) on the right
        Texture2D glassArt;
        const int GlassArtPad = 4;
        FlatPicture glassArtFor;
        int glassArtStyle = -1;
        // The block's sides' tint per style
        static readonly Dictionary<int, Texture2D> sideTints = new Dictionary<int, Texture2D>();

        static Texture2D GlassSideTint(int style)
        {
            Texture2D tint;
            if (sideTints.TryGetValue(style, out tint) && tint != null) return tint;
            GlassColours c = ColoursOf(style);
            tint = new Texture2D(4, 4, TextureFormat.ARGB32, false) { name = "DFUVR Glass Side", wrapMode = TextureWrapMode.Repeat };
            Color32[] pixels = new Color32[16];
            for (int i = 0; i < 16; i++) pixels[i] = WithAlpha(c.body, c.bodyAlpha * 2f + 0.04f);
            tint.SetPixels32(pixels);
            tint.Apply(false, true);
            sideTints[style] = tint;
            return tint;
        }

        // Gaps that are windows in a piece (the spellbook's icon boxes): no streaks there, so what's behind shows
        // clearly (rims, glint and reflection kept)
        RectInt[] ClearGlass()
        {
            var clear = new List<RectInt>();
            if (picLayout != null && picLayout.pieces != null)
                foreach (PicturePiece piece in picLayout.pieces)
                    if (!piece.key && !piece.frame && piece.holes != null) clear.AddRange(piece.holes);
            return clear.ToArray();
        }

        void UpdateGlass(FlatPicture art = null)
        {
            if (picHoles.Count == 0)
            {
                if (picGlass != null && picGlass.go.activeSelf) picGlass.go.SetActive(false);
                if (picIcons != null && picIcons.go.activeSelf) picIcons.go.SetActive(false);
                HideSpellIcons();
                return;
            }
            if (paneMaterial == null) paneMaterial = new Material(GlassShader) { name = "DFUVR Glass Panes", renderQueue = GlassQueue };
            if (picGlass == null)
            {
                picGlass = new Key();
                picGlass.go = NewMeshObject("Picture Glass", paneMaterial, out picGlass.mesh);
            }
            if (!picGlass.go.activeSelf) picGlass.go.SetActive(true);
            bool pixelArt = GlassStyle != 0 && art != null;
            if (pixelArt && (glassArt == null || glassArtFor != art || glassArtStyle != GlassStyle))
            {
                if (glassArt != null) Destroy(glassArt);
                glassArt = PaintGlass(art, GlassStyle, ClearGlass(), picLayout != null ? picLayout.dark : 0f);
                glassArtFor = art;
                glassArtStyle = GlassStyle;
            }
            if (!pixelArt && streakTexture == null) streakTexture = GlassTexture();
            paneMaterial.mainTexture = pixelArt ? (Texture)glassArt : streakTexture;
            // The block's sides: the body's tint, the same wherever it's seen from (a picture mapped onto them
            // swam as the panel moved)
            GlassMaterial.mainTexture = pixelArt ? GlassSideTint(GlassStyle) : streakTexture;

            float wide = pixelArt ? art.width * 2 + GlassArtPad : 1f;

            float face = FaceZ();
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            // The back pane first, so the front one blends over it. Each pane's UVs come straight from its gap's
            // art rect: the front's half has the rims and glints, the back's only the body, so the two don't show
            // as doubled rims a slab apart
            for (int pane = 0; pane < 2; pane++)
            {
                float z = pane == 0 ? face + Surface3D.SlabDepth : face - Surface3D.PlateHeight;
                for (int k = 0; k < picHoles.Count; k++)
                {
                    Vector2 a = picHoleA[k], b = picHoleB[k];
                    int v = vertices.Count;
                    vertices.Add(new Vector3(a.x, a.y, z)); vertices.Add(new Vector3(b.x, a.y, z));
                    vertices.Add(new Vector3(b.x, b.y, z)); vertices.Add(new Vector3(a.x, b.y, z));
                    if (pixelArt)
                    {
                        RectInt g = picHoleArt[k];
                        float shift = pane == 0 ? art.width + GlassArtPad : 0f;
                        float u0 = (g.xMin + shift) / wide, u1 = (g.xMax + shift) / wide;
                        float v0 = 1f - g.yMin / (float)art.height, v1 = 1f - g.yMax / (float)art.height;
                        uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u1, v0)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u0, v1));
                    }
                    else
                        for (int i = v; i < v + 4; i++) uvs.Add(new Vector2(vertices[i].x / GlassTile, vertices[i].y / GlassTile));
                    triangles.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
                }
            }
            SetMesh(picGlass.mesh, vertices, uvs, triangles);

            // The icons' layer: the UI texture over each hole, just behind the front pane, writing depth where
            // it's drawn (DFUVR/UIDepth) and drawn before the panel, so the panel's own drawing of them on its face
            // stays hidden behind it
            Texture ui = faceMaterial != null ? faceMaterial.mainTexture : null;
            if (iconMaterial == null) iconMaterial = VRShaders.MenuMaterial("DFUVR Glass Icons", 2998);
            if (ui == null || iconMaterial == null)
            {
                if (picIcons != null && picIcons.go.activeSelf) picIcons.go.SetActive(false);
                HideSpellIcons();
                return;
            }
            iconMaterial.mainTexture = ui;
            if (picIcons == null)
            {
                picIcons = new Key();
                picIcons.go = NewMeshObject("Picture Glass Icons", iconMaterial, out picIcons.mesh);
            }
            if (!picIcons.go.activeSelf) picIcons.go.SetActive(true);
            float iz = IconsNearFront ? face - Mathf.Max(0f, Surface3D.PlateHeight - IconBehindGlass) : face - IconOnFace;
            vertices.Clear(); uvs.Clear(); triangles.Clear();
            for (int k = 0; k < picHoles.Count; k++)
            {
                Vector2 a = picHoleA[k], b = picHoleB[k], ua = picHoleUVA[k], ub = picHoleUVB[k];
                int v = vertices.Count;
                vertices.Add(new Vector3(a.x, a.y, iz)); vertices.Add(new Vector3(b.x, a.y, iz));
                vertices.Add(new Vector3(b.x, b.y, iz)); vertices.Add(new Vector3(a.x, b.y, iz));
                uvs.Add(ua); uvs.Add(new Vector2(ub.x, ua.y)); uvs.Add(ub); uvs.Add(new Vector2(ua.x, ub.y));
                // Facing the viewer (-Z) whichever way the corners run
                bool facing = (b.x - a.x) * (b.y - a.y) > 0f;
                triangles.AddRange(facing ? new[] { v, v + 2, v + 1, v, v + 3, v + 2 } : new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }
            SetMesh(picIcons.mesh, vertices, uvs, triangles);
            UpdateSpellIcons(iz - 0.0001f);
        }

        void HideSpellIcons()
        {
            foreach (Key k in spellIcons)
                if (k != null && k.go.activeSelf) k.go.SetActive(false);
        }

        // The window's icons in the glass (PictureWindow.icons), each a quad of its own picture with the black ground
        // cut out, at z; DFU's drawing of their panels' picture and black ground is hidden (SpellIconGrounds)
        void UpdateSpellIcons(float z)
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (picDef == null || picDef.icons == null || picWindow == null || ui == null) { HideSpellIcons(); return; }
            Panel[] icons = picDef.icons(picWindow);
            SpellIconCollection collection = ui.SpellIconCollection;
            for (int i = 0; i < spellIcons.Length; i++)
            {
                Panel panel = i < icons.Length ? icons[i] : null;
                Texture2D source = panel != null && panel.Enabled ? panel.BackgroundTexture : null;
                Texture2D cut = source != null ? CutOutIcon(source) : null;
                Vector3 a, b;
                Vector2 uvA, uvB;
                Rect r = panel != null ? panel.Rectangle : default(Rect);
                if (cut == null || !(ToRoot(r.xMin, r.yMin, out a, out uvA) & ToRoot(r.xMax, r.yMax, out b, out uvB)))
                {
                    if (spellIcons[i] != null && spellIcons[i].go.activeSelf) spellIcons[i].go.SetActive(false);
                    continue;
                }
                SpellIconGrounds.Add(panel);
                if (spellIconMaterials[i] == null) spellIconMaterials[i] = VRShaders.MenuMaterial("DFUVR Spell Icon", 2999);
                Material material = spellIconMaterials[i];
                if (material == null) continue;
                material.mainTexture = IconPicture(source);
                bool classic = false;
                if (collection != null)
                {
                    var list = AccessTools.Field(typeof(SpellIconCollection), ClassicIconLists[i]).GetValue(collection) as List<Texture2D>;
                    classic = list != null && list.Contains(source);
                }
                float boost = classic ? IconBoosts[IconBoost] : 1f;
                material.color = new Color(boost, boost, boost, 1f);
                if (spellIcons[i] == null)
                {
                    spellIcons[i] = new Key();
                    spellIcons[i].go = NewMeshObject("Spell Icon", material, out spellIcons[i].mesh);
                }
                if (!spellIcons[i].go.activeSelf) spellIcons[i].go.SetActive(true);
                var vertices = new List<Vector3>
                {
                    new Vector3(a.x, a.y, z), new Vector3(b.x, a.y, z), new Vector3(b.x, b.y, z), new Vector3(a.x, b.y, z)
                };
                // a is the picture's top-left corner
                var uvs = new List<Vector2> { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
                bool facing = (b.x - a.x) * (b.y - a.y) > 0f;
                var triangles = new List<int>(facing ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 });
                SetMesh(spellIcons[i].mesh, vertices, uvs, triangles);
            }
        }

        // An icon without its ground, smoothed when the menus' pictures are
        internal static Texture2D IconPicture(Texture2D source)
        {
            Texture2D cut = CutOutIcon(source), smooth;
            return DFArt.SmoothOn && smoothIcons.TryGetValue(source, out smooth) && smooth != null ? smooth : cut;
        }

        // A copy of an icon with its black ground transparent, read back through a render texture (the classic
        // icons are copied on the GPU only, so their own pixels can't be read)
        static Texture2D CutOutIcon(Texture2D source)
        {
            Texture2D cut;
            if (cutIcons.TryGetValue(source, out cut) && cut != null) return cut;
            int w = source.width, h = source.height;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            cut = new Texture2D(w, h, TextureFormat.ARGB32, false) { name = "DFUVR Cut Icon", wrapMode = TextureWrapMode.Clamp, filterMode = source.filterMode };
            cut.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Color32[] pixels = cut.GetPixels32();
            byte black = (byte)(IconBlack * 255f);
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].r <= black && pixels[i].g <= black && pixels[i].b <= black) pixels[i].a = 0;
            cut.SetPixels32(pixels);
            cut.Apply(false, true);
            cutIcons[source] = cut;
            smoothIcons[source] = DFArt.SmoothCopy(pixels, w, h, "DFUVR Cut Icon Smooth", TextureWrapMode.Clamp);
            return cut;
        }

        static void SetMesh(Mesh mesh, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        static Texture2D streakTexture;

        struct GlassColours
        {
            public Color32 body, light, rim, glint;
            public float bodyAlpha, streak, rimAlpha, glintAlpha;
        }

        static GlassColours ColoursOf(int style)
        {
            switch (style)
            {
                case 2: // Clear: almost nothing but faint rims and glints
                    return new GlassColours
                    {
                        body = new Color32(190, 215, 225, 0), light = new Color32(240, 252, 255, 0), rim = new Color32(170, 200, 210, 0),
                        glint = new Color32(255, 255, 255, 0), bodyAlpha = 0.015f, streak = 0.03f, rimAlpha = 0.14f, glintAlpha = 0.25f,
                    };
                case 3: // Emerald, like a gem
                    return new GlassColours
                    {
                        body = new Color32(30, 160, 130, 0), light = new Color32(80, 255, 205, 0), rim = new Color32(40, 200, 160, 0),
                        glint = new Color32(225, 255, 248, 0), bodyAlpha = 0.12f, streak = 0.07f, rimAlpha = 0.25f, glintAlpha = 0.35f,
                    };
                case 4: return Gem(new Color32(200, 40, 60, 0), new Color32(255, 150, 160, 0), new Color32(220, 70, 90, 0), new Color32(255, 235, 238, 0)); // Ruby
                case 5: return Gem(new Color32(40, 90, 210, 0), new Color32(150, 190, 255, 0), new Color32(70, 120, 225, 0), new Color32(235, 242, 255, 0)); // Sapphire
                case 6: return Gem(new Color32(140, 70, 200, 0), new Color32(215, 170, 255, 0), new Color32(165, 105, 220, 0), new Color32(248, 238, 255, 0)); // Amethyst
                case 7: return Gem(new Color32(220, 140, 30, 0), new Color32(255, 215, 130, 0), new Color32(230, 165, 60, 0), new Color32(255, 248, 230, 0)); // Amber
                default: // Smoky
                    return new GlassColours
                    {
                        body = new Color32(165, 195, 205, 0), light = new Color32(235, 250, 255, 0), rim = new Color32(150, 180, 192, 0),
                        glint = new Color32(255, 255, 255, 0), bodyAlpha = 0.05f, streak = 0.05f, rimAlpha = 0.2f, glintAlpha = 0.3f,
                    };
            }
        }

        // Smoky's see-through glass, tinted like a gem
        static GlassColours Gem(Color32 body, Color32 light, Color32 rim, Color32 glint)
        {
            return new GlassColours { body = body, light = light, rim = rim, glint = glint, bodyAlpha = 0.06f, streak = 0.05f, rimAlpha = 0.2f, glintAlpha = 0.3f };
        }

        static Color32 WithAlpha(Color32 c, float a) { c.a = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f); return c; }

        // A see-through colour over black that hides this much of what's behind it
        static Color32 Darkened(Color32 c, float dark)
        {
            float a = c.a / 255f, both = a + dark * (1f - a);
            return both > 0f ? WithAlpha(Scale(c, a / both), both) : c;
        }

        static Color32 Scale(Color32 c, float k)
        {
            return new Color32((byte)Mathf.Clamp(c.r * k, 0f, 255f), (byte)Mathf.Clamp(c.g * k, 0f, 255f), (byte)Mathf.Clamp(c.b * k, 0f, 255f), c.a);
        }

        // A fixed hash of a few ints, 0..1
        static float GlassHash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        // The glass picture for art's gaps in a pixel-art style, at the art's own pixels (smoothed like the other
        // pictures), in two halves: the front pane's, with faint rims (light from the top right, like
        // Daggerfall's art), a glint in the top-right corner and a soft reflection in the bottom-left one over the
        // body's streaks; then the body alone, for the back pane. The pixels round the gaps
        // take their nearest gap pixel's colour, so mipmaps don't fade the gaps' edges. Gaps in clear (a piece's
        // windows) get no streaks
        // dark: how much of what's behind the glass its back pane hides
        static Texture2D PaintGlass(FlatPicture art, int style, RectInt[] clear, float dark)
        {
            int w = art.width, h = art.height, wide = w * 2 + GlassArtPad;
            bool[] glass = new bool[w * h];
            foreach (RectInt g in art.gaps)
                for (int y = Mathf.Max(0, g.yMin); y < Mathf.Min(h, g.yMax); y++)
                    for (int x = Mathf.Max(0, g.xMin); x < Mathf.Min(w, g.xMax); x++)
                        glass[x + y * w] = true;
            System.Func<int, int, bool> isGlass = (x, y) => x >= 0 && y >= 0 && x < w && y < h && glass[x + y * w];
            System.Func<int, int, int, int, int> reach = (x, y, dx, dy) =>
            {
                int n = 1;
                while (n < 12 && isGlass(x + dx * n, y + dy * n)) n++;
                return n;
            };
            GlassColours c = ColoursOf(style);
            Color32[] pixels = new Color32[wide * h];
            bool[] painted = new bool[wide * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!glass[x + y * w]) continue;
                    int left = reach(x, y, -1, 0), right = reach(x, y, 1, 0), up = reach(x, y, 0, -1), down = reach(x, y, 0, 1);
                    bool small = left + right < 7 || up + down < 7;
                    bool plain = false;
                    foreach (RectInt r in clear)
                        if (r.Contains(new Vector2Int(x, y))) { plain = true; break; }
                    // The body: streaks down it, a few columns lighter or darker, each for part of its height
                    float column = GlassHash(x, 7), reachDown = GlassHash(x, 13);
                    float along = up / (float)(up + down);
                    float bodyA = c.bodyAlpha;
                    Color32 bodyColour = c.body;
                    if (plain) { }
                    else if (column < 0.22f && along < 0.35f + reachDown * 0.65f) { bodyColour = Scale(c.light, 0.95f); bodyA += c.streak; }
                    else if (column > 0.8f && along > 0.6f - reachDown * 0.5f) { bodyColour = Scale(c.body, 0.7f); bodyA += c.streak * 0.8f; }
                    Color32 body = WithAlpha(bodyColour, bodyA);
                    // The front: faint rims (top and right brightest), a glint in the top-right corner and a soft
                    // reflection in the bottom-left one over the body
                    Color32 front = body;
                    if (up == 1 || right == 1) front = WithAlpha(c.light, c.rimAlpha);
                    else if (left == 1 || down == 1) front = WithAlpha(c.rim, c.rimAlpha * 0.7f);
                    // (none in a narrow nook between two pieces, where it's a speck)
                    else if (left >= 8 && down >= 8 && up <= 3 && right <= 3 && up + right <= 5) front = WithAlpha(c.glint, c.glintAlpha);
                    else if (!small && left + down <= 6 && left > 1 && down > 1 && (left + down) % 3 != 0)
                        front = WithAlpha(Scale(c.light, 0.95f), bodyA + c.rimAlpha * 0.3f);
                    int row = (h - 1 - y) * wide;
                    pixels[row + x] = front;
                    pixels[row + w + GlassArtPad + x] = dark > 0f ? Darkened(body, dark) : body;
                    painted[row + x] = painted[row + w + GlassArtPad + x] = true;
                }
            // A few pixels of margin round the glass in each half, copied from the nearest glass
            for (int half = 0; half < 2; half++)
            {
                int x0 = half * (w + GlassArtPad), x1 = x0 + w;
                for (int pass = 0; pass < 8; pass++)
                {
                    bool[] next = (bool[])painted.Clone();
                    for (int y = 0; y < h; y++)
                        for (int x = x0; x < x1; x++)
                        {
                            int i = y * wide + x;
                            if (painted[i]) continue;
                            if (x > x0 && painted[i - 1]) { pixels[i] = pixels[i - 1]; next[i] = true; }
                            else if (x + 1 < x1 && painted[i + 1]) { pixels[i] = pixels[i + 1]; next[i] = true; }
                            else if (y > 0 && painted[i - wide]) { pixels[i] = pixels[i - wide]; next[i] = true; }
                            else if (y + 1 < h && painted[i + wide]) { pixels[i] = pixels[i + wide]; next[i] = true; }
                        }
                    painted = next;
                }
            }
            Texture2D smooth = DFArt.SmoothCopy(pixels, wide, h, "DFUVR Glass Art", TextureWrapMode.Clamp);
            if (smooth != null) return smooth;
            Texture2D texture = new Texture2D(wide, h, TextureFormat.ARGB32, false) { name = "DFUVR Glass Art", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Texture2D GlassTexture()
        {
            const int Size = 64;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.ARGB32, true) { name = "DFUVR Glass", wrapMode = TextureWrapMode.Repeat };
            Color32[] pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // Distance across the diagonal bands, 0..1 per tile: a broad soft streak and a thin bright one
                    float t = ((x + y) % Size) / (float)Size;
                    float broad = Mathf.Max(0f, 1f - Mathf.Abs(t - 0.3f) / 0.12f);
                    float thin = Mathf.Max(0f, 1f - Mathf.Abs(t - 0.52f) / 0.025f);
                    float sheen = Mathf.Clamp01(broad * 0.5f + thin);
                    byte a = (byte)(38 + sheen * 70);
                    byte l = (byte)(150 + sheen * 90);
                    pixels[x + y * Size] = new Color32((byte)(l * 0.85f), (byte)(l * 0.95f), l, a);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        // Whether window is built from a picture (its picture loaded); before the keys are built, DFU's buttons
        // are moved onto the pieces they're drawn on
        bool PictureButtons(UserInterfaceWindow window)
        {
            PictureWindow def = null;
            if (window != null)
                foreach (PictureWindow d in PictureWindows)
                    if (d.type.IsInstanceOfType(window)) { def = d; break; }
            Panel panel = def != null ? def.panel(window) : null;
            PictureLayout layout = panel != null ? def.layout(window) : null;
            if (layout == null || !layout.Art.Prepare()) layout = null;
            if (window != picWindow || layout != picLayout || panel != picPanel) RestorePicture();
            if (layout == null) return false;
            picDef = def;
            picWindow = window;
            picLayout = layout;
            picPanel = panel;
            if (def.ground && !picGround.HasValue)
            {
                picGround = panel.BackgroundColor;
                panel.BackgroundColor = Color.clear;
            }
            if (def.arrange != null) def.arrange(window, layout);
            PanelButtons(panel);
            foreach (KeyValuePair<Button, Vector2> pair in panelButtons)
            {
                Button button = pair.Key;
                if (picMoved.ContainsKey(button)) continue;
                if (def.dead != null && def.dead(window, button))
                {
                    if (!picDead.ContainsKey(button)) picDead[button] = button.BackgroundTexture;
                    button.BackgroundTexture = Nothing;
                    continue;
                }
                // Its place in the panel
                Vector2 position = pair.Value + button.Position, middle = position + button.Size / 2f;
                foreach (PicturePiece p in layout.pieces)
                {
                    if (!p.key || picPieces.ContainsValue(p)) continue;
                    if (p.match.HasValue)
                    {
                        RectInt b = p.match.Value;
                        if (Mathf.Abs(position.x - b.x) > 0.5f || Mathf.Abs(position.y - b.y) > 0.5f ||
                            Mathf.Abs(button.Size.x - b.width) > 0.5f || Mathf.Abs(button.Size.y - b.height) > 0.5f) continue;
                    }
                    else if (middle.x < p.art.xMin || middle.x > p.art.xMax || middle.y < p.art.yMin || middle.y > p.art.yMax)
                        continue;
                    picMoved[button] = new Rect(button.Position, button.Size);
                    picPieces[button] = p;
                    button.Position = new Vector2(p.art.x, p.art.y) - pair.Value;
                    button.Size = new Vector2(p.art.width, p.art.height);
                    break;
                }
            }
            if (layout.scroll) SurfaceLift = ScrollShape.PaperFront;
            return true;
        }

        // A panel's buttons and those of its spinners, with where their parent is in it
        readonly List<KeyValuePair<Button, Vector2>> panelButtons = new List<KeyValuePair<Button, Vector2>>();

        void PanelButtons(Panel panel)
        {
            panelButtons.Clear();
            foreach (BaseScreenComponent c in panel.Components)
            {
                Button button = c as Button;
                UpDownSpinner spinner = c as UpDownSpinner;
                if (button != null)
                    panelButtons.Add(new KeyValuePair<Button, Vector2>(button, Vector2.zero));
                else if (spinner != null)
                    foreach (BaseScreenComponent inner in spinner.Components)
                        if (inner is Button) panelButtons.Add(new KeyValuePair<Button, Vector2>((Button)inner, spinner.Position));
            }
        }

        // The part of its native panel a window fills while it's built in 3D (PanelGrab.ContentOf), 0 to 1 from its
        // top left; false for the whole of it
        public static bool TryGetContent(UserInterfaceWindow window, out Rect part)
        {
            part = new Rect(0f, 0f, 1f, 1f);
            if (!On || window == null) return false;
            foreach (PictureWindow d in PictureWindows)
            {
                if (!d.type.IsInstanceOfType(window)) continue;
                PictureLayout layout = d.panel(window) != null ? d.layout(window) : null;
                if (layout == null || !layout.content.HasValue || !layout.Art.Prepare()) return false;
                RectInt c = layout.content.Value;
                part = new Rect(c.x / (float)layout.width, c.y / (float)layout.height, c.width / (float)layout.width, c.height / (float)layout.height);
                return true;
            }
            return false;
        }

        // A key's own shape and sides, in a picture window (PicturePiece.shaped, ownSides)
        PicturePiece PieceOf(Button button)
        {
            PicturePiece p;
            return picturePopup && picPieces.TryGetValue(button, out p) ? p : null;
        }

        // A key that isn't its button's whole rect: DFU's pressed look over it would shade what's round it too
        internal static bool Shaped(Button button)
        {
            PicturePiece p = instance != null && Shown ? instance.PieceOf(button) : null;
            return p != null && p.shaped;
        }

        // A framed key's well and button (layout pixels), in a picture window
        bool PictureFramed(Button button, out Rect well, out Rect inner)
        {
            well = inner = new Rect();
            PicturePiece p;
            if (!picturePopup || picPanel == null || !picPieces.TryGetValue(button, out p) || !p.well.HasValue) return false;
            FlatPicture art = picLayout.Art;
            Rect panel = picPanel.Rectangle;
            float px = panel.width / art.width, py = panel.height / art.height;
            well = ArtRect(panel, px, py, p.well.Value);
            inner = ArtRect(panel, px, py, p.button);
            return true;
        }

        // ---- Keys' own pictures (PictureSkin) ----
        // DFU swaps some buttons' pictures (an inventory tab or action, gold when chosen; the talk window's lit,
        // gold or greyed buttons). A key with one shows a copy with its writing covered with stone from the same
        // picture, and the writing stands out as voxels in the picture's colours. The writing is the picture's
        // own where the skin has yellow there too (one cut from the picture), else its bright yellows and the
        // golds touching them. A greyed skin (no yellow at all) has its writing where the picture has it
        class PictureSkin
        {
            public Texture2D original, flat, colours;
            public bool[] text;
            public int width, height;

            public bool IsText(int x, int y)
            {
                return x >= 0 && y >= 0 && x < width && y < height && text[x + y * width];
            }
        }

        static readonly Dictionary<Texture2D, PictureSkin> skins = new Dictionary<Texture2D, PictureSkin>();
        static readonly Dictionary<Texture2D, PictureSkin> skinFlats = new Dictionary<Texture2D, PictureSkin>();
        // Buttons showing a skin, to put DFU's picture back
        readonly HashSet<Button> picSkinned = new HashSet<Button>();

        // The key's skin, swapped in for DFU's picture; null when the button has no picture of its own
        PictureSkin SkinOf(Button button, RectInt art, FlatPicture picture)
        {
            Texture2D t = button.BackgroundTexture;
            if (t == null) return null;
            PictureSkin skin;
            if (skinFlats.TryGetValue(t, out skin)) return skin;
            if (!skins.TryGetValue(t, out skin))
            {
                if (skins.Count > 256)
                {
                    skins.Clear();
                    skinFlats.Clear();
                }
                skin = MakeSkin(t, art, picture);
                skins[t] = skin;
                if (skin != null) skinFlats[skin.flat] = skin;
            }
            if (skin == null) return null;
            picSkinned.Add(button);
            button.BackgroundTexture = skin.flat;
            return skin;
        }

        internal static Color32[] ReadPixels(Texture2D t)
        {
            if (t.isReadable)
                try { return t.GetPixels32(); }
                catch (System.Exception) { }
            int w = t.width, h = t.height;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(t, rt);
            RenderTexture.active = rt;
            Texture2D copy = new Texture2D(w, h, TextureFormat.ARGB32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Color32[] pixels = copy.GetPixels32();
            Destroy(copy);
            return pixels;
        }

        static bool Bright(Color32 c) { return c.r >= 200 && c.g >= 180 && c.b <= 140; }
        static bool Golden(Color32 c) { return c.r >= 160 && c.g >= 140 && c.b <= 60; }

        // A greyed button's picture has its writing where the window's picture has it: clearly lighter there than
        // just round it
        static bool GreyedWriting(Color32[] pixels, int w, int h, RectInt art, FlatPicture picture)
        {
            float inside = 0f, round = 0f;
            int insideCount = 0, roundCount = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 c = pixels[x + (h - 1 - y) * w];
                    float light = (c.r + c.g + c.b) / 3f;
                    int ax = art.x + x, ay = art.y + y;
                    if (picture.IsText(ax, ay)) { inside += light; insideCount++; }
                    else if (picture.IsText(ax - 1, ay) || picture.IsText(ax + 1, ay) || picture.IsText(ax, ay - 1) || picture.IsText(ax, ay + 1)) { round += light; roundCount++; }
                }
            return insideCount > 0 && roundCount > 0 && inside / insideCount > round / roundCount + 30f;
        }

        // whole: a panel's picture (PictureWindow.skinned), its writing every yellow of it, light or dark (a legend's
        // coloured squares aren't)
        static PictureSkin MakeSkin(Texture2D t, RectInt art, FlatPicture picture, bool whole = false)
        {
            int w = t.width, h = t.height;
            if (w < 4 || h < 4) return null;
            Color32[] original;
            try { original = ReadPixels(t); }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("3D window: can't read a button's picture: " + e.Message);
                return null;
            }
            System.Func<int, int, int> at = (x, y) => x + (h - 1 - y) * w;
            var text = new bool[w * h];

            // The picture's own writing, where the skin is yellow there too
            int total = 0, hits = 0;
            if (w == art.width && h == art.height)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (picture.IsText(art.x + x, art.y + y))
                        {
                            total++;
                            Color32 c = original[at(x, y)];
                            if (c.r >= 160 && c.g >= 140 && c.b <= 210 && c.r - c.b >= 40) hits++;
                        }
            if (whole)
            {
                for (int i = 0; i < original.Length; i++)
                {
                    Color32 c = original[i];
                    int x = i % w, y = h - 1 - i / w;
                    text[x + y * w] = c.a > 0 && c.r >= 90 && c.g >= c.r * 0.75f && c.b <= 110 && c.r - c.b >= 80;
                }
            }
            else if (total > 0 && (hits >= total * 0.9f || (hits == 0 && GreyedWriting(original, w, h, art, picture))))
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        text[x + y * w] = picture.IsText(art.x + x, art.y + y);
            }
            else
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        text[x + y * w] = original[at(x, y)].a > 0 && Bright(original[at(x, y)]);
                // Letters shade from bright to gold down their strokes
                for (int pass = 0; pass < 2; pass++)
                {
                    var grown = (bool[])text.Clone();
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            if (text[x + y * w] || !Golden(original[at(x, y)])) continue;
                            if ((y > 0 && text[x + (y - 1) * w]) || (y < h - 1 && text[x + (y + 1) * w]) ||
                                (x > 0 && text[x - 1 + y * w]) || (x < w - 1 && text[x + 1 + y * w]))
                                grown[x + y * w] = true;
                        }
                    text = grown;
                }
            }

            var skin = new PictureSkin { original = t, text = text, width = w, height = h };
            // Stone to cover the writing with: not the writing, its shadow or the picture's edge
            System.Func<int, int, int, bool> near = (x, y, reach) =>
            {
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                        if ((dx != 0 || dy != 0) && skin.IsText(x + dx, y + dy)) return true;
                return false;
            };
            var clean = new bool[w * h];
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    Color32 c = original[at(x, y)];
                    clean[x + y * w] = !text[x + y * w] && c.a > 0 && !near(x, y, 1) && !(c.r + c.g + c.b < 200 && near(x, y, 2));
                }
            Color32[] pixels = (Color32[])original.Clone();
            System.Random random = new System.Random(11);
            const int Block = 4;
            var need = new List<int>();
            for (int by = 0; by < h; by += Block)
                for (int bx = 0; bx < w; bx += Block)
                {
                    need.Clear();
                    for (int y = by; y < by + Block && y < h; y++)
                        for (int x = bx; x < bx + Block && x < w; x++)
                            if (text[x + y * w]) need.Add(x + y * w);
                    if (need.Count == 0) continue;
                    bool copied = false;
                    for (int attempt = 0; attempt < 2000 && !copied; attempt++)
                    {
                        int dx = random.Next(-w, w), dy = random.Next(-Block, Block + 1);
                        bool fits = true;
                        foreach (int i in need)
                        {
                            int sx = i % w + dx, sy = i / w + dy;
                            if (sx < 0 || sy < 0 || sx >= w || sy >= h || !clean[sx + sy * w]) { fits = false; break; }
                        }
                        if (!fits) continue;
                        foreach (int i in need)
                            pixels[at(i % w, i / w)] = original[at(i % w + dx, i / w + dy)];
                        copied = true;
                    }
                    if (copied) continue;
                    foreach (int i in need)
                    {
                        int y = i / w, from = -1;
                        for (int attempt = 0; attempt < 400 && from < 0; attempt++)
                        {
                            int x = random.Next(w), sy = Mathf.Clamp(y + random.Next(-1, 2), 0, h - 1);
                            if (clean[x + sy * w]) from = x + sy * w;
                        }
                        if (from >= 0) pixels[at(i % w, y)] = original[at(from % w, from / w)];
                    }
                }
            skin.flat = new Texture2D(w, h, TextureFormat.ARGB32, false) { name = "DFUVR skin " + t.name, filterMode = t.filterMode, wrapMode = TextureWrapMode.Clamp };
            skin.flat.SetPixels32(pixels);
            skin.flat.Apply(false, false);
            skin.colours = Banded(original, w, h, null);
            return skin;
        }

        // A skinned key's writing, built on the panel's face and moved out with its key's top
        void SkinKeyLetters(Button button, PictureSkin skin, string signature)
        {
            Key key;
            if (!keys.TryGetValue(button, out key) || key.go == null) return;
            Voxels letters;
            if (!picKeyText.TryGetValue(button, out letters) || letters.go == null)
            {
                letters = NewVoxels("Key Letters", key.go.transform);
                picKeyText[button] = letters;
            }
            letters.go.transform.localPosition = new Vector3(0f, 0f, -key.height);
            signature += "|skin" + skin.flat.GetInstanceID();
            if (letters.signature == signature) return;
            letters.signature = signature;
            Rect r = button.Rectangle;
            float sx = r.width / skin.width, sy = r.height / skin.height, face = FaceZ();
            VoxelBuilder vb = new VoxelBuilder(skin.width, skin.height);
            for (int y = 0; y < skin.height; y++)
                for (int x = 0; x < skin.width; x++)
                    if (skin.IsText(x, y))
                        vb.AddPixel(this, r.x + x * sx, r.y + y * sy, sx, sy, face,
                            skin.IsText(x - 1, y), skin.IsText(x + 1, y), skin.IsText(x, y - 1), skin.IsText(x, y + 1), x, skin.height - 1 - y);
            vb.Apply(letters, skin.colours);
        }

        // Panels showing a skin (PictureWindow.skinned), and their writing's voxels on the root
        readonly HashSet<Panel> picSkinnedPanels = new HashSet<Panel>();
        readonly Dictionary<Panel, Voxels> picPanelText = new Dictionary<Panel, Voxels>();

        // A panel DFU lays over the picture: its picture swapped for a skin, the writing as voxels at z (the piece
        // under it); art is where it lies in the window's picture
        void SkinPanelLetters(Panel panel, RectInt art, FlatPicture picture, float z, string signature)
        {
            Texture2D t = panel.BackgroundTexture;
            if (t == null) return;
            PictureSkin skin;
            if (!skinFlats.TryGetValue(t, out skin))
            {
                if (!skins.TryGetValue(t, out skin))
                {
                    skin = MakeSkin(t, art, picture, true);
                    skins[t] = skin;
                    if (skin != null) skinFlats[skin.flat] = skin;
                }
                if (skin == null) return;
                picSkinnedPanels.Add(panel);
                panel.BackgroundTexture = skin.flat;
            }
            Voxels letters;
            if (!picPanelText.TryGetValue(panel, out letters) || letters.go == null)
            {
                letters = NewVoxels("Panel Letters", root);
                picPanelText[panel] = letters;
            }
            Rect r = panel.Rectangle;
            signature += "|panel" + skin.flat.GetInstanceID() + "|" + r + "|" + z;
            if (letters.signature == signature) return;
            letters.signature = signature;
            float sx = r.width / skin.width, sy = r.height / skin.height;
            VoxelBuilder vb = new VoxelBuilder(skin.width, skin.height);
            for (int y = 0; y < skin.height; y++)
                for (int x = 0; x < skin.width; x++)
                    if (skin.IsText(x, y))
                        vb.AddPixel(this, r.x + x * sx, r.y + y * sy, sx, sy, z,
                            skin.IsText(x - 1, y), skin.IsText(x + 1, y), skin.IsText(x, y - 1), skin.IsText(x, y + 1), x, skin.height - 1 - y);
            vb.Apply(letters, skin.colours);
        }

        void RestoreSkins()
        {
            foreach (Button button in picSkinned)
            {
                PictureSkin skin;
                if (button != null && button.BackgroundTexture != null && skinFlats.TryGetValue(button.BackgroundTexture, out skin))
                    button.BackgroundTexture = skin.original;
            }
            picSkinned.Clear();
            foreach (Panel panel in picSkinnedPanels)
            {
                PictureSkin skin;
                if (panel != null && panel.BackgroundTexture != null && skinFlats.TryGetValue(panel.BackgroundTexture, out skin))
                    panel.BackgroundTexture = skin.original;
            }
            picSkinnedPanels.Clear();
            foreach (Voxels v in picPanelText.Values)
                if (v.go != null) Destroy(v.go);
            picPanelText.Clear();
        }

        // ---- Raised and sunken slots ----
        // The inventory's item slots are raised as painted, PicturePlatformHeight above the plate like the window's
        // other pieces. A temporary Debug switch makes each a tray: its painted bevel still the outer chamfer up
        // to the raised level, then its middle down to the plate again behind a slope a frame wide, lit as sunken,
        // so the item lies in it. Items stand on the slot's surface and are pressed there
        public static bool TraySlots;
        public static string SlotStyleName { get { return TraySlots ? "Tray" : "Raised"; } }
        public static void ToggleSlotStyle() { TraySlots = !TraySlots; }
        // How far a slot's surface is in front of the panel's face
        static float SlotSurface { get { return Surface3D.PlateHeight + (TraySlots ? 0f : PicturePlatformHeight); } }
        // This frame's slots (layout pixels), and an item list's, each a tile of its own
        readonly List<Rect> surfaceSlotRects = new List<Rect>();
        readonly List<Rect> raisedListRects = new List<Rect>();
        // This frame's trays (root space), and the item lists' trays' slopes
        readonly List<Rect> trayFloors = new List<Rect>();
        Key picListTrays;

        // A slot of the shown picture window is a tile (else it's a well)
        bool SurfaceSlot(Button button)
        {
            if (!picturePopup || picLayout == null || !picLayout.surfaceSlots) return false;
            surfaceSlotRects.Add(button.Rectangle);
            if (!picLayout.paintedSlots && items.ListButtons.Contains(button)) raisedListRects.Add(button.Rectangle);
            return true;
        }

        // The shown picture window's box that isn't in its picture (PictureWindow.inset), sunk into the plate. It's
        // painted as sunken, so its slopes keep their light
        void PictureInset(UserInterfaceWindow window)
        {
            if (!picturePopup || picDef == null) return;
            if (picLayout.sunken != null)
            {
                Rect panel = picPanel.Rectangle;
                float px = panel.width / picLayout.width, py = panel.height / picLayout.height;
                foreach (RectInt s in picLayout.sunken) AddRecess(ArtRect(panel, px, py, s), px, py);
            }
            if (picDef.inset == null) return;
            Panel box = picDef.inset(window);
            if (box == null || !box.Enabled) return;
            Rect r = box.Rectangle;
            AddRecess(r, r.width / picDef.insetArt.x, r.height / picDef.insetArt.y);
        }

        // A recess in the plate over a rect (layout pixels), its slopes dx and dy wide
        void AddRecess(Rect r, float dx, float dy)
        {
            Vector3 a, b, c, d;
            Vector2 uv;
            if (!ToRoot(r.xMin, r.yMin, out a, out uv) | !ToRoot(r.xMax, r.yMax, out b, out uv) |
                !ToRoot(r.xMin + dx, r.yMin + dy, out c, out uv) | !ToRoot(r.xMax - dx, r.yMax - dy, out d, out uv)) return;
            recesses.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            recessFloors.Add(Rect.MinMaxRect(Mathf.Min(c.x, d.x), Mathf.Min(c.y, d.y), Mathf.Max(c.x, d.x), Mathf.Max(c.y, d.y)));
        }

        static readonly List<Rect> noHoles = new List<Rect>();

        // An item list's raised slots as tiles: each slot's whole picture raised, its bevelled frame (a slot pixel, the
        // picture is 23 wide) the chamfer on every side, and with TraySlots its middle a tray inside the frame.
        // Returns the next free platform
        int PictureSlotTiles(int k, Rect panel, float back, float height)
        {
            var trays = new List<Rect>();
            float fx = 0f, fy = 0f;
            foreach (Rect r in raisedListRects)
            {
                if (k >= picPlatforms.Count)
                {
                    Key key = new Key();
                    key.go = NewMeshObject("Picture Platform", keyMaterial, out key.mesh);
                    key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                    picPlatforms.Add(key);
                }
                Key tile = picPlatforms[k++];
                if (!tile.go.activeSelf) tile.go.SetActive(true);
                Vector3 a, b;
                Vector2 uvA, uvB;
                if (!ToRoot(r.xMin, r.yMin, out a, out uvA) | !ToRoot(r.xMax, r.yMax, out b, out uvB))
                {
                    tile.mesh.Clear();
                    continue;
                }
                raised.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
                fx = Mathf.Abs(b.x - a.x) * FrameWidth;
                fy = Mathf.Abs(b.y - a.y) * FrameHeight;
                float chamfer = Mathf.Min(fx, height * 0.8f);
                List<Rect> holes = noHoles;
                if (TraySlots)
                {
                    Rect tray = Rect.MinMaxRect(Mathf.Min(a.x, b.x) + fx, Mathf.Min(a.y, b.y) + fy, Mathf.Max(a.x, b.x) - fx, Mathf.Max(a.y, b.y) - fy);
                    holes = new List<Rect> { tray };
                    trays.Add(tray);
                    platformHoles.Add(tray);
                    trayFloors.Add(tray);
                }
                BuildPlatformWithHoles(tile.mesh, a, b, uvA, uvB, holes, back, height, chamfer);
            }

            // The trays' slopes, from the tiles' top down to the plate
            if (picListTrays == null)
            {
                if (trays.Count == 0) return k;
                picListTrays = new Key();
                picListTrays.go = NewMeshObject("Slot Trays", keyMaterial, out picListTrays.mesh);
            }
            if (picListTrays.go.activeSelf != trays.Count > 0) picListTrays.go.SetActive(trays.Count > 0);
            Vector3 pa, pb;
            Vector2 puvA, puvB;
            if (trays.Count > 0 && ToRoot(panel.xMin, panel.yMin, out pa, out puvA) & ToRoot(panel.xMax, panel.yMax, out pb, out puvB))
                BuildRecesses(picListTrays.mesh, trays, pa, pb, puvA, puvB, back - height, height, fx, fy, false);
            else
                picListTrays.mesh.Clear();
            return k;
        }

        // How far a slot's surface is in front of the panel's face at a cursor (layout pixels),
        // or 0 where there's none
        public static float SlotSurfaceAt(Vector2 cursor)
        {
            Panel3D p = instance;
            if (p == null || SurfaceLift <= 0f) return 0f;
            foreach (Rect r in p.surfaceSlotRects)
                if (r.Contains(cursor)) return SlotSurface;
            foreach (Rect r in p.touchRects)
                if (r.Contains(cursor)) return Surface3D.PlateHeight;
            return 0f;
        }

        // How far an item picture stands out from the face: on a slot, its surface
        float ItemLift(Panel picture)
        {
            Vector2 centre = picture.Rectangle.center;
            foreach (Rect r in surfaceSlotRects)
                if (r.Contains(centre)) return SlotSurface;
            return 0f;
        }

        // The shown picture window's parts pressed where they are (PictureWindow.touched)
        void PictureTouched(UserInterfaceWindow window)
        {
            if (!picturePopup || picDef == null || picDef.touched == null) return;
            foreach (BaseScreenComponent c in picDef.touched(window))
                if (c != null && c.Enabled) touchRects.Add(c.Rectangle);
        }

        // A button that's no key in the shown picture window stays flat
        bool PictureFlat(Button button)
        {
            return picturePopup && button.Parent == picPanel && !picPieces.ContainsKey(button);
        }

        // How far a key in a picture window is lifted: level with a liftKeys platform round it, else on the plate
        float PictureKeyLift(Button button)
        {
            PicturePiece p;
            if (picLayout == null || !picPieces.TryGetValue(button, out p)) return 0f;
            if (picLayout.scroll) return ScrollShape.KeyTop - Surface3D.ButtonHeight;
            if (p.lifted) return PicturePlatformHeight;
            foreach (PicturePiece other in picLayout.pieces)
                if (other.liftKeys)
                    foreach (RectInt h in other.holes)
                        if (Overlaps(h, p.art)) return PicturePlatformHeight;
            return 0f;
        }

        // While a picture window is shown its platforms stand PicturePlatformHeight, the other windows' PlatformHeight
        float RaisedHeight { get { return picturePopup ? PicturePlatformHeight : PlatformHeight; } }

        // Called each frame from LateUpdate with the top window when it's a picture window shown in 3D, null otherwise
        void UpdatePicture(UserInterfaceWindow window)
        {
            Panel shown = window != null && window == picWindow ? picPanel : null;
            if (shown == null || !shown.Enabled)
            {
                if (window == null) RestorePicture();
                SetPictureObjects(false);
                return;
            }
            FlatPicture art = picLayout.Art;
            Texture2D picture = art.glass != null ? art.glass : art.flat;
            if (shown.BackgroundTexture != picture)
            {
                if (shown.BackgroundTexture != art.flat && shown.BackgroundTexture != art.glass)
                    picOriginal = shown.BackgroundTexture;
                if (picOriginal != null) picture.filterMode = picOriginal.filterMode;
                shown.BackgroundTexture = picture;
            }
            SetPictureObjects(true);

            Rect panel = shown.Rectangle;
            float px = panel.width / art.width, py = panel.height / art.height;
            float height = PicturePlatformHeight;
            float back = FaceZ() - Surface3D.PlateHeight, top = back - height;
            livePieces.Clear();
            int off = 0;
            foreach (Button button in found)
            {
                PicturePiece p;
                if (picPieces.TryGetValue(button, out p)) livePieces.Add(p);
            }
            for (int i = 0; i < picLayout.pieces.Length; i++)
                if (picLayout.pieces[i].platformWhenOff && !livePieces.Contains(picLayout.pieces[i])) off = off * 31 + i + 1;
            string signature = Signature(panel) + "|" + art.img + (off != 0 ? "|" + off : "");
            Vector3 origin, pixelEnd, pixelDown;
            Vector2 uv;
            ToRoot(panel.xMin, panel.yMin, out origin, out uv);
            ToRoot(panel.xMin + px, panel.yMin, out pixelEnd, out uv);
            ToRoot(panel.xMin, panel.yMin + py, out pixelDown, out uv);
            float pixel = Mathf.Abs(pixelEnd.x - origin.x), pixelY = Mathf.Abs(pixelDown.y - origin.y);
            // Sloped holes by their slope's width
            var slopedHoles = new Dictionary<int, List<Rect>>();

            // The platforms
            picLiftAreas.Clear();
            int k = 0;
            foreach (PicturePiece p in picLayout.pieces)
                if (p.lifted) picLiftAreas.Add(RootRect(ArtRect(panel, px, py, p.art)));
            foreach (PicturePiece p in picLayout.Platforms(livePieces))
            {
                if (k >= picPlatforms.Count)
                {
                    Key key = new Key();
                    key.go = NewMeshObject("Picture Platform", keyMaterial, out key.mesh);
                    key.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyLightSides, keyDarkSides, keyMaterial };
                    picPlatforms.Add(key);
                }
                Key platform = picPlatforms[k++];
                if (!platform.go.activeSelf) platform.go.SetActive(true);
                Rect r = ArtRect(panel, px, py, p.art);
                Vector3 a, b;
                Vector2 uvA, uvB;
                if (!ToRoot(r.xMin, r.yMin, out a, out uvA) | !ToRoot(r.xMax, r.yMax, out b, out uvB))
                {
                    platform.mesh.Clear();
                    continue;
                }
                var holes = new List<Rect>();
                if (p.holes != null)
                    for (int hi = 0; hi < p.holes.Length; hi++)
                    {
                        RectInt h = p.holes[hi];
                        Rect hr = ArtRect(panel, px, py, h);
                        Vector3 ha, hb;
                        ToRoot(hr.xMin, hr.yMin, out ha, out uv);
                        ToRoot(hr.xMax, hr.yMax, out hb, out uv);
                        Rect hole = Rect.MinMaxRect(Mathf.Min(ha.x, hb.x), Mathf.Min(ha.y, hb.y), Mathf.Max(ha.x, hb.x), Mathf.Max(ha.y, hb.y));
                        holes.Add(hole);
                        platformHoles.Add(hole);
                        if (p.Sloped(hi))
                        {
                            int width = p.slope > 0 ? p.slope : picLayout.slope;
                            List<Rect> list;
                            if (!slopedHoles.TryGetValue(width, out list)) slopedHoles[width] = list = new List<Rect>();
                            list.Add(hole);
                        }
                    }
                // An accessory cell as a tray: its middle inside the painted bevel, sloping a bevel wide
                if (p.slot && TraySlots && p.ring > 0)
                {
                    Rect tr = ArtRect(panel, px, py, new RectInt(p.art.x + p.ring, p.art.y + p.ring, p.art.width - 2 * p.ring, p.art.height - 2 * p.ring));
                    Vector3 ta, tb;
                    ToRoot(tr.xMin, tr.yMin, out ta, out uv);
                    ToRoot(tr.xMax, tr.yMax, out tb, out uv);
                    Rect tray = Rect.MinMaxRect(Mathf.Min(ta.x, tb.x), Mathf.Min(ta.y, tb.y), Mathf.Max(ta.x, tb.x), Mathf.Max(ta.y, tb.y));
                    holes.Add(tray);
                    platformHoles.Add(tray);
                    trayFloors.Add(tray);
                    List<Rect> list;
                    if (!slopedHoles.TryGetValue(p.ring, out list)) slopedHoles[p.ring] = list = new List<Rect>();
                    list.Add(tray);
                }
                Rect platformRoot = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                if (picLayout.OnPlate(p)) raised.Add(platformRoot);
                else islands.Add(new Island { rect = platformRoot, holes = holes });
                if (p.liftKeys) picLiftAreas.Add(platformRoot);
                float chamfer = Mathf.Min(p.ring * pixel, height * 0.8f);
                BuildPlatformWithHoles(platform.mesh, a, b, uvA, uvB, holes, back, height, chamfer);
            }
            k = PictureSlotTiles(k, panel, back, height);
            for (int i = k; i < picPlatforms.Count; i++)
                if (picPlatforms[i].go.activeSelf) picPlatforms[i].go.SetActive(false);

            // Sloped holes: their painted sunken bevel from the platform's top down to the plate
            Vector3 pa, pb;
            Vector2 puvA, puvB;
            bool inside = ToRoot(panel.xMin, panel.yMin, out pa, out puvA) & ToRoot(panel.xMax, panel.yMax, out pb, out puvB);
            foreach (KeyValuePair<int, List<Rect>> pair in slopedHoles)
            {
                Key slopes;
                if (!picSlopes.TryGetValue(pair.Key, out slopes))
                {
                    slopes = new Key();
                    slopes.go = NewMeshObject("Picture Slopes", keyMaterial, out slopes.mesh);
                    picSlopes[pair.Key] = slopes;
                }
                if (inside)
                    BuildRecesses(slopes.mesh, pair.Value, pa, pb, puvA, puvB, top, height, pair.Key * pixel, pair.Key * pixelY, false);
                else
                    slopes.mesh.Clear();
            }
            foreach (KeyValuePair<int, Key> pair in picSlopes)
                if (!slopedHoles.ContainsKey(pair.Key)) pair.Value.mesh.Clear();

            // The picture's writing on the platforms (and the plate), not on the keys
            var keyRects = new List<RectInt>();
            foreach (PicturePiece p in picLayout.pieces)
                if (!PictureLayout.IsPlatform(p, livePieces)) keyRects.Add(p.art);
            if (picText == null) picText = NewVoxels("Picture Text", root);
            if (picText.signature != signature)
            {
                picText.signature = signature;
                VoxelBuilder vb = new VoxelBuilder(art.width, art.height);
                for (int y = 0; y < art.height; y++)
                    for (int x = 0; x < art.width; x++)
                    {
                        if (!art.IsText(x, y) || InAny(keyRects, x, y)) continue;
                        float z = picLayout.OnPlatform(x, y, livePieces) ? top : picLayout.Sunken(x, y) ? back + RecessDepth : back;
                        vb.AddPixel(this, panel.x + x * px, panel.y + y * py, px, py, z,
                            art.IsText(x - 1, y), art.IsText(x + 1, y), art.IsText(x, y - 1), art.IsText(x, y + 1), x, art.height - 1 - y);
                    }
                vb.Apply(picText, art.colours);
            }

            // Each key's writing, and DFU's labels
            foreach (Button button in found)
            {
                PicturePiece p;
                if (!picPieces.TryGetValue(button, out p)) continue;
                if (p.painting || p.shaped)
                {
                    // (letters it had in another layout of its window)
                    Voxels had;
                    if (picKeyText.TryGetValue(button, out had) && had.signature != null && had.go != null)
                    {
                        had.signature = null;
                        had.mesh.Clear();
                    }
                    continue;
                }
                PictureSkin skin = p.well.HasValue ? null : SkinOf(button, p.art, art);
                if (skin != null) SkinKeyLetters(button, skin, signature);
                else PictureKeyLetters(button, p.art, art, panel, px, py, signature, picKeyText);
            }
            if (picDef.skinned != null)
                foreach (Panel over in picDef.skinned(window))
                {
                    if (over == null || !over.Enabled) continue;
                    Rect r = over.Rectangle;
                    int ax = Mathf.FloorToInt((r.center.x - panel.x) / px), ay = Mathf.FloorToInt((r.center.y - panel.y) / py);
                    var area = new RectInt(Mathf.RoundToInt((r.x - panel.x) / px), Mathf.RoundToInt((r.y - panel.y) / py),
                        Mathf.RoundToInt(r.width / px), Mathf.RoundToInt(r.height / py));
                    SkinPanelLetters(over, area, art, picLayout.OnPlatform(ax, ay, livePieces) ? top : back, signature);
                }
            var seen = new HashSet<TextLabel>();
            foreach (TextLabel label in picDef.labels(window))
            {
                seen.Add(label);
                PictureLabel(label, panel, px, py, top, back, signature, art, picDef.centred(window, label));
            }
            // Labels gone or hidden by DFU since: their voxels go
            stale_.Clear();
            foreach (KeyValuePair<TextLabel, Voxels[]> pair in picLabels)
                if (!seen.Contains(pair.Key) || !pair.Key.Enabled || string.IsNullOrEmpty(pair.Key.Text)) stale_.Add(pair.Key);
            foreach (TextLabel label in stale_)
            {
                foreach (Voxels one in picLabels[label])
                    if (one.go != null) Destroy(one.go);
                picLabels.Remove(label);
            }
        }

        readonly List<TextLabel> stale_ = new List<TextLabel>();

        // A rect in layout pixels, in the root's space
        Rect RootRect(Rect r)
        {
            Vector3 a, b;
            Vector2 uv;
            ToRoot(r.xMin, r.yMin, out a, out uv);
            ToRoot(r.xMax, r.yMax, out b, out uv);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // A DFU label drawn as voxels with its drop shadow: on the key it's on (riding it), else on the platform
        // or plate under it. Coloured like the picture's writing on its piece, unless DFU colours it otherwise
        // (a drained or raised stat)
        void PictureLabel(TextLabel label, Rect panel, float px, float py, float top, float back, string signature, FlatPicture art, bool centred)
        {
            // (not made yet for the frame a window is on top before DFU sets it up)
            if (label == null || !label.Enabled || string.IsNullOrEmpty(label.Text)) return;
            pictureHidden.Add(label);
            Rect r = label.Rectangle;
            // The label's middle in art pixels
            int ax = Mathf.FloorToInt((r.center.x - panel.x) / px), ay = Mathf.FloorToInt((r.yMin + 1f - panel.y) / py);
            LabelSpace? space = null;
            KeyValuePair<RectInt, int>? room = picDef.room != null ? picDef.room(picWindow, label) : null;
            if (room.HasValue)
            {
                RectInt a = room.Value.Key;
                space = new LabelSpace { rect = ArtRect(panel, px, py, a), centre = panel.x + room.Value.Value * px };
                ax = a.x + a.width / 2;
                ay = a.y + a.height / 2;
            }
            PicturePiece on = null;
            foreach (PicturePiece p in picLayout.pieces)
                if (InArt(p.art, ax, ay) && (on == null || p.key || !on.key && p.art.width * p.art.height < on.art.width * on.art.height)) on = p;
            Key key = null;
            if (on != null && on.key)
                foreach (KeyValuePair<Button, PicturePiece> pair in picPieces)
                    if (pair.Value == on && keys.TryGetValue(pair.Key, out key)) break;

            Voxels[] v;
            Transform parent = key != null && key.go != null ? key.go.transform : root;
            if (!picLabels.TryGetValue(label, out v) || v[0].go == null || v[0].go.transform.parent != parent)
            {
                if (v != null)
                    foreach (Voxels old in v)
                        if (old.go != null) Destroy(old.go);
                v = new[] { NewVoxels("Picture Label", parent), NewVoxels("Picture Label Shadow", parent) };
                picLabels[label] = v;
            }
            float z;
            if (key != null)
            {
                z = FaceZ();
                v[0].go.transform.localPosition = new Vector3(0f, 0f, -key.height);
                v[1].go.transform.localPosition = new Vector3(0f, 0f, -key.height);
            }
            else
                z = picLayout.OnPlatform(ax, ay, livePieces) ? top : picLayout.Sunken(ax, ay) ? back + RecessDepth : back;
            RectInt area = picLayout.labelLike ?? (on != null ? on.art : new RectInt(ax - 10, ay - 4, 20, 8));
            Color32 colour = label.TextColor;
            // (a bigger font's rows are more than the picture's writing has: one colour, as DFU draws them)
            bool own = label.TextColor != DaggerfallUI.DaggerfallDefaultTextColor || label.Font != null && label.Font.GlyphHeight > LargeGlyph;
            Voxels voxels = v[0];
            Rect? centre = centred && label.Parent != null && label.Parent.Rectangle.width < 60f * px ? label.Parent.Rectangle : (Rect?)null;
            LabelVoxels(voxels, label, z, signature + "|" + (key != null ? "key" : "flat"),
                h => own ? Banded(SolidRows(colour, h), 1, h, voxels.material.mainTexture as Texture2D) : art.RowColours(area, h, voxels.material.mainTexture as Texture2D), v[1], centre, picLayout.labelShadow, picLayout.labelDown, space);
        }

        const int LargeGlyph = 10;

        static Color32[] SolidRows(Color32 colour, int height)
        {
            colour.a = 255;
            Color32[] rows = new Color32[height];
            for (int i = 0; i < height; i++) rows[i] = colour;
            return rows;
        }

        void SetPictureObjects(bool show)
        {
            if (!show)
            {
                foreach (Key key in picPlatforms)
                    if (key.go != null && key.go.activeSelf) key.go.SetActive(false);
                if (picListTrays != null && picListTrays.go.activeSelf) picListTrays.go.SetActive(false);
            }
            if (picText != null && picText.go.activeSelf != show) picText.go.SetActive(show);
            foreach (Voxels v in picPanelText.Values)
                if (v.go != null && v.go.activeSelf != show) v.go.SetActive(show);
            foreach (Key slopes in picSlopes.Values)
                if (slopes.go.activeSelf != show) slopes.go.SetActive(show);
            foreach (Voxels[] v in picLabels.Values)
                foreach (Voxels one in v)
                    if (one.go != null && one.go.transform.parent == root && one.go.activeSelf != show) one.go.SetActive(show);
        }

        // DFU's picture, labels and buttons back, when the window closes, another window covers it or 3D menus go off
        void RestorePicture()
        {
            if (picPanel != null && picOriginal != null && picLayout != null &&
                (picPanel.BackgroundTexture == picLayout.Art.flat || picPanel.BackgroundTexture == picLayout.Art.glass))
                picPanel.BackgroundTexture = picOriginal;
            pictureHidden.Clear();
            RestoreSkins();
            foreach (KeyValuePair<Button, Rect> pair in picMoved)
                if (pair.Key != null)
                {
                    pair.Key.Position = pair.Value.position;
                    pair.Key.Size = pair.Value.size;
                }
            picMoved.Clear();
            foreach (KeyValuePair<Button, Texture2D> pair in picDead)
                if (pair.Key != null && pair.Key.BackgroundTexture == nothing) pair.Key.BackgroundTexture = pair.Value;
            picDead.Clear();
            picPieces.Clear();
            foreach (Voxels[] v in picLabels.Values)
                foreach (Voxels one in v)
                    if (one.go != null) Destroy(one.go);
            picLabels.Clear();
            if (picPanel != null && picGround.HasValue) picPanel.BackgroundColor = picGround.Value;
            picGround = null;
            if (picText != null) picText.signature = null;
            SetPictureObjects(false);
            picHoles.Clear();
            UpdateGlass();
            picDef = null;
            picWindow = null;
            picLayout = null;
            picPanel = null;
            picOriginal = null;
            SpellTablet.Check();
            SpellPages.Check();
        }
    }
}

namespace DFUVR
{
    // A picture window's labels drawn as voxels aren't drawn flat (they stay enabled so DFU keeps laying them out)
    [HarmonyPatch(typeof(DaggerfallWorkshop.Game.UserInterface.TextLabel), "Draw")]
    static class PictureLabelDrawPatch
    {
        static bool Prefix(DaggerfallWorkshop.Game.UserInterface.TextLabel __instance)
        {
            return Panel3D.pictureHidden.Count == 0 || !Panel3D.pictureHidden.Contains(__instance);
        }
    }

    // The spellbook's icon panels draw without their picture and black ground while Panel3D draws the icons
    // (SpellIconGrounds), but go on drawing otherwise, so DFU's tooltips over them still show
    [HarmonyPatch(typeof(Panel), "Draw")]
    static class SpellIconGroundPatch
    {
        static void Prefix(Panel __instance, out KeyValuePair<Texture2D, Color>? __state)
        {
            __state = null;
            if (Panel3D.SpellIconGrounds.Count == 0 || !Panel3D.SpellIconGrounds.Contains(__instance)) return;
            __state = new KeyValuePair<Texture2D, Color>(__instance.BackgroundTexture, __instance.BackgroundColor);
            __instance.BackgroundTexture = null;
            __instance.BackgroundColor = Color.clear;
        }

        static void Postfix(Panel __instance, KeyValuePair<Texture2D, Color>? __state)
        {
            if (__state == null) return;
            __instance.BackgroundTexture = __state.Value.Key;
            __instance.BackgroundColor = __state.Value.Value;
        }
    }
}
