using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Giving a spell an effect, for the mod's own looks of the spell maker (the tablet's pages, Panel3D.SpellPages, and the
    // altar, SpellAltar). DFU opens a list of every group of effects, then a list of the group's kinds, then a window with
    // eleven numbers. Here it's two steps: Choose, a school of magic, one of its effects and of what (what each does is
    // said), and Set, how long it lasts, its chance and its strength, with what that comes to at the caster's level. The
    // windows on top are still DFU's, its list of groups and its settings window, which hold the numbers and count the
    // costs; an effect that's there already goes straight to Set, which can take it away again. Choosing the spell's icon is
    // a step of the same kind (SpellIcons).
    static class SpellEffects
    {
        // (Name: the spell's name being written, SpellName, for the altar's book; DFU has no window of its own on top then)
        public enum Step { None, Choose, Set, Icon, Name }

        static readonly System.Type makerType = typeof(DaggerfallSpellMakerWindow), editorType = typeof(DaggerfallEffectSettingsEditorWindow);
        static readonly FieldInfo pickerField = AccessTools.Field(makerType, "effectGroupPicker"), editorField = AccessTools.Field(makerType, "effectEditor"),
            entriesField = AccessTools.Field(makerType, "effectEntries"), slotField = AccessTools.Field(makerType, "editOrDeleteSlot"),
            templatesField = AccessTools.Field(typeof(EntityEffectBroker), "magicEffectTemplates"), costField = AccessTools.Field(editorType, "spellCostLabel");

        // Which of the steps a window is, and the spell maker it belongs to
        public static Step StepOf(object window, out DaggerfallSpellMakerWindow maker)
        {
            maker = null;
            if (!(window is DaggerfallListPickerWindow) && !(window is DaggerfallEffectSettingsEditorWindow) && !(window is SpellIconPickerWindow)) return Step.None;
            maker = ((DaggerfallPopupWindow)window).PreviousWindow as DaggerfallSpellMakerWindow;
            if (maker == null) return Step.None;
            if (pickerField != null && ReferenceEquals(pickerField.GetValue(maker), window)) return Step.Choose;
            if (editorField != null && ReferenceEquals(editorField.GetValue(maker), window)) return Step.Set;
            if (SpellIcons.IsPicker(maker, window)) return Step.Icon;
            return Step.None;
        }

        public static Step StepOf(object window)
        {
            DaggerfallSpellMakerWindow maker;
            return StepOf(window, out maker);
        }

        internal static void Click() { DaggerfallUI.Instance.PlayOneShot(DaggerfallWorkshop.SoundClips.ButtonClick); }

        static object Call(DaggerfallSpellMakerWindow maker, string method, params object[] with)
        {
            MethodInfo m = AccessTools.Method(maker.GetType(), method);
            if (m == null) throw new System.Exception("the spell maker has no " + method);
            return m.Invoke(maker, with);
        }

        // ---- Choosing ----

        // One of an effect's kinds (what it damages, the attribute it drains), its name "" when it has only one
        public class Kind
        {
            public IEntityEffect effect;
            public string name;
        }

        public class Group
        {
            public string name, about;
            public readonly List<Kind> kinds = new List<Kind>();
            public bool Single { get { return kinds.Count == 1 && kinds[0].name.Length == 0; } }
        }

        public class School
        {
            public string name, about;
            public readonly List<Group> groups = new List<Group>();
        }

        // In the order they're shown
        static readonly DFCareer.MagicSkills[] schoolSkills =
        {
            DFCareer.MagicSkills.Destruction, DFCareer.MagicSkills.Restoration, DFCareer.MagicSkills.Alteration,
            DFCareer.MagicSkills.Illusion, DFCareer.MagicSkills.Mysticism, DFCareer.MagicSkills.Thaumaturgy,
        };
        static readonly string[] schoolNames = { "DESTRUCTION", "RESTORATION", "ALTERATION", "ILLUSION", "MYSTICISM", "THAUMATURGY", "OTHER" };
        static readonly string[] schoolsAbout =
        {
            "Magic that harms: it wounds, drains and takes for yourself.", "Magic that heals, cures and strengthens.",
            "Magic that changes what a body can do and withstand.", "Magic of light, of shadow and of not being seen.",
            "Magic on magic itself, on locks and on souls.", "Magic that bends nature and minds.", "Magic of no school.",
        };
        // What an effect does whatever its kind, by the start of DFU's key for it: DFU only has a text for each kind
        static readonly Dictionary<string, string> groupsAbout = new Dictionary<string, string>
        {
            { "ContinuousDamage", "Hurts the target again each round, for as long as it lasts." }, { "Damage", "Hurts the target, all at once." },
            { "Drain", "Lowers one of the target's attributes." }, { "Transfer", "Takes points from the target and gives them to the caster." },
            { "Cure", "Rids the target of what ails it." }, { "Fortify", "Raises one of the target's attributes for a while." },
            { "Heal", "Restores what the target has lost, up to its normal level." }, { "ElementalResistance", "Makes the target immune to one kind of damage." },
            { "Chameleon", "Makes the target difficult to see." }, { "Invisibility", "Makes the target invisible." }, { "Shadow", "Blends the target into the shadows." },
            { "Dispel", "Negates magic, or sends undead or Daedra away." }, { "Detect", "Shows the caster what is hidden in front of them." }, { "Pacify", "Calms creatures, so they leave the caster alone." },
        };

        public static readonly List<School> schools = new List<School>();
        static EntityEffectBroker loadedFrom;
        static int loadedCount;
        // The chosen ones; -1: none yet
        public static int school, group = -1;
        // Which part of them is shown when there are too many (mods')
        static int groupsFrom, kindsFrom;

        public static School ChosenSchool { get { return schools[school]; } }
        public static Group Chosen { get { return group >= 0 ? ChosenSchool.groups[group] : null; } }

        // All of the effects spells can be made of, sorted into their schools
        public static void Load()
        {
            EntityEffectBroker broker = GameManager.Instance.EntityEffectBroker;
            IDictionary all = templatesField.GetValue(broker) as IDictionary;
            if (loadedFrom == broker && loadedCount == all.Count) return;
            schools.Clear();
            var made = new School[schoolNames.Length];
            foreach (object value in all.Values)
            {
                IEntityEffect effect = value as IEntityEffect;
                if (effect == null || (effect.Properties.AllowedCraftingStations & MagicCraftingStations.SpellMaker) == 0) continue;
                int at = System.Array.IndexOf(schoolSkills, effect.Properties.MagicSkill);
                if (at < 0) at = schoolNames.Length - 1;
                if (made[at] == null) made[at] = new School { name = schoolNames[at], about = schoolsAbout[at] };
                string name = string.IsNullOrEmpty(effect.GroupName) ? effect.Key : effect.GroupName;
                Group g = made[at].groups.Find(x => x.name == name);
                if (g == null) made[at].groups.Add(g = new Group { name = name });
                g.kinds.Add(new Kind { effect = effect, name = effect.SubGroupName ?? "" });
            }
            foreach (School s in made)
            {
                if (s == null) continue;
                s.groups.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.CurrentCulture));
                foreach (Group g in s.groups)
                {
                    if (g.kinds.Count > 1)
                        foreach (Kind k in g.kinds)
                            if (k.name.Length == 0) k.name = k.effect.DisplayName ?? k.effect.Key;
                    g.kinds.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.CurrentCulture));
                    string key = (g.kinds[0].effect.Key ?? "").Split('-')[0];
                    if (g.Single || !groupsAbout.TryGetValue(key, out g.about)) g.about = About(g.kinds[0].effect);
                }
                schools.Add(s);
            }
            if (schools.Count == 0) throw new System.Exception("there are no effects");
            loadedFrom = broker;
            loadedCount = all.Count;
            school = groupsFrom = kindsFrom = 0;
            group = -1;
        }

        // What an effect does: DFU's text for the spell maker without its title and what its numbers mean
        public static string About(IEntityEffect effect)
        {
            string about = "";
            TextFile.Token[] tokens = effect.SpellMakerDescription;
            if (tokens == null) return about;
            bool first = true;
            foreach (TextFile.Token token in tokens)
            {
                string line = token.text != null ? token.text.Trim() : "";
                if (line.Length == 0) continue;
                bool title = first && !line.EndsWith(".");
                first = false;
                if (title || line.StartsWith("Duration") || line.StartsWith("Chance") || line.StartsWith("Magnitude")) continue;
                about += (about.Length > 0 ? " " : "") + line;
            }
            return about;
        }

        // Which numbers it has, said for before it's chosen
        public static string Sets(IEntityEffect effect)
        {
            EffectProperties p = effect.Properties;
            var parts = new List<string>();
            if (p.SupportDuration) parts.Add("how long it lasts");
            if (p.SupportChance) parts.Add("its chance to work");
            if (p.SupportMagnitude) parts.Add("its strength");
            if (parts.Count == 0) return "";
            string said = parts[0];
            for (int i = 1; i < parts.Count; i++) said += (i == parts.Count - 1 ? " and " : ", ") + parts[i];
            return "You set " + said + ".";
        }

        // What's said while choosing, a paragraph at a time (true: a title), of the chosen effect or a kind of it that's
        // pointed at; before one is chosen, of the school
        public static List<KeyValuePair<string, bool>> Told(Kind kind)
        {
            var said = new List<KeyValuePair<string, bool>>();
            Group g = Chosen;
            if (g == null)
            {
                said.Add(new KeyValuePair<string, bool>(ChosenSchool.name, true));
                said.Add(new KeyValuePair<string, bool>(ChosenSchool.about, false));
                said.Add(new KeyValuePair<string, bool>("Choose one of its effects.", false));
                return said;
            }
            if (kind != null && !g.kinds.Contains(kind)) kind = null;
            said.Add(new KeyValuePair<string, bool>((kind != null && kind.name.Length > 0 ? g.name + ": " + kind.name : g.name).ToUpperInvariant(), true));
            said.Add(new KeyValuePair<string, bool>(kind != null ? About(kind.effect) : g.about, false));
            string sets = Sets((kind ?? g.kinds[0]).effect);
            if (sets.Length > 0) said.Add(new KeyValuePair<string, bool>(sets, false));
            return said;
        }

        public static void ChooseSchool(int i)
        {
            Click();
            if (i == school) return;
            school = i;
            group = -1;
            groupsFrom = kindsFrom = 0;
        }

        public static void ChooseGroup(int i)
        {
            Click();
            if (i == group) return;
            group = i;
            kindsFrom = 0;
        }

        // The ones to show in so many places, by their index; -1 for the place of a key that goes on to the rest
        internal static List<int> Some(int count, int places, int from)
        {
            var some = new List<int>();
            if (count <= places) for (int i = 0; i < count; i++) some.Add(i);
            else
            {
                for (int i = from; i < Mathf.Min(count, from + places - 1); i++) some.Add(i);
                some.Add(-1);
            }
            return some;
        }

        public static List<int> Groups(int places) { return Some(ChosenSchool.groups.Count, places, groupsFrom); }
        public static List<int> Kinds(int places) { return Chosen != null ? Some(Chosen.kinds.Count, places, kindsFrom) : new List<int>(); }

        public static void MoreGroups(int places)
        {
            Click();
            groupsFrom = groupsFrom + places - 1 < ChosenSchool.groups.Count ? groupsFrom + places - 1 : 0;
        }

        public static void MoreKinds(int places)
        {
            Click();
            kindsFrom = kindsFrom + places - 1 < Chosen.kinds.Count ? kindsFrom + places - 1 : 0;
        }

        public static int ChoosingHash { get { return ((school * 97 + group) * 97 + groupsFrom) * 97 + kindsFrom; } }

        public static void Cancel(UserInterfaceWindow picker)
        {
            Click();
            picker.CloseWindow();
        }

        // Into the spell's first empty place, and on to its numbers
        public static void Take(DaggerfallSpellMakerWindow maker, UserInterfaceWindow picker, IEntityEffect effect)
        {
            Click();
            picker.CloseWindow();
            before = null;
            Call(maker, "AddAndEditSlot", effect);
        }

        // An effect that's there: straight to its numbers. False when DFU's window for them has never been set up
        public static bool Edit(DaggerfallSpellMakerWindow maker, int slot)
        {
            var entries = entriesField.GetValue(maker) as EffectEntry[];
            var editor = editorField.GetValue(maker) as DaggerfallEffectSettingsEditorWindow;
            if (entries == null || editor == null || !editor.IsSetup || string.IsNullOrEmpty(entries[slot].Key)) return false;
            Click();
            before = entries[slot];
            slotField.SetValue(maker, slot);
            editor.EffectEntry = entries[slot];
            DaggerfallUI.UIManager.PushWindow(editor);
            return true;
        }

        // ---- Setting ----

        // DFU's eleven numbers: how long it lasts, its chance (each: at first, what's added, every how many levels) and its
        // strength (from, to, added from, to, every how many levels)
        public static readonly string[] SpinnerNames =
        {
            "durationBaseSpinner", "durationPlusSpinner", "durationPerLevelSpinner", "chanceBaseSpinner", "chancePlusSpinner", "chancePerLevelSpinner",
            "magnitudeBaseMinSpinner", "magnitudeBaseMaxSpinner", "magnitudePlusMinSpinner", "magnitudePlusMaxSpinner", "magnitudePerLevelSpinner",
        };
        static readonly FieldInfo[] spinnerFields = System.Array.ConvertAll(SpinnerNames, n => AccessTools.Field(editorType, n));
        static readonly FieldInfo highestField = AccessTools.Field(typeof(UpDownSpinner), "maxValue");

        public const int Parts = 3;
        public static readonly string[] PartNames = { "LASTS", "CHANCE", "STRENGTH" };
        // Instead of a part an effect hasn't got
        public static readonly string[] PartNone = { "HAPPENS AT ONCE", "ALWAYS WORKS", "NOTHING TO SET" };
        public static readonly int[] PartFirst = { 0, 3, 6 };

        // As they are now (Read): the effect, its numbers and how far each can go, which parts it has, its cost
        public static IEntityEffect effect;
        public static readonly int[] values = new int[11], lowest = new int[11], highest = new int[11];
        public static readonly bool[] has = new bool[Parts];
        public static string cost = "";
        // How it was when it was opened, null for a new one
        static EffectEntry? before;
        public static bool IsNew { get { return !before.HasValue; } }

        static UpDownSpinner Spinner(DaggerfallEffectSettingsEditorWindow editor, int i)
        {
            return spinnerFields[i] != null ? spinnerFields[i].GetValue(editor) as UpDownSpinner : null;
        }

        // False when there's no effect to set. Before DFU has set the window up it hasn't got the numbers yet
        public static bool Read(DaggerfallEffectSettingsEditorWindow editor)
        {
            effect = editor.EffectTemplate;
            if (effect == null) return false;
            has[0] = effect.Properties.SupportDuration;
            has[1] = effect.Properties.SupportChance;
            has[2] = effect.Properties.SupportMagnitude;
            for (int i = 0; editor.IsSetup && i < values.Length; i++)
            {
                UpDownSpinner s = Spinner(editor, i);
                values[i] = s.Value;
                lowest[i] = s.MinValue;
                highest[i] = highestField != null ? (int)highestField.GetValue(s) : 100;
            }
            TextLabel label = costField != null ? costField.GetValue(editor) as TextLabel : null;
            cost = label != null ? label.Text : "";
            return true;
        }

        public static string Name { get { return (effect.DisplayName ?? effect.Key).ToUpperInvariant(); } }

        // One of its numbers up or down; false when it can't go further. DFU keeps the lower of two from passing the higher
        public static bool Change(DaggerfallEffectSettingsEditorWindow editor, int i, int by)
        {
            UpDownSpinner s = Spinner(editor, i);
            int was = s.Value;
            s.Value = was + by;
            return s.Value != was;
        }

        // How far a key held down goes at once: faster after a while, in whole fives
        public static int Stride(int value, int direction, int repeats)
        {
            if (repeats < 12) return direction;
            int next = direction > 0 ? (value / 5 + 1) * 5 : ((value + 4) / 5 - 1) * 5;
            return next - value;
        }

        public static bool Changed(DaggerfallEffectSettingsEditorWindow editor)
        {
            if (!before.HasValue) return false;
            EffectSettings a = before.Value.Settings, b = editor.EffectEntry.Settings;
            return a.DurationBase != b.DurationBase || a.DurationPlus != b.DurationPlus || a.DurationPerLevel != b.DurationPerLevel ||
                a.ChanceBase != b.ChanceBase || a.ChancePlus != b.ChancePlus || a.ChancePerLevel != b.ChancePerLevel ||
                a.MagnitudeBaseMin != b.MagnitudeBaseMin || a.MagnitudeBaseMax != b.MagnitudeBaseMax ||
                a.MagnitudePlusMin != b.MagnitudePlusMin || a.MagnitudePlusMax != b.MagnitudePlusMax || a.MagnitudePerLevel != b.MagnitudePerLevel;
        }

        public static void Done(DaggerfallEffectSettingsEditorWindow editor)
        {
            Click();
            editor.CloseWindow();
        }

        public static void Remove(DaggerfallSpellMakerWindow maker, DaggerfallEffectSettingsEditorWindow editor)
        {
            Click();
            Call(maker, "ClearPendingDeleteEffectSlot");
            Call(maker, "UpdateSpellCosts");
            editor.CloseWindow();
        }

        // A new one: back to choosing, without it. One that was there: its numbers as they were
        public static void Back(DaggerfallSpellMakerWindow maker, DaggerfallEffectSettingsEditorWindow editor)
        {
            if (before.HasValue)
            {
                Click();
                editor.EffectEntry = before.Value;
                return;
            }
            Remove(maker, editor);
            Button add = SpellMakerState.Named(maker, "addEffect");
            if (add != null) add.TriggerMouseClick();
        }

        // ---- What it comes to ----

        public static int CasterLevel
        {
            get
            {
                try { return Mathf.Max(1, GameManager.Instance.PlayerEntity.Level); }
                catch (System.Exception) { return 1; }
            }
        }

        // (as DFU works it out when it's cast)
        static int At(int start, int plus, int per, int level) { return start + plus * (level / Mathf.Max(1, per)); }

        // What it does when it's cast at a level: "5 rounds, 8 to 45 points each round"
        public static string Comes(int level) { return Comes(effect.Key, has[0], has[1], has[2], values, level); }

        // values: DFU's eleven numbers, in SpinnerNames' order
        public static string Comes(string key, bool lasts, bool chance, bool strength, int[] values, int level)
        {
            var parts = new List<string>();
            key = key ?? "";
            if (lasts)
            {
                int rounds = At(values[0], values[1], values[2], level);
                parts.Add(rounds + (rounds == 1 ? " round" : " rounds"));
            }
            if (chance) parts.Add(Mathf.Min(100, At(values[3], values[4], values[5], level)) + "% chance to work");
            if (strength)
            {
                int low = At(values[6], values[8], values[10], level), high = At(values[7], values[9], values[10], level);
                parts.Add((low == high ? low.ToString() : low + " to " + high) + (high == 1 ? " point" : " points") + (key.StartsWith("ContinuousDamage") || key.StartsWith("Regenerate") ? " each round" : ""));
            }
            return parts.Count > 0 ? string.Join(", ", parts.ToArray()) + "." : "It happens at once, and always works.";
        }

        // ---- Its stones ----

        // A choice: gold when it's the chosen one
        public static void Choice(PixelCanvas c, RectInt r, string text, bool on, bool centred)
        {
            if (on)
            {
                c.Tint(r, PixelCanvas.Gold);
                c.Bevel(r, SpellMakerState.GoldLight, SpellMakerState.GoldDark);
            }
            else
                SpellMakerState.Key(c, r);
            text = PixelCanvas.Fit(text.ToUpperInvariant(), r.width - 8);
            int y = r.y + (r.height - PixelCanvas.Capital) / 2;
            Color32 colour = on ? PixelCanvas.Pale : PixelCanvas.Yellow, shadow = on ? PixelCanvas.GoldShadow : PixelCanvas.Shadow;
            if (centred) c.WriteCentred(r.x + r.width / 2, y, text, colour, shadow);
            else c.Write(r.x + 6, y, text, colour, shadow);
        }

        // Something to do: red when it takes something away, greyed when it can't be done now
        public static void Deed(PixelCanvas c, RectInt r, string text, bool red, bool can = true)
        {
            if (red)
            {
                c.Tint(r, PixelCanvas.Red);
                c.Bevel(r, SpellMakerState.RedLight, SpellMakerState.RedDark);
            }
            else if (can)
                SpellMakerState.Key(c, r);
            else
            {
                c.Stone(r, 0.94f);
                c.Raised(r);
            }
            c.WriteCentred(r.x + r.width / 2, r.y + (r.height - PixelCanvas.Capital) / 2, text, can ? PixelCanvas.Yellow : PixelCanvas.Greyed, red ? PixelCanvas.RedShadow : PixelCanvas.Shadow);
        }

        // The ink on its parchment, and its red
        public static readonly Color32 Ink = new Color32(52, 30, 12, 255), RedInk = new Color32(118, 22, 8, 255);
    }
}
