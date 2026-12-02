using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // A list's arrows move its selection (the class list's), but DFU only scrolls when the selection steps just
    // past the shown rows: with the selection scrolled out of view (by the thumb), stepping it doesn't bring it
    // back. After each step the list scrolls so the selection is shown.
    [HarmonyPatch(typeof(ListBox))]
    public static class ListBoxKeepSelectionShownPatch
    {
        static readonly FieldInfo scrollMode = AccessTools.Field(typeof(ListBox), "verticalScrollMode");

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ListBox.SelectNext))]
        static void AfterNext(ListBox __instance) { Show(__instance); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ListBox.SelectPrevious))]
        static void AfterPrevious(ListBox __instance) { Show(__instance); }

        static void Show(ListBox list)
        {
            // Only lists that scroll a row at a time; the others scroll by pixels
            if (scrollMode == null || scrollMode.GetValue(list).ToString() != "EntryWise") return;
            int rows = list.RowsDisplayed, selected = list.SelectedIndex;
            if (rows <= 0 || selected < 0 || selected >= list.Count) return;
            if (selected < list.ScrollIndex)
                list.ScrollIndex = selected;
            else if (selected > list.ScrollIndex + rows - 1)
                list.ScrollIndex = Mathf.Max(0, selected - rows + 1);
        }
    }
}
