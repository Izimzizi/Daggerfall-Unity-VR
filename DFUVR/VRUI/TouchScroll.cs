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
        // the wheel, isn't dragged by DFU itself and isn't clicked (a button, item slot or list row); step is the finger travel per wheel tick, in layout pixels.
        public static bool TryFind(Vector2 cursor, out float step)
        {
            step = 0f;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return false;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window.ParentPanel == null) return false;
            // The automaps zoom with the wheel and pan with drags of their own
            if (window is DaggerfallAutomapWindow || window is DaggerfallExteriorAutomapWindow) return false;
            // On the travel map's region map a drag pans it (TravelMapVR) and a tap still clicks; an endless
            // step means the drag never sends wheel ticks or coasts
            DaggerfallTravelMapWindow travelMap = window as DaggerfallTravelMapWindow;
            if (travelMap != null && TravelMapVR.OnMap(travelMap, cursor))
            {
                step = float.PositiveInfinity;
                return true;
            }
            if (scrollUpEvent == null || scrollDownEvent == null)
            {
                if (!warned) { warned = true; Debug.LogWarning("TouchScroll: BaseScreenComponent wheel events not found; touch scrolling off"); }
                return false;
            }

            // The class questions' parchment scrolls while its rolled ends are held: those go straight through
            if (OnParchmentRoll(window, cursor)) return false;

            BuildPath(window, cursor);
            // Buttons under the cursor are clicked at once, even under a picture drawn over them (the item
            // icons and labels over ItemListScroller's slot buttons)
            if (ButtonAt(window.ParentPanel, cursor)) return false;

            float native = NativeScale();
            for (int i = path.Count - 1; i >= 0; i--)
            {
                BaseScreenComponent c = path[i];
                // DFU drags these itself (scroll bar thumbs, sliders) or the wheel changes a value
                if (c is VerticalScrollBar || c is HorizontalSlider || c is TextBox) return false;

                // Rows, item slots and buttons are clicked at once: those lists have scroll bars of their own,
                // so a drag only scrolls from where nothing is clicked (a page of text, a message's parchment)
                if (c is Button || c is ListBox || c is EnchantmentListPicker) return false;
                if (!HasWheelHandler(c)) continue;

                ItemListScroller scroller = c.Parent as ItemListScroller;
                if (scroller != null && scrollerRows != null)
                {
                    int rows = Mathf.Max(1, (int)scrollerRows.GetValue(scroller));
                    step = c.Rectangle.height / rows;
                }
                else if (window is CreateCharClassQuestions)
                    step = native;   // its wheel moves the parchment's text a pixel per tick: follow the finger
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

        // Whether a list's rows (a ListBox or EnchantmentListPicker, not a button over it) are under this layout
        // position in the top window
        public static bool ListAt(Vector2 cursor)
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return false;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window.ParentPanel == null) return false;
            BuildPath(window, cursor);
            for (int i = path.Count - 1; i >= 0; i--)
            {
                if (path[i] is Button) return false;
                if (path[i] is ListBox || path[i] is EnchantmentListPicker) return true;
            }
            return false;
        }

        static readonly List<VerticalScrollBar> bars = new List<VerticalScrollBar>();
        static readonly List<Button> buttonsHere = new List<Button>();

        // The scroll arrow under this layout position, if any: a button just above or below a scroll bar and
        // about as wide (as Panel3D raises them), with the bar and which way it scrolls (-1 up, 1 down)
        public static Button ScrollArrowAt(Vector2 cursor, out VerticalScrollBar bar, out int direction)
        {
            bar = null;
            direction = 0;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null) return null;
            UserInterfaceWindow window = ui.UserInterfaceManager.TopWindow as UserInterfaceWindow;
            if (window == null || window.ParentPanel == null) return null;
            bars.Clear();
            buttonsHere.Clear();
            Collect(window.ParentPanel, cursor);
            float pixel = NativeScale();
            foreach (Button button in buttonsHere)
            {
                Rect r = button.Rectangle;
                foreach (VerticalScrollBar b in bars)
                {
                    Rect s = b.Rectangle;
                    float overlap = Mathf.Min(r.xMax, s.xMax) - Mathf.Max(r.xMin, s.xMin);
                    if (overlap < 0.6f * s.width || r.width > s.width + 4f * pixel) continue;
                    float gap = Mathf.Max(s.yMin - r.yMax, r.yMin - s.yMax);
                    // A little looser than Panel3D's: the list pickers' arrows are 3 and 4 pixels from the bar
                    if (gap >= 5f * pixel) continue;
                    bar = b;
                    direction = r.center.y < s.center.y ? -1 : 1;
                    return button;
                }
            }
            return null;
        }

        // Every enabled scroll bar in the tree, and the buttons under the cursor
        static void Collect(Panel panel, Vector2 cursor)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                VerticalScrollBar bar = child as VerticalScrollBar;
                if (bar != null) { bars.Add(bar); continue; }
                Button button = child as Button;
                if (button != null && button.Rectangle.Contains(cursor)) buttonsHere.Add(button);
                Panel inner = child as Panel;
                if (inner != null) Collect(inner, cursor);
            }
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

        static bool ButtonAt(Panel panel, Vector2 cursor)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled || !child.Rectangle.Contains(cursor)) continue;
                if (child is Button || child is ListBox || child is EnchantmentListPicker) return true;
                Panel inner = child as Panel;
                if (inner != null && ButtonAt(inner, cursor)) return true;
            }
            return false;
        }

        static readonly FieldInfo questionScrollField = AccessTools.Field(typeof(CreateCharClassQuestions), "questionScroll");
        // CreateCharClassQuestions.topTextOffset: the rolled part at each end, native pixels
        const float ParchmentRoll = 16f;

        static bool OnParchmentRoll(UserInterfaceWindow window, Vector2 cursor)
        {
            if (!(window is CreateCharClassQuestions) || questionScrollField == null) return false;
            Panel scroll = questionScrollField.GetValue(window) as Panel;
            if (scroll == null) return false;
            Rect r = scroll.Rectangle;
            if (!r.Contains(cursor) || r.height <= 0f) return false;
            float y = (cursor.y - r.y) * scroll.Size.y / r.height;
            return y < ParchmentRoll || y > scroll.Size.y - ParchmentRoll;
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
