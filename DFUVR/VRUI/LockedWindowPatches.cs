using System;
using System.Collections;
using System.Reflection;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Questing;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Utility;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Windows of DFU's that only a key of the PC's keyboard could end, which left a player in a headset stuck in them.

    // The controls windows wait for the key an action is to have, and nothing else gets out of that. A trigger, a
    // fingertip's press or Menu Back ends it, with the key it had. (It goes on waiting for a real one until then.)
    static class KeyWaitCancel
    {
        static bool Cancelled
        {
            get
            {
                return VRControls.TriggerDown(VRHand.Left) || VRControls.TriggerDown(VRHand.Right) || VRUIInput.ButtonDown
                    || VRControls.Up(VRAction.MenuBack);
            }
        }

        // Runs after the frame's windows, so the press that ends it hasn't pressed anything in them
        internal static IEnumerator Wrap(IEnumerator wait, Button button, Action<bool> waiting, Action checkDuplicates)
        {
            string had = button.Label.Text;
            bool first = true;
            while (true)
            {
                // (not the press that started it)
                if (!first && Cancelled)
                {
                    button.Label.Text = had;
                    waiting(false);
                    checkDuplicates();
                    yield break;
                }
                first = false;
                if (!wait.MoveNext()) yield break;
                yield return wait.Current;
            }
        }
    }

    // The keyboard window's, and the mouse window's, which uses it
    [HarmonyPatch(typeof(DaggerfallControlsWindow), nameof(DaggerfallControlsWindow.WaitForKeyPress))]
    static class KeyWaitPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref IEnumerator __result, Button button, Action checkDuplicates, Action<bool> setWaitingForInput)
        {
            __result = KeyWaitCancel.Wrap(__result, button, setWaitingForInput, checkDuplicates);
        }
    }

    [HarmonyPatch(typeof(DaggerfallJoystickControlsWindow), "WaitForKeyPress")]
    static class JoystickKeyWaitPatch
    {
        static readonly MethodInfo setWaiting = AccessTools.Method(typeof(DaggerfallJoystickControlsWindow), "SetWaitingForInput");
        static readonly MethodInfo checkDuplicates = AccessTools.Method(typeof(DaggerfallJoystickControlsWindow), "CheckDuplicates");

        [HarmonyPostfix]
        static void Postfix(DaggerfallJoystickControlsWindow __instance, ref IEnumerator __result, Button button)
        {
            __result = KeyWaitCancel.Wrap(__result, button, on => setWaiting.Invoke(__instance, new object[] { on }), () => checkDuplicates.Invoke(__instance, null));
        }
    }

    // A summoned Daedra's offer is answered with the keys Y and N, with nothing on the screen to press. The press that
    // turned its pages, on the last one, now asks it in a box with DFU's own Yes and No, which do what those keys do.
    [HarmonyPatch(typeof(DaggerfallDaedraSummonedWindow), nameof(DaggerfallDaedraSummonedWindow.Update))]
    static class SummoningAnswerPatch
    {
        static readonly FieldInfo lastChunk = AccessTools.Field(typeof(DaggerfallDaedraSummonedWindow), "lastChunk");
        static readonly FieldInfo answerGiven = AccessTools.Field(typeof(DaggerfallDaedraSummonedWindow), "answerGiven");
        static readonly FieldInfo daedraQuest = AccessTools.Field(typeof(DaggerfallDaedraSummonedWindow), "daedraQuest");
        static readonly MethodInfo handleAnswer = AccessTools.Method(typeof(DaggerfallDaedraSummonedWindow), "HandleAnswer");

        // The window whose last page is up
        static DaggerfallDaedraSummonedWindow lastPage;

        [HarmonyPostfix]
        static void Postfix(DaggerfallDaedraSummonedWindow __instance)
        {
            if (!(bool)lastChunk.GetValue(__instance) || (bool)answerGiven.GetValue(__instance)) return;
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null || ui.UserInterfaceManager.TopWindow != (IUserInterfaceWindow)__instance) return;
            // Not as it comes up: the panel shows only the box once that's open, so nobody would have read the page
            if (lastPage != __instance) { lastPage = __instance; return; }
            if (!InputManager.Instance.GetMouseButtonDown(0)) return;

            var box = new DaggerfallMessageBox(ui.UserInterfaceManager, __instance);
            box.SetText("Do you accept?");
            box.AddButton(DaggerfallMessageBox.MessageBoxButtons.Yes);
            box.AddButton(DaggerfallMessageBox.MessageBoxButtons.No);
            box.OnButtonClick += (sender, button) =>
            {
                sender.CloseWindow();
                Answer(__instance, button == DaggerfallMessageBox.MessageBoxButtons.Yes);
            };
            box.Show();
        }

        // As DaggerfallDaedraSummonedWindow.Update does for the keys
        static void Answer(DaggerfallDaedraSummonedWindow window, bool yes)
        {
            handleAnswer.Invoke(window, new object[] { yes ? QuestMachine.QuestMessages.AcceptQuest : QuestMachine.QuestMessages.RefuseQuest });
            if (yes)
                QuestMachine.Instance.StartQuest((Quest)daedraQuest.GetValue(window));
            else
                GameObjectHelper.CreateFoeSpawner(true, DaggerfallQuestPopupWindow.daedricFoes[UnityEngine.Random.Range(0, 5)], UnityEngine.Random.Range(3, 6), 8f, 64f);
        }
    }
}
