using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Finds what a fingertip press in a DFU window would scroll, for tablet-style drag scrolling (VRUIInput).
    // DFU scrolls everything through the mouse wheel: ListBox and EnchantmentListPicker override
    // MouseScrollUp/Down, and windows subscribe OnMouseScrollUp/Down on the panels that hold their lists
    // (ItemListScroller's item panel, message box and spell icon scrollers, the book reader's page). So a drag
    // is turned into wheel ticks sent at the press position, one per row the finger moves.
    public static class TouchScroll
    {
        // Wheel handlers are field-like events; a subscribed one has a non-null backing field
        static readonly FieldInfo scrollUpEvent = AccessTools.Field(typeof(BaseScreenComponent), "OnMouseScrollUp");
        static readonly FieldInfo scrollDownEvent = AccessTools.Field(typeof(BaseScreenComponent), "OnMouseScrollDown");
        static readonly FieldInfo scrollerRows = AccessTools.Field(typeof(ItemListScroller), "listDisplayUnits");
        static bool warned;

        // Finger travel per wheel tick, in Daggerfall's native pixels, where the list's row height isn't known
        const float DefaultStep = 10f;
        // ... and for a whole-window handler (the book reader turns a page per tick)
        const float WindowStep = 40f;

        static readonly List<BaseScreenComponent> path = new List<BaseScreenComponent>();

        // Whether a press at this layout position (top-left origin pixels) lands on something that scrolls with
        // the wheel and isn't dragged by DFU itself; step is the finger travel per wheel tick, in layout pixels.
        public static bool TryFind(Vector2 cursor, out float step)
        {
            step = 0f;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return false;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window.ParentPanel == null) return false;
            // The automaps zoom with the wheel and pan with drags of their own
            if (window is DaggerfallAutomapWindow || window is DaggerfallExteriorAutomapWindow) return false;
            if (scrollUpEvent == null || scrollDownEvent == null)
            {
                if (!warned) { warned = true; Debug.LogWarning("TouchScroll: BaseScreenComponent wheel events not found; touch scrolling off"); }
                return false;
            }

            BuildPath(window, cursor);

            float native = NativeScale();
            for (int i = path.Count - 1; i >= 0; i--)
            {
                BaseScreenComponent c = path[i];
                // DFU drags these itself (scroll bar thumbs, sliders) or the wheel changes a value
                if (c is VerticalScrollBar || c is HorizontalSlider || c is TextBox) return false;

                ListBox list = c as ListBox;
                if (list != null)
                {
                    int rows = Mathf.Max(1, list.RowsDisplayed);
                    step = Mathf.Max(c.Rectangle.height / rows, native * 4f);
                    return true;
                }
                if (c is EnchantmentListPicker)
                {
                    step = native * DefaultStep;
                    return true;
                }
                if (!HasWheelHandler(c)) continue;
                // A button that takes the wheel cycles a choice (the travel window's toggles)
                if (c is Button) return false;

                ItemListScroller scroller = c.Parent as ItemListScroller;
                if (scroller != null && scrollerRows != null)
                {
                    int rows = Mathf.Max(1, (int)scrollerRows.GetValue(scroller));
                    step = c.Rectangle.height / rows;
                }
                else
                    step = native * (i <= 1 ? WindowStep : DefaultStep);
                return true;
            }
            return false;
        }

        // The DFU scroll bar under this layout position, if any, and whether it's on its thumb (worked out as
        // DFU's DrawScrollBar and Panel3D do: max(10, height * DisplayUnits / TotalUnits), moved by ScrollIndex)
        public static VerticalScrollBar ScrollBarAt(Vector2 cursor, out bool onThumb)
        {
            onThumb = false;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return null;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window.ParentPanel == null) return null;
            BuildPath(window, cursor);
            for (int i = path.Count - 1; i >= 0; i--)
            {
                VerticalScrollBar bar = path[i] as VerticalScrollBar;
                if (bar == null) continue;
                Rect r = bar.Rectangle;
                int total = bar.TotalUnits, shown = bar.DisplayUnits;
                if (total > shown)
                {
                    float height = Mathf.Max(10f, r.height * shown / total);
                    float y = r.y + bar.ScrollIndex * (r.height - height) / (total - shown);
                    onThumb = cursor.y >= y && cursor.y <= y + height;
                }
                return bar;
            }
            return null;
        }

        static void BuildPath(UserInterfaceWindow window, Vector2 cursor)
        {
            path.Clear();
            path.Add(window.ParentPanel);
            FindPath(window.ParentPanel, cursor);
        }

        // The topmost enabled component under the cursor at each level, root first
        static void FindPath(Panel panel, Vector2 cursor)
        {
            BaseScreenComponent hit = null;
            foreach (BaseScreenComponent child in panel.Components)
            {
                // Later components draw over earlier ones
                if (child != null && child.Enabled && child.Rectangle.Contains(cursor))
                    hit = child;
            }
            if (hit == null) return;
            path.Add(hit);
            Panel inner = hit as Panel;
            if (inner != null) FindPath(inner, cursor);
        }

        static bool HasWheelHandler(BaseScreenComponent c)
        {
            return scrollUpEvent.GetValue(c) != null || scrollDownEvent.GetValue(c) != null;
        }

        // Layout pixels per Daggerfall native pixel (the 320x200 panel is fitted inside the screen)
        static float NativeScale()
        {
            return Mathf.Max(1f, Mathf.Min(Screen.width / 320f, Screen.height / 200f));
        }
    }
}
