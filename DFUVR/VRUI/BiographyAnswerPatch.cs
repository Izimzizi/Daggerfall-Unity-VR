using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The biography's answer buttons (149x24) cover the little square at the left that lights up and the text
    // box beside it. Only the square is the button: each one is narrowed to it after Setup. Its answer text is a
    // child label placed beyond it, which DFU still draws (children aren't clipped to their parent).
    // Panel3D raises the square as a key and sinks the text box a little (Panel3D.BiographyRecess).
    [HarmonyPatch(typeof(CreateCharBiography), "Setup")]
    public static class BiographyAnswerPatch
    {
        // The square with its bevel, Daggerfall pixels from the button's left (BIOG00I0.IMG: x 10 to 23)
        public const float SquareWidth = 14f;
        public const float Height = 24f;
        static readonly FieldInfo answerButtons = AccessTools.Field(typeof(CreateCharBiography), "answerButtons");

        [HarmonyPostfix]
        static void Postfix(CreateCharBiography __instance)
        {
            Button[] buttons = answerButtons != null ? answerButtons.GetValue(__instance) as Button[] : null;
            if (buttons == null)
            {
                Debug.LogWarning("BiographyAnswerPatch: answer buttons not found; they stay as wide as their text");
                return;
            }
            foreach (Button button in buttons)
                if (button != null && Mathf.Approximately(button.Size.x, 149f))
                    button.Size = new Vector2(SquareWidth, button.Size.y);
        }

        // The left of the square's face in the art, Daggerfall pixels across the window: 11 in the left column,
        // 161 in the right (the art's columns are 150 apart, the buttons 149)
        public static float SquareLeft(Button button)
        {
            return button.Position.x < 100f ? 11f : 161f;
        }

        public static bool IsAnswer(Button button)
        {
            return button != null && Mathf.Approximately(button.Size.x, SquareWidth) && Mathf.Approximately(button.Size.y, Height);
        }
    }
}
