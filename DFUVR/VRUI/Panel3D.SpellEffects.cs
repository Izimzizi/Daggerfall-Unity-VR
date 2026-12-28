using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // The spell maker's tablet while a spell is given an effect: two pages laid out by the mod (SpellPages), in place of
    // DFU's lists of effects and its window with their numbers. What they do is SpellEffects'. Choosing the spell's icon is a
    // third (SpellIcons).
    public partial class Panel3D
    {
        // A picture window whose layout is painted anew as what it shows changes
        class PaintedLayouts
        {
            public PictureLayout layout;
            // Its picture with the writing, for while a dialog is open over it, which the window is drawn flat behind
            public Texture2D full;
            object of;
            int hash;
            // Those shown before it, freed once nothing can be showing them any more
            readonly Queue<KeyValuePair<PictureLayout, Texture2D>> old = new Queue<KeyValuePair<PictureLayout, Texture2D>>();

            public PictureLayout For(object window, int hash, System.Func<PictureLayout> make)
            {
                if (layout != null && of == window && this.hash == hash) return layout;
                if (layout != null) old.Enqueue(new KeyValuePair<PictureLayout, Texture2D>(layout, full));
                while (old.Count > 3)
                {
                    KeyValuePair<PictureLayout, Texture2D> gone = old.Dequeue();
                    gone.Key.Art.Free();
                    if (gone.Value != null) UnityEngine.Object.Destroy(gone.Value);
                }
                of = window;
                this.hash = hash;
                layout = make();
                if (!layout.Art.Prepare()) throw new System.Exception("its picture can't be painted");
                full = new Texture2D(layout.width, layout.height, TextureFormat.ARGB32, false) { name = "DFUVR " + layout.img, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                full.SetPixels32(layout.Art.original);
                full.Apply(false, false);
                return layout;
            }

            // The panel's picture is this layout's
            public void Dress(Panel panel)
            {
                Texture2D now = panel.BackgroundTexture;
                if (now != layout.Art.flat && now != full) panel.BackgroundTexture = full;
            }

            public bool Shown { get { return layout != null && instance != null && instance.picLayout == layout; } }
        }

        // DFU's components put elsewhere or turned off, and back
        class Rearranged
        {
            readonly Dictionary<BaseScreenComponent, Rect> places = new Dictionary<BaseScreenComponent, Rect>();
            readonly List<BaseScreenComponent> off = new List<BaseScreenComponent>();

            public void Place(BaseScreenComponent c, RectInt r)
            {
                if (c == null) throw new System.Exception("the window hasn't got all of its buttons");
                places[c] = new Rect(c.Position, c.Size);
                c.Position = new Vector2(r.x, r.y);
                c.Size = new Vector2(r.width, r.height);
            }

            public void Off(BaseScreenComponent c)
            {
                if (c == null || !c.Enabled) return;
                c.Enabled = false;
                if (!off.Contains(c)) off.Add(c);
            }

            public void Undo()
            {
                foreach (KeyValuePair<BaseScreenComponent, Rect> pair in places)
                {
                    pair.Key.Position = pair.Value.position;
                    pair.Key.Size = pair.Value.size;
                }
                places.Clear();
                foreach (BaseScreenComponent c in off) c.Enabled = true;
                off.Clear();
            }
        }

        // Choose: the schools of magic along the top, the chosen one's effects down the left, the chosen effect's kinds
        // beside them, and what it does on a parchment. Set: a slab for each part of the effect, its numbers in windows
        // between a minus and a plus key, what it does and what it comes to on parchments, the costs, and what to do with
        // it. The choices are DFU's windows' (SpellEffects); everything of theirs is off, its place taken by the mod's own
        // buttons and labels.
        static class SpellPages
        {
            // A key: what it's called from one layout to the next, so its button stays the same
            class PageKey
            {
                public string id;
                public RectInt rect;
                public System.Action press;
                // Pressed again and again while it's held
                public bool repeats;
                // Lies on it (an icon)
                public Texture2D picture;
            }

            // A picture on the page, looked up every frame
            class PagePicture
            {
                public string id;
                public RectInt rect;
                public System.Func<Texture2D> picture;
            }

            // Writing that changes too often to paint the page for it
            class PageLabel
            {
                public string id;
                public System.Func<string> text;
                public Vector2Int at;
                // 0: from there on, 1: centred on it, 2: up to it
                public int align;
                public Color32 colour;
            }

            // A parchment's writing, flat, a paragraph at a time
            class Reading
            {
                public RectInt rect;
                public System.Func<List<KeyValuePair<string, Color32>>> paragraphs;
            }

            // What a page is made of, and how it's painted
            class Plan
            {
                public readonly List<PicturePiece> pieces = new List<PicturePiece>();
                public readonly List<RectInt> sunken = new List<RectInt>();
                public readonly List<PageKey> keys = new List<PageKey>();
                public readonly List<PageLabel> labels = new List<PageLabel>();
                public readonly List<Reading> readings = new List<Reading>();
                public readonly List<PagePicture> pictures = new List<PagePicture>();
                public readonly List<System.Action<PixelCanvas>> paint = new List<System.Action<PixelCanvas>>();

                public PicturePiece Key(string id, RectInt r, System.Action press, System.Action<PixelCanvas> painted)
                {
                    PicturePiece p = PicturePiece.Key(r, 1, r);
                    pieces.Add(p);
                    keys.Add(new PageKey { id = id, rect = r, press = press });
                    paint.Add(painted);
                    return p;
                }

                public void Choice(string id, RectInt r, string text, bool on, bool centred, System.Action press)
                {
                    Key(id, r, press, c => SpellEffects.Choice(c, r, text, on, centred)).latched = on;
                }

                public void Words(int x, int y, string text, Color32 colour, int align = 0)
                {
                    paint.Add(c =>
                    {
                        if (align == 0) c.Write(x, y, text, colour, PixelCanvas.Shadow);
                        else if (align == 1) c.WriteCentred(x, y, text, colour, PixelCanvas.Shadow);
                        else c.WriteRight(x, y, text, colour, PixelCanvas.Shadow);
                    });
                }

                public void Parchment(RectInt r, System.Func<List<KeyValuePair<string, Color32>>> paragraphs)
                {
                    sunken.Add(r);
                    paint.Add(c =>
                    {
                        c.Parchment(r);
                        c.Sunken(r);
                    });
                    readings.Add(new Reading { rect = r, paragraphs = paragraphs });
                }

                public PictureLayout Layout(string name)
                {
                    return new PictureLayout
                    {
                        img = name, width = 320, height = 200, pieces = pieces.ToArray(), slope = 1, sunken = sunken.ToArray(), labelShadow = PixelCanvas.Shadow,
                        content = new RectInt(0, 0, 320, 200), compose = () =>
                        {
                            var c = new PixelCanvas(320, 200, 150, 40);
                            c.Stone(new RectInt(0, 0, 320, 200));
                            foreach (System.Action<PixelCanvas> part in paint) part(c);
                            return c;
                        },
                    };
                }
            }

            // One of DFU's windows as a page
            class Page
            {
                public readonly PaintedLayouts painted = new PaintedLayouts();
                public Plan plan;
                public UserInterfaceWindow arranged;
                Texture2D dfuPicture;
                readonly Rearranged moved = new Rearranged();
                public readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
                readonly Dictionary<string, Panel> pictures = new Dictionary<string, Panel>();
                // The pictures lying on its keys
                readonly Dictionary<Button, Panel> lying = new Dictionary<Button, Panel>();
                readonly Dictionary<string, TextLabel> labels = new Dictionary<string, TextLabel>();
                public readonly List<TextLabel> raised = new List<TextLabel>();
                readonly HashSet<BaseScreenComponent> mine = new HashSet<BaseScreenComponent>();
                // What it was last arranged for
                Plan arrangedPlan;
                List<string> read = new List<string>();

                Panel Native { get { return ((DaggerfallBaseWindow)arranged).NativePanel; } }

                public void Arrange(UserInterfaceWindow window)
                {
                    if (arranged != window)
                    {
                        Undo();
                        arranged = window;
                        dfuPicture = Native.BackgroundTexture;
                    }
                    foreach (BaseScreenComponent c in Native.Components)
                        if (!mine.Contains(c)) moved.Off(c);
                    painted.Dress(Native);
                    foreach (PagePicture p in plan.pictures)
                    {
                        Panel shown;
                        if (!pictures.TryGetValue(p.id, out shown))
                            pictures[p.id] = shown = Mine(new Panel { Position = new Vector2(p.rect.x, p.rect.y), Size = new Vector2(p.rect.width, p.rect.height) });
                        shown.BackgroundTexture = p.picture();
                    }
                    // (only when what's on it has changed: it takes a while)
                    var texts = new List<string>();
                    foreach (PageLabel l in plan.labels) texts.Add(l.text());
                    foreach (Reading reading in plan.readings)
                        foreach (KeyValuePair<string, Color32> paragraph in reading.paragraphs()) texts.Add(paragraph.Key);
                    bool same = arrangedPlan == plan && texts.Count == read.Count;
                    for (int i = 0; same && i < texts.Count; i++) same = texts[i] == read[i];
                    if (same) return;
                    arrangedPlan = plan;
                    read = texts;

                    foreach (KeyValuePair<string, Button> pair in buttons)
                        if (!plan.keys.Exists(k => k.id == pair.Key)) pair.Value.Enabled = false;
                    foreach (PageKey key in plan.keys)
                    {
                        Button b;
                        if (!buttons.TryGetValue(key.id, out b))
                        {
                            string id = key.id;
                            b = Mine(new Button());
                            b.OnMouseClick += (sender, position) => Press(id);
                            buttons[id] = b;
                        }
                        b.Enabled = true;
                        if (b.Position.x != key.rect.x || b.Position.y != key.rect.y || b.Size.x != key.rect.width || b.Size.y != key.rect.height)
                        {
                            b.Position = new Vector2(key.rect.x, key.rect.y);
                            b.Size = new Vector2(key.rect.width, key.rect.height);
                        }
                        Panel on;
                        if (!lying.TryGetValue(b, out on))
                        {
                            if (key.picture == null) continue;
                            lying[b] = on = new Panel { Size = new Vector2(SpellIcons.IconSize, SpellIcons.IconSize) };
                            b.Components.Add(on);
                        }
                        on.Position = new Vector2((key.rect.width - SpellIcons.IconSize) / 2, (key.rect.height - SpellIcons.IconSize) / 2);
                        on.BackgroundTexture = key.picture;
                        on.Enabled = key.picture != null;
                    }
                    raised.Clear();
                    int used = 0;
                    var now = new HashSet<string>();
                    foreach (PageLabel l in plan.labels)
                    {
                        string text = l.text();
                        int wide = l.align == 0 ? 0 : PixelCanvas.Width(text);
                        raised.Add(Label(l.id, text, new Vector2(l.at.x - (l.align == 1 ? wide / 2 : l.align == 2 ? wide : 0), l.at.y), l.colour));
                        now.Add(l.id);
                    }
                    foreach (Reading reading in plan.readings)
                    {
                        int y = reading.rect.y + 4;
                        foreach (KeyValuePair<string, Color32> paragraph in reading.paragraphs())
                            foreach (string line in Lines(paragraph.Key, reading.rect.width - 10))
                            {
                                if (y + 8 > reading.rect.yMax) break;
                                string id = "read " + used++;
                                Label(id, line, new Vector2(reading.rect.x + 5, y), paragraph.Value);
                                now.Add(id);
                                y += 8;
                            }
                    }
                    foreach (KeyValuePair<string, TextLabel> pair in labels) pair.Value.Enabled = now.Contains(pair.Key);
                }

                T Mine<T>(T c) where T : BaseScreenComponent
                {
                    mine.Add(c);
                    Native.Components.Add(c);
                    return c;
                }

                TextLabel Label(string id, string text, Vector2 at, Color32 colour)
                {
                    TextLabel label;
                    if (!labels.TryGetValue(id, out label)) labels[id] = label = Mine(new TextLabel(DaggerfallUI.DefaultFont) { ShadowPosition = Vector2.zero });
                    if (label.Text != text) label.Text = text;
                    if (label.Position != at) label.Position = at;
                    if (label.TextColor != (Color)colour) label.TextColor = colour;
                    return label;
                }

                void Press(string id)
                {
                    PageKey key = plan.keys.Find(k => k.id == id);
                    if (key == null) return;
                    try { key.press(); }
                    catch (System.Exception e) { Fail(e); }
                }

                // Its window as DFU has it
                public void Undo()
                {
                    if (arranged == null) return;
                    foreach (BaseScreenComponent c in mine) Native.Components.Remove(c);
                    mine.Clear();
                    buttons.Clear();
                    labels.Clear();
                    pictures.Clear();
                    lying.Clear();
                    raised.Clear();
                    arrangedPlan = null;
                    moved.Undo();
                    Native.BackgroundTexture = dfuPicture;
                    // (which of the numbers are on goes with the effect)
                    var editor = arranged as DaggerfallEffectSettingsEditorWindow;
                    if (editor != null && editor.IsSetup && editor.EffectTemplate != null) HarmonyLib.AccessTools.Method(editor.GetType(), "InitControlState").Invoke(editor, null);
                    arranged = null;
                }
            }

            static readonly Page choose = new Page(), set = new Page(), icons = new Page();
            static bool failed;
            public static void Retry() { failed = false; }

            static void Fail(System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Spell effect pages: " + e);
                failed = true;
            }

            static Page PageOf(UserInterfaceWindow window)
            {
                if (failed || !TabletOn) return null;
                SpellEffects.Step step = SpellEffects.StepOf(window);
                return step == SpellEffects.Step.Choose ? choose : step == SpellEffects.Step.Set ? set : step == SpellEffects.Step.Icon ? icons : null;
            }

            // It's shown as one of the pages, not as DFU draws it
            public static bool Shows(UserInterfaceWindow window) { return PageOf(window) != null; }

            public static List<TextLabel> Raised(UserInterfaceWindow window)
            {
                Page page = PageOf(window);
                return page != null ? page.raised : new List<TextLabel>();
            }

            // As the window is now, or null when it isn't one of the pages (or can't be made)
            public static PictureLayout LayoutFor(UserInterfaceWindow window)
            {
                Page page = PageOf(window);
                if (page == null) return null;
                try
                {
                    DaggerfallSpellMakerWindow maker;
                    SpellEffects.StepOf(window, out maker);
                    if (page == choose)
                    {
                        SpellEffects.Load();
                        return page.painted.For(window, SpellEffects.ChoosingHash, () => (page.plan = PlanChoose(maker, window)).Layout("the spell maker's effects " + SpellEffects.ChoosingHash));
                    }
                    spell.Read(maker);
                    if (page == icons)
                    {
                        var list = (SpellIconPickerWindow)window;
                        SpellIcons.Read(maker, list);
                        return page.painted.For(window, SpellIcons.Hash, () => (page.plan = PlanIcons(list)).Layout("the spell maker's icons " + SpellIcons.Hash));
                    }
                    var editor = (DaggerfallEffectSettingsEditorWindow)window;
                    if (!SpellEffects.Read(editor)) return null;
                    int hash = (SpellEffects.effect.Key ?? "").GetHashCode() * 2 + (SpellEffects.IsNew ? 1 : 0);
                    return page.painted.For(window, hash, () => (page.plan = PlanSet(maker, editor)).Layout("the spell maker's numbers " + hash));
                }
                catch (System.Exception e)
                {
                    Fail(e);
                    return null;
                }
            }

            // Every frame one is shown (once DFU has set its window up)
            public static void Arrange(UserInterfaceWindow window, PictureLayout with)
            {
                Page page = PageOf(window);
                if (page == null || with != page.painted.layout || !((DaggerfallBaseWindow)window).IsSetup) return;
                try { page.Arrange(window); }
                catch (System.Exception e)
                {
                    Fail(e);
                    page.Undo();
                }
            }

            // DFU's windows as they were, once they aren't shown as pages any more
            public static void Check()
            {
                if (!failed && On && TabletOn) return;
                choose.Undo();
                set.Undo();
                icons.Undo();
            }

            // The key at a place that goes on while it's held (VRUIInput)
            public static Button RepeatingAt(Vector2 cursor)
            {
                if (!set.painted.Shown || set.plan == null) return null;
                foreach (PageKey key in set.plan.keys)
                {
                    Button b;
                    if (key.repeats && set.buttons.TryGetValue(key.id, out b) && b.Rectangle.Contains(cursor)) return b;
                }
                return null;
            }

            // In lines no wider than a parchment, by DFU's own font as it draws them (kept: measuring takes a while)
            static readonly Dictionary<string, List<string>> broken = new Dictionary<string, List<string>>();

            static List<string> Lines(string text, int most)
            {
                List<string> lines;
                string what = most + text;
                if (broken.TryGetValue(what, out lines)) return lines;
                if (broken.Count > 100) broken.Clear();
                broken[what] = lines = new List<string>();
                DaggerfallFont font = DaggerfallUI.DefaultFont;
                string line = "";
                foreach (string word in text.Split(' '))
                {
                    string longer = line.Length > 0 ? line + " " + word : word;
                    if (line.Length > 0 && font.CalculateTextWidth(longer, Vector2.one, 0, -1) > most)
                    {
                        lines.Add(line);
                        line = word;
                    }
                    else
                        line = longer;
                }
                if (line.Length > 0) lines.Add(line);
                return lines;
            }

            static KeyValuePair<string, Color32> Said(string text, bool red = false) { return new KeyValuePair<string, Color32>(text, red ? SpellEffects.RedInk : SpellEffects.Ink); }

            // ---- Choose ----

            const int GroupRows = 8, KindRows = 5;

            static Plan PlanChoose(DaggerfallSpellMakerWindow maker, UserInterfaceWindow picker)
            {
                var plan = new Plan();
                plan.Words(160, 7, "ADD AN EFFECT", PixelCanvas.Yellow, 1);
                // (a seventh for mods' effects of no school)
                int across = SpellEffects.schools.Count > 6 ? 4 : 3, step = 312 / across;
                for (int i = 0; i < SpellEffects.schools.Count; i++)
                {
                    int which = i;
                    plan.Choice("school " + i, new RectInt(6 + step * (i % across), 18 + 17 * (i / across), step - 4, 15), SpellEffects.schools[i].name, i == SpellEffects.school, true, () => SpellEffects.ChooseSchool(which));
                }
                plan.Words(62, 56, "EFFECT", PixelCanvas.Yellow, 1);
                List<int> groups = SpellEffects.Groups(GroupRows);
                for (int i = 0; i < groups.Count; i++)
                {
                    int which = groups[i];
                    var r = new RectInt(6, 66 + 16 * i, 112, 15);
                    if (which < 0) plan.Choice("more effects", r, "MORE...", false, true, () => SpellEffects.MoreGroups(GroupRows));
                    else plan.Choice("effect " + which, r, SpellEffects.ChosenSchool.groups[which].name, which == SpellEffects.group, false, () => SpellEffects.ChooseGroup(which));
                }
                SpellEffects.Group chosen = SpellEffects.Chosen;
                if (chosen != null && chosen.Single)
                    plan.Choice("kind only", new RectInt(124, 66, 190, 15), "ADD THIS EFFECT", false, true, () => SpellEffects.Take(maker, picker, chosen.kinds[0].effect));
                else if (chosen != null)
                {
                    plan.Words(219, 56, "WHICH ONE", PixelCanvas.Yellow, 1);
                    List<int> kinds = SpellEffects.Kinds(2 * KindRows);
                    for (int i = 0; i < kinds.Count; i++)
                    {
                        int which = kinds[i];
                        var r = new RectInt(124 + 96 * (i % 2), 66 + 16 * (i / 2), 94, 15);
                        if (which < 0) plan.Choice("more kinds", r, "MORE...", false, true, () => SpellEffects.MoreKinds(2 * KindRows));
                        else plan.Choice("kind " + which, r, chosen.kinds[which].name, false, true, () => SpellEffects.Take(maker, picker, chosen.kinds[which].effect));
                    }
                }
                plan.Parchment(new RectInt(124, 147, 140, 47), About);
                var cancel = new RectInt(268, 147, 46, 47);
                plan.Key("cancel", cancel, () => SpellEffects.Cancel(picker), c => SpellEffects.Deed(c, cancel, "CANCEL", true));
                return plan;
            }

            // The chosen effect, or the kind of it that's pointed at; before one is chosen, the school
            static List<KeyValuePair<string, Color32>> About()
            {
                SpellEffects.Group chosen = SpellEffects.Chosen;
                SpellEffects.Kind kind = null;
                if (chosen != null && VRUIInput.Active)
                    for (int i = 0; i < chosen.kinds.Count; i++)
                    {
                        Button b;
                        if (choose.buttons.TryGetValue("kind " + i, out b) && b.Enabled && b.Rectangle.Contains(VRUIInput.Cursor)) kind = chosen.kinds[i];
                    }
                return SpellEffects.Told(kind).ConvertAll(line => Said(line.Key, line.Value));
            }

            // ---- Set ----

            static readonly SpellMakerState spell = new SpellMakerState();
            const int Sign = 13, Room = 22;

            static Plan PlanSet(DaggerfallSpellMakerWindow maker, DaggerfallEffectSettingsEditorWindow editor)
            {
                var plan = new Plan();
                string name = PixelCanvas.Fit(SpellEffects.Name, 300);
                plan.Words(160, 7, name, PixelCanvas.Yellow, 1);
                int y = 17;
                for (int part = 0; part < SpellEffects.Parts; part++)
                    y = PlanPart(plan, editor, part, y) + 3;
                // What it does, where the parts it hasn't got leave room
                const int Bottom = 143;
                if (Bottom - 3 - y >= 20)
                    plan.Parchment(new RectInt(6, y, 308, Bottom - 3 - y), () => new List<KeyValuePair<string, Color32>> { Said(SpellEffects.About(SpellEffects.effect)) });
                plan.Parchment(new RectInt(6, Bottom, 140, 52), () =>
                {
                    int level = SpellEffects.CasterLevel;
                    return new List<KeyValuePair<string, Color32>> { Said("Cast by you, at level " + level + ":", true), Said(SpellEffects.Comes(level)) };
                });
                var costs = new RectInt(150, Bottom, 100, 52);
                plan.sunken.Add(costs);
                plan.paint.Add(c =>
                {
                    c.Stone(costs, 0.86f);
                    c.Sunken(costs);
                    c.Groove(costs.x + 4, costs.y + 18, costs.width - 8);
                });
                string[] what = { "THIS EFFECT", "WHOLE SPELL", "TO BUY" };
                System.Func<string>[] much = { () => SpellEffects.cost + " SP", () => spell.pointCost + " SP", () => spell.goldCost + " GOLD" };
                for (int i = 0; i < 3; i++)
                {
                    int line = costs.y + 7 + (i > 0 ? 3 : 0) + 15 * i;
                    plan.Words(costs.x + 6, line, what[i], i == 0 ? PixelCanvas.Yellow : PixelCanvas.Grey);
                    plan.labels.Add(new PageLabel { id = "cost " + i, text = much[i], at = new Vector2Int(costs.xMax - 6, line), align = 2, colour = i == 0 ? PixelCanvas.White : PixelCanvas.Grey });
                }
                RectInt done = new RectInt(254, Bottom, 60, 16), back = new RectInt(254, Bottom + 18, 60, 16), remove = new RectInt(254, Bottom + 36, 60, 16);
                bool isNew = SpellEffects.IsNew;
                plan.Key("done", done, () => SpellEffects.Done(editor), c => SpellEffects.Deed(c, done, "DONE", false));
                plan.Key("back", back, () => SpellEffects.Back(maker, editor), c => SpellEffects.Deed(c, back, isNew ? "BACK" : "UNDO", false));
                plan.Key("remove", remove, () => SpellEffects.Remove(maker, editor), c => SpellEffects.Deed(c, remove, "REMOVE", true));
                return plan;
            }

            // One of the effect's parts on its slab, from y on; where it ends
            static int PlanPart(Plan plan, DaggerfallEffectSettingsEditorWindow editor, int part, int y)
            {
                bool has = SpellEffects.has[part];
                var slab = new RectInt(6, y, 308, has ? 36 : 17);
                var keyHoles = new List<RectInt>();
                var windows = new List<RectInt>();
                plan.paint.Add(c =>
                {
                    c.Stone(slab, 1.05f);
                    c.Raised(slab);
                });
                plan.Words(slab.x + 7, y + (has ? 7 : 6), SpellEffects.PartNames[part], has ? PixelCanvas.Yellow : PixelCanvas.Greyed);
                if (!has)
                    plan.Words(64, y + 6, SpellEffects.PartNone[part], PixelCanvas.Greyed);
                else
                {
                    int first = SpellEffects.PartFirst[part], top = y + 3, low = y + 20;
                    plan.Words(slab.x + 7, low + 4, "PLUS", PixelCanvas.Grey);
                    int x = 64;
                    System.Func<int, int, int, int> number = (i, atX, atY) => Number(plan, editor, i, atX, atY, keyHoles, windows);
                    System.Func<string, int, int, int> word = (text, atX, atY) =>
                    {
                        plan.Words(atX, atY + 4, text, PixelCanvas.Grey);
                        return atX + PixelCanvas.Width(text) + 6;
                    };
                    // (a unit's name goes with its number)
                    System.Action<int, string, int, int> unit = (i, one, atX, atY) => plan.labels.Add(new PageLabel
                    {
                        id = "unit " + i, text = () => SpellEffects.values[i] == 1 ? one : one + "S", at = new Vector2Int(atX, atY + 4), colour = PixelCanvas.Grey,
                    });
                    if (part < 2)
                    {
                        x = number(first, x, top);
                        if (part == 0) unit(first, "ROUND", x, top);
                        else word("%", x, top);
                        x = number(first + 1, 64, low);
                        x = word(part == 0 ? "EVERY" : "% EVERY", x, low);
                        x = number(first + 2, x, low);
                        unit(first + 2, "LEVEL", x, low);
                    }
                    else
                    {
                        x = number(first, x, top);
                        x = word("TO", x, top);
                        number(first + 1, x, top);
                        x = number(first + 2, 64, low);
                        x = word("TO", x, low);
                        x = number(first + 3, x, low);
                        x = word("EVERY", x, low);
                        x = number(first + 4, x, low);
                        unit(first + 4, "LEVEL", x, low);
                    }
                }
                plan.pieces.Add(PicturePiece.Platform(slab, 1, keyHoles.ToArray(), windows.ToArray()));
                return slab.yMax;
            }

            // A number in its window between its two keys; where what's after it goes
            static int Number(Plan plan, DaggerfallEffectSettingsEditorWindow editor, int i, int x, int y, List<RectInt> keyHoles, List<RectInt> windows)
            {
                RectInt less = new RectInt(x, y, Sign, Sign), window = new RectInt(x + Sign + 1, y, Room, Sign), more = new RectInt(window.xMax + 1, y, Sign, Sign);
                foreach (bool up in new[] { false, true })
                {
                    RectInt r = up ? more : less;
                    int direction = up ? 1 : -1;
                    bool plus = up;
                    plan.Key((up ? "more " : "less ") + i, r, () =>
                    {
                        int repeats = VRUIInput.HeldRepeats;
                        if (SpellEffects.Change(editor, i, SpellEffects.Stride(SpellEffects.values[i], direction, repeats)) && repeats == 0)
                            DaggerfallUI.Instance.PlayOneShot(DaggerfallWorkshop.SoundClips.ButtonClick);
                    }, c =>
                    {
                        SpellMakerState.Key(c, r);
                        c.Sign(r, plus, PixelCanvas.Yellow, PixelCanvas.Shadow);
                    }).lifted = true;
                    plan.keys[plan.keys.Count - 1].repeats = true;
                    keyHoles.Add(r);
                }
                windows.Add(window);
                plan.paint.Add(c =>
                {
                    c.Stone(window, 0.7f);
                    c.Sunken(window);
                });
                plan.labels.Add(new PageLabel { id = "number " + i, text = () => SpellEffects.values[i].ToString(), at = new Vector2Int(window.x + window.width / 2, y + (Sign - PixelCanvas.Capital) / 2), align = 1, colour = PixelCanvas.White });
                return more.xMax + 6;
            }

            // ---- Icon ----

            const int IconsAcross = 14, IconStep = 22;
            static readonly RectInt IconGrid = new RectInt(7, 27, IconStep, IconStep);

            // The packs along the top, one's icons as keys, and the one that's pointed at, or the spell's, larger
            static Plan PlanIcons(SpellIconPickerWindow list)
            {
                var plan = new Plan();
                int packs = SpellIcons.packs.Count;
                if (packs > 1)
                {
                    List<int> tabs = SpellIcons.Packs();
                    for (int i = 0; i < tabs.Count; i++)
                    {
                        int which = tabs[i];
                        plan.Choice("pack " + i, new RectInt(7 + 77 * i, 6, 75, 15), which < 0 ? "MORE..." : SpellIcons.packs[which].name, which == SpellIcons.pack, true, () => SpellIcons.ShowPack(which));
                    }
                }
                if (packs < 3) plan.Words(packs > 1 ? 236 : 160, 11, "CHOOSE THE SPELL'S ICON", PixelCanvas.Yellow, 1);
                List<int> shown = SpellIcons.Icons();
                for (int i = 0; i < shown.Count; i++)
                {
                    int which = shown[i];
                    var r = new RectInt(IconGrid.x + IconStep * (i % IconsAcross), IconGrid.y + IconStep * (i / IconsAcross), SpellIcons.KeySize, SpellIcons.KeySize);
                    if (which < 0)
                    {
                        plan.Key("icon " + i, r, () => SpellIcons.MoreIcons(), c => SpellMakerState.IconArrow(c, r, false));
                        continue;
                    }
                    bool on = which == SpellIcons.Chosen;
                    plan.Key("icon " + i, r, () => SpellIcons.Take(list, which), c => SpellIcons.Key(c, r, on)).latched = on;
                    plan.keys[plan.keys.Count - 1].picture = SpellIcons.Picture(which);
                }
                RectInt large = new RectInt(7, 143, 50, 51), back = new RectInt(246, 143, 67, 51);
                plan.sunken.Add(large);
                plan.paint.Add(c =>
                {
                    c.Stone(large, 0.55f);
                    c.Sunken(large);
                });
                plan.pictures.Add(new PagePicture { id = "large", rect = new RectInt(large.x + 9, large.y + 9, 32, 32), picture = () =>
                {
                    for (int i = 0; VRUIInput.Active && i < shown.Count; i++)
                    {
                        Button b;
                        if (shown[i] >= 0 && icons.buttons.TryGetValue("icon " + i, out b) && b.Enabled && b.Rectangle.Contains(VRUIInput.Cursor)) return SpellIcons.Picture(shown[i]);
                    }
                    return SpellIcons.ChosenPicture;
                } });
                plan.Parchment(new RectInt(61, 143, 180, 51), () => new List<KeyValuePair<string, Color32>>
                {
                    Said(spell.name.Length > 0 ? spell.name : "Your spell", true), Said("Press an icon to use it. The tablet goes back to your spell with it in place."),
                });
                plan.Key("back", back, () => SpellIcons.Back(list), c => SpellEffects.Deed(c, back, "BACK", true));
                return plan;
            }
        }

        // DFU's list of the groups of effects, as the page they're chosen on
        static PictureWindow MakeEffectPickerWindow()
        {
            return new PictureWindow
            {
                type = typeof(DaggerfallListPickerWindow),
                panel = w => SpellPages.Shows(w) ? ((DaggerfallListPickerWindow)w).NativePanel : null,
                layout = SpellPages.LayoutFor,
                arrange = SpellPages.Arrange,
                labels = SpellPages.Raised,
                centred = (w, label) => false,
            };
        }

        // DFU's window of spell icons, as the page they're chosen on
        static PictureWindow MakeIconPickerWindow()
        {
            return new PictureWindow
            {
                type = typeof(SpellIconPickerWindow),
                panel = w => SpellPages.Shows(w) ? ((SpellIconPickerWindow)w).NativePanel : null,
                layout = SpellPages.LayoutFor,
                arrange = SpellPages.Arrange,
                labels = SpellPages.Raised,
                centred = (w, label) => false,
            };
        }

        internal static Button RepeatingKeyAt(Vector2 cursor) { return instance != null && Shown ? SpellPages.RepeatingAt(cursor) : null; }
    }
}
