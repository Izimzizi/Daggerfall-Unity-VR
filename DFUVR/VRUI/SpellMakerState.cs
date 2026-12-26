using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // What DFU's spell maker window holds, for the mod's own looks of it (the tablet, Panel3D.SpellMaker, and the altar,
    // SpellAltar): the spell's name and effects, its target and element and which others its effects allow, the costs. And
    // the stones both are made of, painted from Daggerfall's own pictures: a bar for each target and element with its
    // picture and its name, the effects, Buy, New and Exit. DFU's window stays the state: everything is read from it, and
    // pressing something presses its own button.
    class SpellMakerState
    {
        public const int Slots = 3, Kinds = 5;
        public const string MakerImg = "INFO01I0.IMG", ColourImg = "MASK04I0.IMG";

        static readonly TargetTypes[] targetFlags =
        {
            TargetTypes.CasterOnly, TargetTypes.ByTouch, TargetTypes.SingleTargetAtRange, TargetTypes.AreaAroundCaster, TargetTypes.AreaAtRange,
        };
        static readonly ElementTypes[] elementFlags = { ElementTypes.Fire, ElementTypes.Cold, ElementTypes.Poison, ElementTypes.Shock, ElementTypes.Magic };
        public static readonly string[][] TargetNames =
        {
            new[] { "CASTER", "ONLY" }, new[] { "BY TOUCH" }, new[] { "SINGLE TARGET", "AT RANGE" }, new[] { "AREA AROUND", "CASTER" }, new[] { "AREA", "AT RANGE" },
        };
        public static readonly string[] ElementNames = { "FIRE", "COLD", "POISON", "SHOCK", "MAGIC" };

        static FieldInfo Field(string name) { return AccessTools.Field(typeof(DaggerfallSpellMakerWindow), name); }
        static readonly FieldInfo nameLabel = Field("spellNameLabel"), goldLabel = Field("goldCostLabel"), moneyLabel = Field("moneyLabel"),
            pointsLabel = Field("spellPointCostLabel"), maxLabel = Field("maxSpellPointsLabel"), entriesField = Field("effectEntries"),
            allowedTargets = Field("allowedTargets"), allowedElements = Field("allowedElements"), selectedTarget = Field("selectedTarget"), selectedElement = Field("selectedElement");
        static readonly FieldInfo[] effectLabels = { Field("effect1NameLabel"), Field("effect2NameLabel"), Field("effect3NameLabel") };
        static readonly FieldInfo[] targetButtons = { Field("casterOnlyButton"), Field("byTouchButton"), Field("singleTargetAtRangeButton"), Field("areaAroundCasterButton"), Field("areaAtRangeButton") };
        static readonly FieldInfo[] elementButtons = { Field("fireBasedButton"), Field("coldBasedButton"), Field("poisonBasedButton"), Field("shockBasedButton"), Field("magicBasedButton") };
        static readonly FieldInfo iconButton = Field("selectIconButton");

        public string name, goldCost, gold, pointCost, points;
        public readonly string[] effects = new string[Slots];
        readonly EffectEntry[] entries = new EffectEntry[Slots];
        public int target, element;
        public readonly bool[] targets = new bool[Kinds], elements = new bool[Kinds];
        // Changes with anything above (and where the name is being typed at), and with the effects
        public int hash, effectsHash;

        static string Text(FieldInfo field, object window)
        {
            TextLabel label = field != null ? field.GetValue(window) as TextLabel : null;
            return label != null && label.Text != null ? label.Text : "";
        }

        public void Read(DaggerfallSpellMakerWindow window)
        {
            name = Text(nameLabel, window);
            goldCost = Text(goldLabel, window);
            gold = Text(moneyLabel, window);
            pointCost = Text(pointsLabel, window);
            points = Text(maxLabel, window);
            EffectEntry[] all = entriesField != null ? entriesField.GetValue(window) as EffectEntry[] : null;
            int h = 17;
            unchecked
            {
                foreach (string s in new[] { name, goldCost, gold, pointCost, points }) h = h * 31 + s.GetHashCode();
                for (int i = 0; i < Slots; i++)
                {
                    effects[i] = Text(effectLabels[i], window);
                    entries[i] = all != null && i < all.Length ? all[i] : new EffectEntry();
                }
                int e = 17;
                for (int i = 0; i < Slots; i++) e = (e * 31 + effects[i].GetHashCode()) * 31 + Hash(entries[i].Settings);
                effectsHash = e;
                h = h * 31 + e;
                if (SpellName.On) h = h * 31 + 7 + SpellName.Caret;
                TargetTypes canTarget = (TargetTypes)allowedTargets.GetValue(window), isTarget = (TargetTypes)selectedTarget.GetValue(window);
                ElementTypes canElement = (ElementTypes)allowedElements.GetValue(window), isElement = (ElementTypes)selectedElement.GetValue(window);
                target = element = -1;
                for (int i = 0; i < Kinds; i++)
                {
                    targets[i] = (canTarget & targetFlags[i]) != 0;
                    elements[i] = (canElement & elementFlags[i]) != 0;
                    if (isTarget == targetFlags[i]) target = i;
                    if (isElement == elementFlags[i]) element = i;
                }
                h = h * 31 + (int)canTarget;
                h = h * 31 + (int)isTarget;
                h = h * 31 + (int)canElement;
                h = h * 31 + (int)isElement;
            }
            hash = h;
        }

        static int Hash(EffectSettings s)
        {
            int h = 17;
            unchecked
            {
                foreach (int v in new[] { s.DurationBase, s.DurationPlus, s.DurationPerLevel, s.ChanceBase, s.ChancePlus, s.ChancePerLevel,
                    s.MagnitudeBaseMin, s.MagnitudeBaseMax, s.MagnitudePlusMin, s.MagnitudePlusMax, s.MagnitudePerLevel }) h = h * 31 + v;
            }
            return h;
        }

        public bool Filled(int slot) { return effects[slot].Length > 0; }

        // Where the next effect goes, or -1
        public int FirstFree
        {
            get
            {
                for (int i = 0; i < Slots; i++)
                    if (!Filled(i)) return i;
                return -1;
            }
        }

        // ---- DFU's window ----

        public static Button Target(object window, int i) { return targetButtons[i] != null ? targetButtons[i].GetValue(window) as Button : null; }
        public static Button Element(object window, int i) { return elementButtons[i] != null ? elementButtons[i].GetValue(window) as Button : null; }
        public static Button Icon(object window) { return iconButton != null ? iconButton.GetValue(window) as Button : null; }

        // One of its buttons by the name DFU gives it: "addEffect", "buySpell", "newSpell", "exit", "nameSpell", "nextIcon",
        // "previousIcon"
        public static Button Named(DaggerfallSpellMakerWindow window, string tag)
        {
            foreach (BaseScreenComponent c in window.NativePanel.Components)
            {
                Button b = c as Button;
                if (b != null && b.Tag is string && (string)b.Tag == tag) return b;
            }
            return null;
        }

        // An effect's stone pressed: on to its numbers (SpellEffects), or the first empty one adds an effect
        public static void PressSlot(DaggerfallSpellMakerWindow window, int slot)
        {
            var state = new SpellMakerState();
            state.Read(window);
            if (state.Filled(slot))
            {
                if (SpellEffects.Edit(window, slot)) return;
                // (DFU asks whether to edit or delete it)
                DaggerfallUI.Instance.PlayOneShot(DaggerfallWorkshop.SoundClips.ButtonClick);
                MethodInfo edit = AccessTools.Method(window.GetType(), "EditOrDeleteSlot");
                if (edit != null) edit.Invoke(window, new object[] { slot });
            }
            else if (slot == state.FirstFree)
            {
                Button add = Named(window, "addEffect");
                if (add != null) add.TriggerMouseClick();
            }
        }

        // ---- What an effect does, in short ----

        static string PerLevel(string plus, int per) { return " +" + plus + "/" + (per > 1 ? per + " LEVELS" : "LEVEL"); }
        static string Range(int low, int high) { return low == high ? low.ToString() : low + "-" + high; }

        // How long it lasts, its chance and how strong it is, those it has; with what each level of the caster's adds, or
        // without
        List<string> Parts(int slot, bool all)
        {
            EffectSettings s = entries[slot].Settings;
            bool duration, chance, magnitude;
            Has(slot, out duration, out chance, out magnitude);
            var parts = new List<string>();
            if (duration)
                parts.Add(s.DurationBase + (s.DurationBase == 1 ? " ROUND" : " ROUNDS") + (all && s.DurationPlus > 0 ? PerLevel(s.DurationPlus.ToString(), s.DurationPerLevel) : ""));
            if (chance)
                parts.Add(s.ChanceBase + "%" + (all && s.ChancePlus > 0 ? PerLevel(s.ChancePlus.ToString(), s.ChancePerLevel) : ""));
            if (magnitude)
                parts.Add(Range(s.MagnitudeBaseMin, s.MagnitudeBaseMax) + (all && s.MagnitudePlusMax > 0 ? PerLevel(Range(s.MagnitudePlusMin, s.MagnitudePlusMax), s.MagnitudePerLevel) : ""));
            return parts;
        }

        // Which of those the effect in a place has
        void Has(int slot, out bool duration, out bool chance, out bool magnitude)
        {
            EffectSettings s = entries[slot].Settings;
            duration = s.DurationBase > 0;
            chance = s.ChanceBase > 0;
            magnitude = s.MagnitudeBaseMax > 0;
            IEntityEffect template = null;
            try
            {
                EntityEffectBroker broker = GameManager.Instance.EntityEffectBroker;
                if (!ReferenceEquals(broker, null) && entries[slot].Key != null) template = broker.GetEffectTemplate(entries[slot].Key);
            }
            catch (System.Exception) { }
            if (template != null)
            {
                duration = template.Properties.SupportDuration;
                chance = template.Properties.SupportChance;
                magnitude = template.Properties.SupportMagnitude;
            }
        }

        // What it comes to, cast at a level: "2 rounds, 8 to 45 points each round."
        public string Comes(int slot, int level)
        {
            EffectSettings s = entries[slot].Settings;
            bool duration, chance, magnitude;
            Has(slot, out duration, out chance, out magnitude);
            return SpellEffects.Comes(entries[slot].Key, duration, chance, magnitude, new[] { s.DurationBase, s.DurationPlus, s.DurationPerLevel, s.ChanceBase, s.ChancePlus, s.ChancePerLevel,
                s.MagnitudeBaseMin, s.MagnitudeBaseMax, s.MagnitudePlusMin, s.MagnitudePlusMax, s.MagnitudePerLevel }, level);
        }

        // Those in at most so many lines this wide: everything if it fits, else without what the levels add
        internal List<string> Summary(int slot, int most, int lines)
        {
            List<string> made = null;
            foreach (bool all in new[] { true, false })
            {
                made = new List<string>();
                foreach (string part in Parts(slot, all))
                    if (made.Count > 0 && PixelCanvas.Width(made[made.Count - 1] + "  " + part) <= most) made[made.Count - 1] += "  " + part;
                    else made.Add(part);
                bool fits = made.Count <= lines;
                foreach (string line in made) fits &= PixelCanvas.Width(line) <= most;
                if (fits) return made;
            }
            if (made.Count > lines) made.RemoveRange(lines, made.Count - lines);
            return made;
        }

        // ---- The stones ----

        // How much brighter a key's stone is than the tablet's round it
        const float KeyStone = 1.12f;
        internal static readonly Color32 GoldLight = new Color32(226, 206, 40, 255), GoldDark = new Color32(60, 52, 0, 255);
        internal static readonly Color32 RedLight = new Color32(188, 62, 38, 255), RedDark = new Color32(58, 10, 4, 255);
        static readonly Color32 TooDear = new Color32(236, 92, 62, 255);

        public static void Key(PixelCanvas c, RectInt r)
        {
            c.Stone(r, KeyStone);
            c.Raised(r);
        }

        // A target's (or an element's) bar: its picture and its name. The chosen one is gold, its picture in colour; one the
        // effects don't allow is greyed
        public void Bar(PixelCanvas c, RectInt r, bool isElement, int i)
        {
            bool on = i == (isElement ? element : target), can = isElement ? elements[i] : targets[i];
            if (on)
            {
                c.Tint(r, PixelCanvas.Gold);
                c.Bevel(r, GoldDark, GoldLight);
            }
            else if (can)
                Key(c, r);
            else
            {
                c.Stone(r, 0.94f);
                c.Raised(r);
            }
            // The painted buttons' faces, inside their bevels
            int wide = isElement ? 14 : 22, high = Mathf.Min(14, r.height - 2);
            int skip = (14 - high) / 2, y = r.y + (r.height - high) / 2;
            var from = on ? new RectInt((isElement ? 24 : 0) + 1, 16 * i + 1 + skip, wide, high) : new RectInt((isElement ? 299 : 275) + 1, 114 + 16 * i + 1 + skip, wide, high);
            c.Picture(r.x + 2, y, PixelCanvas.Load(on ? ColourImg : MakerImg), from, can ? 1f : 0.75f, can ? 0f : 20f);
            string[] words = isElement ? new[] { ElementNames[i] } : TargetNames[i];
            int x = r.x + 2 + wide + (isElement ? 3 : 4), top = r.y + (r.height - 7 * words.Length + 2) / 2;
            for (int k = 0; k < words.Length; k++)
                c.Write(x, top + 7 * k, words[k], on ? PixelCanvas.Pale : can ? PixelCanvas.Yellow : PixelCanvas.Greyed, on ? PixelCanvas.GoldShadow : PixelCanvas.Shadow);
        }

        // An effect's stone: its name and what it does, or for the first empty one Add Effect with its stars
        public void Effect(PixelCanvas c, RectInt r, int slot)
        {
            Key(c, r);
            if (!Filled(slot))
            {
                var stars = new RectInt(245, 115, 26, Mathf.Min(26, r.height - 2));
                c.Picture(r.x + 2, r.y + (r.height - stars.height) / 2, PixelCanvas.Load(MakerImg), stars);
                c.Write(r.x + 35, r.y + (r.height - PixelCanvas.Capital) / 2, "ADD EFFECT", PixelCanvas.Yellow, PixelCanvas.Shadow);
                return;
            }
            int most = r.width - 10, rows = (r.height - 4) / 8;
            string[] title = PixelCanvas.Wrap(effects[slot].ToUpperInvariant(), most, Mathf.Min(2, rows));
            List<string> does = Summary(slot, most, rows - title.Length);
            int used = title.Length + does.Count, y = r.y + (r.height - 8 * used + 3) / 2;
            foreach (string line in title) { c.Write(r.x + 6, y, line, PixelCanvas.Yellow, PixelCanvas.Shadow); y += 8; }
            foreach (string line in does) { c.Write(r.x + 6, y, line, PixelCanvas.Grey, PixelCanvas.Shadow); y += 8; }
        }

        public static readonly string[] ActionTags = { "buySpell", "newSpell", "exit" };
        static readonly string[] actionNames = { "BUY", "NEW", "EXIT" };

        // Buy, New or Exit (red): its picture over its name
        public static void Action(PixelCanvas c, RectInt r, int i)
        {
            bool exit = i == 2;
            if (exit)
            {
                c.Tint(r, PixelCanvas.Red);
                c.Bevel(r, RedLight, RedDark);
            }
            else
                Key(c, r);
            var picture = new RectInt(245, 148 + 16 * i, 22, 14);
            int gap = (r.height - 2 - picture.height - PixelCanvas.Capital) / 3;
            // (the purse and the parchment lie on grey stone in the picture, the door fills it)
            c.Picture(r.x + (r.width - picture.width) / 2, r.y + 1 + gap, PixelCanvas.Load(MakerImg), picture, 1f, 0f, !exit);
            c.WriteCentred(r.x + r.width / 2, r.yMax - 1 - gap - PixelCanvas.Capital, actionNames[i], PixelCanvas.Yellow, exit ? PixelCanvas.RedShadow : PixelCanvas.Shadow);
        }

        // An arrow stepping the icon
        public static void IconArrow(PixelCanvas c, RectInt r, bool left)
        {
            Key(c, r);
            c.Arrow(r.x + (r.width - 4) / 2, r.y + r.height / 2, left, new Color32(38, 38, 42, 255));
        }

        // The spell's name, or what to do about it
        public void Name(PixelCanvas c, RectInt r)
        {
            Key(c, r);
            if (SpellName.On)
            {
                // The box it's typed in, dark, with the place that's typed at
                var box = new RectInt(r.x + 3, r.y + 2, r.width - 6, r.height - 4);
                c.Stone(box, 0.42f);
                c.Sunken(box);
                int at, y = r.y + (r.height - PixelCanvas.Capital) / 2;
                string shown = SpellName.Part(box.width - 10, out at);
                if (shown.Length > 0) c.Write(box.x + 5, y, shown, PixelCanvas.White, PixelCanvas.Shadow);
                else c.Write(box.x + 9, y, SpellName.ToBuy ? "GIVE IT A NAME TO BUY IT" : "TYPE ITS NAME", PixelCanvas.Greyed, PixelCanvas.Shadow);
                for (int i = -1; i <= PixelCanvas.Capital; i++) c.Set(box.x + 4 + at, y + i, PixelCanvas.Yellow);
                return;
            }
            bool named = name.Length > 0;
            c.Write(r.x + 6, r.y + (r.height - PixelCanvas.Capital) / 2, named ? PixelCanvas.Fit(name, r.width - 12) : "NAME THE SPELL", named ? PixelCanvas.Yellow : PixelCanvas.Greyed, PixelCanvas.Shadow);
        }

        internal static bool Exceeds(string cost, string have)
        {
            int a, b;
            return int.TryParse(cost, out a) && int.TryParse(have, out b) && a > b;
        }

        // What the spell costs to buy and to cast, and what the player has of both; a cost beyond that is red
        public void Costs(PixelCanvas c, RectInt r)
        {
            c.Stone(r, 0.86f);
            c.Sunken(r);
            // Two pairs of lines, a groove between them
            int half = r.height / 2, gap = Mathf.Max(8, half * 2 / 5);
            for (int i = 0; i < 2; i++)
            {
                string cost = i == 0 ? goldCost : pointCost, have = i == 0 ? gold : points, unit = i == 0 ? " GOLD" : " SP";
                int y = r.y + i * half + (half - gap - PixelCanvas.Capital + 1) / 2;
                c.Write(r.x + 6, y, i == 0 ? "SPELL COST" : "CASTING COST", PixelCanvas.Yellow, PixelCanvas.Shadow);
                c.WriteRight(r.xMax - 6, y, cost + unit, Exceeds(cost, have) ? TooDear : PixelCanvas.White, PixelCanvas.Shadow);
                c.Write(r.x + 6, y + gap, "YOU HAVE", PixelCanvas.Grey, PixelCanvas.Shadow);
                c.WriteRight(r.xMax - 6, y + gap, have + unit, PixelCanvas.Grey, PixelCanvas.Shadow);
            }
            c.Groove(r.x + 4, r.y + half - 1, r.width - 8);
        }
    }
}
