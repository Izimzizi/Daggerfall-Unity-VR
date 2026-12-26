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
    // Choosing a spell's icon in the mod's own looks of the spell maker (SpellEffects.Step.Icon): the tablet's page
    // (Panel3D.SpellPages) and the altar's wheel (SpellAltar.Icons.cs). DFU's window for it, one long black list, stays on
    // top underneath; what's chosen is put into it before it closes, which is how the spell maker gets it from there.
    static class SpellIcons
    {
        static readonly FieldInfo pickerField = AccessTools.Field(typeof(DaggerfallSpellMakerWindow), "iconPicker"), chosenField = AccessTools.Field(typeof(DaggerfallSpellMakerWindow), "selectedIcon"),
            takenField = AccessTools.Field(typeof(SpellIconPickerWindow), "selectedIcon");

        public static bool IsPicker(DaggerfallSpellMakerWindow maker, object window)
        {
            return takenField != null && chosenField != null && pickerField != null && ReferenceEquals(pickerField.GetValue(maker), window);
        }

        // Daggerfall's own icons (key null), then the packs players have
        public class Pack
        {
            public string key, name;
            public int count;
        }

        public static readonly List<Pack> packs = new List<Pack>();
        // The pack that's shown, the spell's icon now, and the first of those shown where there's no room for all
        public static int pack;
        static SpellIcon chosen;
        static int iconsFrom, packsFrom;
        // How many fit: icons on the tablet's page (the altar's wheel has them all), packs on either
        public const int IconPlaces = 70, PackPlaces = 4;
        static SpellIconPickerWindow openFor;

        static SpellIconCollection Collection { get { return VRUIInput.TrackedUI.SpellIconCollection; } }
        public static Pack Shown { get { return packs[pack]; } }

        // Every frame it's open. As it opens, the pack the spell's icon is from is shown
        public static void Read(DaggerfallSpellMakerWindow maker, SpellIconPickerWindow picker)
        {
            chosen = (SpellIcon)chosenField.GetValue(maker);
            if (openFor == picker) return;
            openFor = picker;
            picker.OnClose -= Closed;
            picker.OnClose += Closed;
            packs.Clear();
            packs.Add(new Pack { name = "CLASSIC", count = Collection.SpellIconCount });
            if (Collection.SpellIconPacks != null)
                foreach (KeyValuePair<string, SpellIconCollection.SpellIconPack> pair in Collection.SpellIconPacks)
                    if (pair.Value.icons != null && pair.Value.iconCount > 0)
                        packs.Add(new Pack { key = pair.Key, name = string.IsNullOrEmpty(pair.Value.displayName) ? pair.Key : pair.Value.displayName, count = Mathf.Min(pair.Value.iconCount, pair.Value.icons.Length) });
            pack = Mathf.Max(0, packs.FindIndex(p => p.key != null && p.key == chosen.key));
            // (where there's no room for all: those with the spell's among them)
            iconsFrom = PageOf(Mathf.Max(0, Chosen), Shown.count, IconPlaces);
            packsFrom = PageOf(pack, packs.Count, PackPlaces);
        }

        // The page a number is on: its last place goes on to the next
        static int PageOf(int i, int count, int places) { return count <= places ? 0 : i / (places - 1) * (places - 1); }

        static void Closed() { openFor = null; }

        // Which of the shown pack's is the spell's (-1: it's from another one)
        public static int Chosen
        {
            get { return (Shown.key ?? "") == (chosen.key ?? "") && chosen.index < Shown.count ? chosen.index : -1; }
        }

        public static Texture2D ChosenPicture { get { return Collection.GetSpellIcon(chosen); } }

        public static Texture2D Picture(int i)
        {
            return Shown.key == null ? Collection.GetSpellIcon(i) : Collection.GetSpellIcon(new SpellIcon { key = Shown.key, index = i });
        }

        public static int Hash { get { unchecked { return ((((chosen.key ?? "").GetHashCode() * 31 + chosen.index) * 97 + pack) * 97 + iconsFrom) * 97 + packsFrom; } } }

        // The ones to show; -1: a key that goes on to the rest
        public static List<int> Icons() { return SpellEffects.Some(Shown.count, IconPlaces, iconsFrom); }
        public static List<int> Packs() { return SpellEffects.Some(packs.Count, PackPlaces, packsFrom); }

        public static void MoreIcons()
        {
            SpellEffects.Click();
            iconsFrom = iconsFrom + IconPlaces - 1 < Shown.count ? iconsFrom + IconPlaces - 1 : 0;
        }

        public static void ShowPack(int i)
        {
            SpellEffects.Click();
            if (i < 0) packsFrom = packsFrom + PackPlaces - 1 < packs.Count ? packsFrom + PackPlaces - 1 : 0;
            if (i < 0 || i == pack) return;
            pack = i;
            iconsFrom = PageOf(Mathf.Max(0, Chosen), Shown.count, IconPlaces);
        }

        public static void Take(SpellIconPickerWindow picker, int i)
        {
            SpellEffects.Click();
            takenField.SetValue(picker, (SpellIcon?)new SpellIcon { key = Shown.key, index = i });
            picker.CloseWindow();
        }

        // The spell keeps the one it has
        public static void Back(SpellIconPickerWindow picker)
        {
            SpellEffects.Click();
            takenField.SetValue(picker, null);
            picker.CloseWindow();
        }

        // An icon's key: stone, gold for the spell's, dark where the icon lies on it
        public const int KeySize = 20, IconSize = 16;

        public static void Key(PixelCanvas c, RectInt r, bool on)
        {
            if (on)
            {
                c.Tint(r, PixelCanvas.Gold);
                c.Bevel(r, SpellMakerState.GoldLight, SpellMakerState.GoldDark);
            }
            else
                SpellMakerState.Key(c, r);
            int edge = (KeySize - IconSize) / 2;
            c.Stone(new RectInt(r.x + edge, r.y + edge, r.width - 2 * edge, r.height - 2 * edge), 0.3f);
        }
    }
}
