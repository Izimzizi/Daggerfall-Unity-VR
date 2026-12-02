using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The fast travel window (DaggerfallTravelPopUp) fitted to its picture, for 3D menus and the fingertip.
    //
    // Its picture TRAV0I04.IMG is 223x96 Daggerfall pixels, drawn over a 223x97 panel at (49, 28), so each art row
    // is 97/96 of a pixel tall. DFU's Begin and Exit hotspots (222,98 and 222,112, 48x10) sit inside the drawn
    // buttons, so their keys cut the pictures; after Setup they're moved onto the drawn buttons exactly (art x 171
    // to the right edge, rows 66-79 and 81-94).
    //
    // Each choice (cautiously/recklessly, foot/horse/ship, inns/camp out) is a button over its whole row. Only the
    // little square at the row's left is a button now: each is narrowed to the square with its light frame (art 6x6,
    // the red square inside it, where DFU moves its green "on" picture). Panel3D raises those as toggle keys that
    // stay half down while their choice is on (IsOn). DFU's handlers set the choice from which button was pressed,
    // so pressing one that's on keeps it on, like a radio button.
    [HarmonyPatch(typeof(DaggerfallTravelPopUp), "Setup")]
    public static class TravelPopupPatch
    {
        const float PanelX = 49f, PanelY = 28f, RowScale = 97f / 96f;

        static readonly FieldInfo beginField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "beginButton");
        static readonly FieldInfo exitField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "exitButton");
        static readonly FieldInfo cautiousField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "cautiousToggleButton");
        static readonly FieldInfo recklessField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "recklessToggleButton");
        static readonly FieldInfo footField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "footHorseToggleButton");
        static readonly FieldInfo shipField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "shipToggleButton");
        static readonly FieldInfo innField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "innToggleButton");
        static readonly FieldInfo campField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "campOutToggleButton");
        // The green "on" pictures DFU moves onto the chosen choice's lamp, and where it moves them
        static readonly FieldInfo colorSizeField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "colorPanelSize");
        static readonly string[] lampFields = { "cautiousPanelPos", "recklessPanelPos", "footPos", "shipPos", "innPanelPos", "campoutPos" };
        static readonly FieldInfo speedPanelField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "speedToggleColorPanel");
        static readonly FieldInfo transportPanelField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "transportToggleColorPanel");
        static readonly FieldInfo sleepPanelField = AccessTools.Field(typeof(DaggerfallTravelPopUp), "sleepToggleColorPanel");

        // Art rects (x, y, width, height in TRAV0I04.IMG's pixels)
        static readonly Rect BeginArt = new Rect(171, 66, 52, 14);
        static readonly Rect ExitArt = new Rect(171, 81, 52, 14);
        const float SquareSize = 6f;
        const float LampOverlap = 0.25f;
        const float LeftSquare = 2f, RightSquare = 115f;
        const float FirstRow = 24f, SecondRow = 34f, NightRow = 56f;

        static DaggerfallTravelPopUp popup;
        static Button begin, exit, cautious, reckless, foot, ship, inn, camp;

        [HarmonyPostfix]
        static void Postfix(DaggerfallTravelPopUp __instance)
        {
            popup = __instance;
            begin = Get(beginField);
            exit = Get(exitField);
            cautious = Get(cautiousField);
            reckless = Get(recklessField);
            foot = Get(footField);
            ship = Get(shipField);
            inn = Get(innField);
            camp = Get(campField);

            Place(begin, BeginArt);
            Place(exit, ExitArt);
            Place(cautious, Square(LeftSquare, FirstRow));
            Place(reckless, Square(LeftSquare, SecondRow));
            Place(foot, Square(RightSquare, FirstRow));
            Place(ship, Square(RightSquare, SecondRow));
            Place(inn, Square(LeftSquare, NightRow));
            Place(camp, Square(RightSquare, NightRow));
            FitLamps();
        }

        // DFU's green "on" pictures are 4.75 pixels square a quarter pixel right of the red lamps (4x4, a pixel
        // inside each square), so the red showed down one edge; they're fitted to the lamps exactly
        static void FitLamps()
        {
            Vector2[] lamps =
            {
                Lamp(LeftSquare, FirstRow), Lamp(LeftSquare, SecondRow), Lamp(RightSquare, FirstRow),
                Lamp(RightSquare, SecondRow), Lamp(LeftSquare, NightRow), Lamp(RightSquare, NightRow),
            };
            // A quarter pixel more to the right and below: DFU rounds rects to the UI texture's pixels, which left
            // a line of red there on some lamps
            Vector2 size = new Vector2(SquareSize - 2f + LampOverlap, (SquareSize - 2f) * RowScale + LampOverlap);
            for (int i = 0; i < lampFields.Length; i++)
            {
                FieldInfo field = AccessTools.Field(typeof(DaggerfallTravelPopUp), lampFields[i]);
                if (field != null) field.SetValue(popup, lamps[i]);
            }
            if (colorSizeField != null) colorSizeField.SetValue(popup, size);
            FitLamp(speedPanelField, popup.SpeedCautious ? lamps[0] : lamps[1], size);
            FitLamp(transportPanelField, popup.TravelShip ? lamps[3] : lamps[2], size);
            FitLamp(sleepPanelField, popup.SleepModeInn ? lamps[4] : lamps[5], size);
        }

        static Vector2 Lamp(float squareX, float squareY)
        {
            return new Vector2(PanelX + squareX + 1f, PanelY + (squareY + 1f) * RowScale);
        }

        static void FitLamp(FieldInfo field, Vector2 position, Vector2 size)
        {
            Panel panel = field != null ? field.GetValue(popup) as Panel : null;
            if (panel == null) return;
            panel.Position = position;
            panel.Size = size;
        }

        static Button Get(FieldInfo field)
        {
            Button button = field != null && popup != null ? field.GetValue(popup) as Button : null;
            if (button == null)
                Debug.LogWarning("TravelPopupPatch: a travel window button wasn't found; it keeps DFU's rect");
            return button;
        }

        static Rect Square(float x, float y)
        {
            return new Rect(x, y, SquareSize, SquareSize);
        }

        // Art pixels to the window's native pixels (the art's rows are stretched by 97/96)
        static void Place(Button button, Rect art)
        {
            if (button == null) return;
            float top = PanelY + art.y * RowScale, bottom = PanelY + (art.y + art.height) * RowScale;
            button.Position = new Vector2(PanelX + art.x, top);
            button.Size = new Vector2(art.width, bottom - top);
        }

        // One of the choices' squares
        public static bool IsToggle(Button button)
        {
            return button != null && popup != null &&
                (button == cautious || button == reckless || button == foot || button == ship || button == inn || button == camp);
        }

        // Whether a choice's square is the one switched on
        public static bool IsOn(Button button)
        {
            if (popup == null || button == null) return false;
            if (button == cautious) return popup.SpeedCautious;
            if (button == reckless) return !popup.SpeedCautious;
            if (button == ship) return popup.TravelShip;
            if (button == foot) return !popup.TravelShip;
            if (button == inn) return popup.SleepModeInn;
            if (button == camp) return !popup.SleepModeInn;
            return false;
        }
    }
}
