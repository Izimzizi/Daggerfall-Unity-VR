using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Feeds VR keyboard presses straight into DFU instead of sending OS key presses,
    // so typing works with the game window unfocused and never leaks into other apps.
    //
    // DFU text boxes read DaggerfallUI.LastCharacterTyped / LastKeyCode while the top window
    // updates (DaggerfallUI.Update), so one queued key per frame is written into those fields
    // just before that. Some dialogs check Input.GetKeyDown(KeyCode.Return) directly; a
    // transpiler routes those calls through GetKeyDownShim / GetKeyUpShim.
    public static class VRKeyboardInput
    {
        struct VRKey
        {
            public KeyCode keyCode;
            public char character;
        }

        static readonly Queue<VRKey> pending = new Queue<VRKey>();
        static KeyCode currentKey = KeyCode.None;
        static int currentKeyFrame = -1;

        // Maps a VR keyboard button name (System.Windows.Forms.Keys naming, e.g. "A", "D1", "Back") to a key.
        // Returns false for names it doesn't know. With shift a letter is typed in capitals.
        public static bool Enqueue(string keyName, bool shift = false)
        {
            VRKey key;
            if (!TryMapKey(keyName, out key))
                return false;
            if (shift && char.IsLetter(key.character))
                key.character = char.ToUpperInvariant(key.character);
            pending.Enqueue(key);
            return true;
        }

        // What a key writes (SpellName, which types without DFU)
        internal static bool TryGetCharacter(string keyName, bool shift, out char character)
        {
            VRKey key;
            bool known = TryMapKey(keyName, out key);
            character = shift ? char.ToUpperInvariant(key.character) : key.character;
            return known && character != '\0';
        }

        // Called at the start of DaggerfallUI.Update; emits at most one key per frame
        internal static void InjectNextKey(DaggerfallUI ui)
        {
            if (pending.Count == 0)
                return;
            VRKey key = pending.Dequeue();
            currentKey = key.keyCode;
            currentKeyFrame = Time.frameCount;
            if (key.character != '\0')
                lastCharacterTypedRef(ui) = key.character;
            if (key.keyCode != KeyCode.None)
                lastKeyCodeRef(ui) = key.keyCode;
        }

        static readonly AccessTools.FieldRef<DaggerfallUI, char> lastCharacterTypedRef =
            AccessTools.FieldRefAccess<DaggerfallUI, char>("lastCharacterTyped");
        static readonly AccessTools.FieldRef<DaggerfallUI, KeyCode> lastKeyCodeRef =
            AccessTools.FieldRefAccess<DaggerfallUI, KeyCode>("lastKeyCode");

        #region Transpiler shims
        // Key is "down" on the frame it was injected and "up" on the next one, like a real tap
        public static bool GetKeyDownShim(KeyCode key)
        {
            return Input.GetKeyDown(key) || (key == currentKey && Time.frameCount == currentKeyFrame);
        }

        public static bool GetKeyUpShim(KeyCode key)
        {
            return Input.GetKeyUp(key) || (key == currentKey && Time.frameCount == currentKeyFrame + 1);
        }
        #endregion

        static bool TryMapKey(string name, out VRKey key)
        {
            key = new VRKey { keyCode = KeyCode.None, character = '\0' };
            if (string.IsNullOrEmpty(name))
                return false;

            // Letters: typed lowercase, as an unshifted real keyboard would
            if (name.Length == 1 && char.IsLetter(name[0]))
            {
                char upper = char.ToUpperInvariant(name[0]);
                if (upper < 'A' || upper > 'Z')
                    return false;
                key.keyCode = KeyCode.A + (upper - 'A');
                key.character = char.ToLowerInvariant(upper);
                return true;
            }

            // Digits: "D0".."D9" (Forms naming), "Alpha0".."Alpha9" (Unity naming) or a bare digit
            string digits = null;
            if (name.Length == 2 && (name[0] == 'D' || name[0] == 'd') && char.IsDigit(name[1])) digits = name.Substring(1);
            else if (name.Length == 6 && name.StartsWith("Alpha") && char.IsDigit(name[5])) digits = name.Substring(5);
            else if (name.Length == 1 && char.IsDigit(name[0])) digits = name;
            if (digits != null)
            {
                int digit = digits[0] - '0';
                key.keyCode = KeyCode.Alpha0 + digit;
                key.character = digits[0];
                return true;
            }

            switch (name.ToLowerInvariant())
            {
                case "back":
                case "backspace": key.keyCode = KeyCode.Backspace; return true;
                case "enter":
                case "return": key.keyCode = KeyCode.Return; return true;
                case "space": key.keyCode = KeyCode.Space; key.character = ' '; return true;
                case "delete": key.keyCode = KeyCode.Delete; return true;
                case "left": key.keyCode = KeyCode.LeftArrow; return true;
                case "right": key.keyCode = KeyCode.RightArrow; return true;
                case "home": key.keyCode = KeyCode.Home; return true;
                case "end": key.keyCode = KeyCode.End; return true;
                case "escape": key.keyCode = KeyCode.Escape; return true;
                case "oemminus":
                case "minus": key.keyCode = KeyCode.Minus; key.character = '-'; return true;
                case "oemperiod":
                case "period": key.keyCode = KeyCode.Period; key.character = '.'; return true;
                case "oemcomma":
                case "comma": key.keyCode = KeyCode.Comma; key.character = ','; return true;
                case "oemquotes":
                case "oem7":
                case "quote": key.keyCode = KeyCode.Quote; key.character = '\''; return true;
                default: return false;
            }
        }
    }

    [HarmonyPatch(typeof(DaggerfallUI), "Update")]
    public class VRKeyboardInjectPatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallUI __instance)
        {
            SpellName.TypeFrom(__instance);
            VRKeyboardInput.InjectNextKey(__instance);
        }
    }

    // Dialogs that read Enter (and the class questionnaire's A/B/C) with Input.GetKeyDown/GetKeyUp directly
    [HarmonyPatch]
    public class VRKeyboardDirectKeyPatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            System.Type[] windows =
            {
                typeof(DaggerfallInputMessageBox),
                typeof(DaggerfallMessageBox),
                typeof(CreateCharNameSelect),
                typeof(DaggerfallUnitySaveGameWindow),
                typeof(CreateCharClassQuestions),
                typeof(DaggerfallTravelMapWindow),
                typeof(DaggerfallWorkshop.Game.UserInterface.DaggerfallBankingWindow),
            };
            foreach (System.Type window in windows)
            {
                MethodInfo update = AccessTools.Method(window, "Update");
                if (update != null && update.DeclaringType == window)
                    yield return update;
                else
                    Debug.LogWarning("VRKeyboardDirectKeyPatch: no Update on " + window.Name);
            }
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            MethodInfo getKeyDown = AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) });
            MethodInfo getKeyUp = AccessTools.Method(typeof(Input), nameof(Input.GetKeyUp), new[] { typeof(KeyCode) });
            MethodInfo downShim = AccessTools.Method(typeof(VRKeyboardInput), nameof(VRKeyboardInput.GetKeyDownShim));
            MethodInfo upShim = AccessTools.Method(typeof(VRKeyboardInput), nameof(VRKeyboardInput.GetKeyUpShim));
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call)
                {
                    MethodInfo called = instruction.operand as MethodInfo;
                    if (called == getKeyDown) { instruction.operand = downShim; replaced++; }
                    else if (called == getKeyUp) { instruction.operand = upShim; replaced++; }
                }
                yield return instruction;
            }
            if (replaced == 0)
                Debug.LogWarning("VRKeyboardDirectKeyPatch: no Input.GetKeyDown/GetKeyUp(KeyCode) calls found in " + original.DeclaringType.Name + ".Update");
        }
    }
}
