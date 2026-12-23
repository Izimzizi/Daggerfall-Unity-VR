using System;
using UnityEngine;

namespace DFUVR
{
    public enum VRHand { Left = 0, Right = 1 }

    // Named VR actions. With SteamVR Input each one is a named, rebindable action in SteamVR's
    // controller-binding screen (see BepInEx/plugins/DFUVR_Input/actions.json), so none of this
    // touches the player's DFU keyboard bindings.
    public enum VRAction
    {
        // Gameplay (active while no DFU window is open)
        Run, Crouch, Jump, Inventory, CastSpell, RecastSpell, UseMagicItem,
        Pause, QuickMenu, PauseOrQuickMenu,
        TravelMap, AutoMap, Journal, CharacterSheet, Rest, Transport,
        CycleInteractionMode, StealMode, GrabMode, InfoMode, TalkMode,
        QuickSave, QuickLoad,
        // Not bound to one input: holding the VR settings chord (one button on each hand) for half a second
        VRSettings,
        // Not bound to one input: clicking the settings chord (both together, let go before it opens the window)
        Recenter,
        // Menus (active while a DFU window is open)
        MenuSelect, MenuBack, MenuInfo,
        Count
    }

    // Single place every part of the mod reads controller input from.
    // Backends: SteamVR Input (preferred: named actions, per-controller default bindings, tip pose)
    // or Unity XR CommonUsages as a fallback for non-OpenVR runtimes.
    public static class VRControls
    {
        public const float TriggerPressThreshold = 0.8f;
        public const float TriggerReleaseThreshold = 0.3f;
        // Holding PauseOrQuickMenu this long opens the quick menu instead of pausing
        const float LongPressSeconds = 0.5f;
        // Holding the settings chord on both hands this long opens the VR settings window
        const float ChordHoldSeconds = 0.5f;
        // After one hand presses its chord button, how long its other actions wait for the other hand
        const float ChordWindowSeconds = 0.2f;

        // Raw per-frame state written by the backends
        internal static readonly bool[] rawActions = new bool[(int)VRAction.Count];
        internal static Vector2 rawMove, rawTurn, rawMenuScroll;
        internal static readonly float[] rawTrigger = new float[2];
        internal static readonly bool[] rawGrip = new bool[2];
        // Fingers resting on the controller (capacitive touch), and whether the controller reports it
        internal static readonly bool[] rawIndexTouch = new bool[2], rawThumbTouch = new bool[2];
        internal static readonly bool[] rawIndexTouchKnown = new bool[2], rawThumbTouchKnown = new bool[2];
        // Each hand's own thumbstick, whatever it's bound to besides, and whether the controller's binding has it
        internal static readonly Vector2[] rawStick = new Vector2[2];
        internal static readonly bool[] rawStickKnown = new bool[2];
        // The VR settings chord button on each hand (both thumbsticks in, or View + Menu on Steam Frame)
        internal static readonly bool[] rawSettingsChord = new bool[2];

        static readonly bool[] held = new bool[(int)VRAction.Count];
        static readonly bool[] prevHeld = new bool[(int)VRAction.Count];
        // Set when the active action set switches while a button is held, so that the press
        // which opened (or closed) a window doesn't also fire in the newly active set
        static readonly bool[] suppressed = new bool[(int)VRAction.Count];
        static readonly bool[] triggerHeld = new bool[2], prevTriggerHeld = new bool[2];
        static readonly bool[] grip = new bool[2], prevGrip = new bool[2];

        static int lastUpdateFrame = -1;
        static bool menuSetActive;
        static float pauseOrQuickMenuPressTime = -1;
        static bool pauseTap, quickMenuFromHold;
        static bool loggedBackend;

        // Settings chord state (ResolveSettingsChord)
        static readonly bool[] prevRaw = new bool[(int)VRAction.Count], rawBeforeChord = new bool[(int)VRAction.Count];
        static readonly bool[] deferred = new bool[(int)VRAction.Count];
        static readonly bool[] prevChord = new bool[2];
        static float deferUntil, chordStart = -1;
        static bool chordFired, chordLatched, prevChordAny;
        static readonly bool[] stickClicked = new bool[2];
        static readonly float[] chordDownAt = new float[2];

        public static bool UsingSteamVRInput { get { return SteamVRInputBackend.Ready; } }

        public static VRHand Dominant { get { return Var.leftHanded ? VRHand.Left : VRHand.Right; } }
        public static VRHand OffHand { get { return Var.leftHanded ? VRHand.Right : VRHand.Left; } }

        public static Vector2 Move { get { Update(); return rawMove; } }
        public static Vector2 Turn { get { Update(); return rawTurn; } }
        public static Vector2 MenuScroll { get { Update(); return rawMenuScroll; } }

        // This hand's thumbstick. A binding from before it had an action of its own only has the menus' scroll stick.
        public static Vector2 Stick(VRHand hand)
        {
            Update();
            return rawStickKnown[(int)hand] ? rawStick[(int)hand] : rawMenuScroll;
        }

        // This hand's thumbstick is pressed in (the settings chord's button: on Steam Frame also View or Menu), and has been
        // clicked: let go within half a second without the other hand's, so it isn't the chord. It's read whatever else the
        // click does, so only for where it does nothing: the automap.
        public static bool StickPressed(VRHand hand) { Update(); return rawSettingsChord[(int)hand]; }
        public static bool StickClicked(VRHand hand) { Update(); return stickClicked[(int)hand]; }

        // Ignore an action until its button is released (e.g. the press that closed something)
        public static void SuppressUntilReleased(VRAction action)
        {
            Update();
            suppressed[(int)action] = true;
        }

        public static bool Get(VRAction action) { Update(); return held[(int)action]; }
        public static bool Down(VRAction action) { Update(); return held[(int)action] && !prevHeld[(int)action]; }
        public static bool Up(VRAction action) { Update(); return !held[(int)action] && prevHeld[(int)action]; }

        public static float Trigger(VRHand hand) { Update(); return rawTrigger[(int)hand]; }
        public static bool TriggerHeld(VRHand hand) { Update(); return triggerHeld[(int)hand]; }
        public static bool TriggerDown(VRHand hand) { Update(); return triggerHeld[(int)hand] && !prevTriggerHeld[(int)hand]; }

        public static bool Grip(VRHand hand) { Update(); return grip[(int)hand]; }
        public static bool GripDown(VRHand hand) { Update(); return grip[(int)hand] && !prevGrip[(int)hand]; }

        // The index finger is on the trigger. Without touch sensing, only while the trigger is pressed a little.
        public static bool IndexOnTrigger(VRHand hand)
        {
            Update();
            int h = (int)hand;
            return rawIndexTouchKnown[h] ? rawIndexTouch[h] || rawTrigger[h] > 0.05f : rawTrigger[h] > 0.05f;
        }

        // The thumb is on the stick, the face buttons or the thumb rest. Without touch sensing it counts as resting.
        public static bool ThumbResting(VRHand hand)
        {
            Update();
            int h = (int)hand;
            return !rawThumbTouchKnown[h] || rawThumbTouch[h];
        }

        // Rotation and position of the pointing direction relative to the controller's raw pose.
        // SteamVR defines a "tip" pose per controller model, which is what fixes the laser angle.
        // The manual pitch from calibration (Var.laserPitchOffset) is added on top.
        public static void GetPointerOffset(VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            Update();
            if (!SteamVRInputBackend.TryGetPointerOffset(hand, out position, out rotation))
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
            }
            rotation = rotation * Quaternion.Euler(Var.laserPitchOffset, 0, 0);
        }

        public static void Haptic(VRHand hand, float durationSeconds, float amplitude = 0.5f)
        {
            try
            {
                if (SteamVRInputBackend.Ready)
                    SteamVRInputBackend.Haptic(hand, durationSeconds, amplitude);
                else
                    XRInputBackend.Haptic(hand, durationSeconds, amplitude);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Haptics failed: " + e.Message);
            }
        }

        // Safe to call many times per frame; only the first call reads the hardware
        public static void Update()
        {
            if (lastUpdateFrame == Time.frameCount)
                return;
            lastUpdateFrame = Time.frameCount;

            Array.Copy(held, prevHeld, held.Length);
            Array.Copy(triggerHeld, prevTriggerHeld, 2);
            Array.Copy(grip, prevGrip, 2);

            bool uiOpen = VRUIInput.IsUIOpen();

            Array.Clear(rawActions, 0, rawActions.Length);
            rawMove = rawTurn = rawMenuScroll = Vector2.zero;
            rawTrigger[0] = rawTrigger[1] = 0;
            rawGrip[0] = rawGrip[1] = false;
            Array.Clear(rawIndexTouch, 0, 2);
            Array.Clear(rawThumbTouch, 0, 2);
            Array.Clear(rawIndexTouchKnown, 0, 2);
            Array.Clear(rawThumbTouchKnown, 0, 2);
            Array.Clear(rawSettingsChord, 0, 2);
            Array.Clear(rawStick, 0, 2);
            Array.Clear(rawStickKnown, 0, 2);

            if (SteamVRInputBackend.TryInit() && SteamVRInputBackend.Read(uiOpen))
            {
                LogBackend("SteamVR Input");
            }
            else
            {
                XRInputBackend.Read(uiOpen);
                LogBackend("Unity XR (fallback)");
            }

            ResolvePauseOrQuickMenu();
            ResolveSettingsChord(uiOpen);

            // Switching between gameplay and menu actions: ignore whatever is still held until it's released
            if (uiOpen != menuSetActive)
            {
                menuSetActive = uiOpen;
                for (int i = 0; i < rawActions.Length; i++)
                    if (rawActions[i] || held[i]) suppressed[i] = true;
            }
            for (int i = 0; i < rawActions.Length; i++)
            {
                if (suppressed[i] && !rawActions[i]) suppressed[i] = false;
                held[i] = rawActions[i] && !suppressed[i] && !deferred[i];
            }

            for (int h = 0; h < 2; h++)
            {
                if (!triggerHeld[h] && rawTrigger[h] >= TriggerPressThreshold) triggerHeld[h] = true;
                else if (triggerHeld[h] && rawTrigger[h] <= TriggerReleaseThreshold) triggerHeld[h] = false;
                grip[h] = rawGrip[h];
            }
        }

        // One input that pauses on a tap and opens the quick menu on a hold, for controllers
        // with few buttons. Folded into the plain Pause / QuickMenu actions.
        static void ResolvePauseOrQuickMenu()
        {
            bool pressed = rawActions[(int)VRAction.PauseOrQuickMenu];
            float now = Time.unscaledTime;
            pauseTap = false;
            if (pressed)
            {
                if (pauseOrQuickMenuPressTime < 0) pauseOrQuickMenuPressTime = now;
                if (now - pauseOrQuickMenuPressTime >= LongPressSeconds) quickMenuFromHold = true;
            }
            else
            {
                if (pauseOrQuickMenuPressTime >= 0 && !quickMenuFromHold)
                    pauseTap = true;
                pauseOrQuickMenuPressTime = -1;
                quickMenuFromHold = false;
            }
            rawActions[(int)VRAction.Pause] |= pauseTap;
            rawActions[(int)VRAction.QuickMenu] |= quickMenuFromHold;
        }

        // Both hands holding their settings chord button for ChordHoldSeconds fires VRAction.VRSettings;
        // pressing both and letting go sooner fires VRAction.Recenter (on the release).
        // The chord buttons also have their own actions (run, crouch, quick menu, pause), which must not
        // fire as part of the chord: whatever started together with one hand's chord button waits up
        // to ChordWindowSeconds for the other hand (a quick tap still arrives, a moment late), and
        // everything pressed while a chord is held stays suppressed until it's released.
        static void ResolveSettingsChord(bool uiOpen)
        {
            float now = Time.unscaledTime;
            bool left = rawSettingsChord[0], right = rawSettingsChord[1];
            bool any = left || right, both = left && right;
            bool pressed = (left && !prevChord[0]) || (right && !prevChord[1]);
            int settings = (int)VRAction.VRSettings, recenter = (int)VRAction.Recenter;

            bool fire = false, click = false;
            // Both down together and one let go before the hold opened the settings window: a click (recentre)
            if (!both && chordStart >= 0 && !chordFired && now - chordStart < ChordHoldSeconds)
                click = true;
            // The click and the hold both work with a DFU window open too (the settings window opens over it)
            if (both)
            {
                if (chordStart < 0) chordStart = now;
                chordLatched = true;
                if (!chordFired && now - chordStart >= ChordHoldSeconds)
                    chordFired = true;
                fire = chordFired;
            }
            else
                chordStart = -1;
            // Released by both hands for two frames in a row: the release frame's own events
            // (a pause tap on letting go of Menu) are still part of the chord
            if (!any && !prevChordAny)
            {
                chordLatched = false;
                chordFired = false;
            }

            for (int h = 0; h < 2; h++)
            {
                if (rawSettingsChord[h] && !prevChord[h]) chordDownAt[h] = now;
                stickClicked[h] = !rawSettingsChord[h] && prevChord[h] && !chordLatched && now - chordDownAt[h] < ChordHoldSeconds;
            }

            Array.Copy(rawActions, rawBeforeChord, rawActions.Length);
            if (pressed && !both && !uiOpen)
            {
                for (int i = 0; i < rawActions.Length; i++)
                    if (rawActions[i] && !prevRaw[i]) deferred[i] = true;
                deferUntil = now + ChordWindowSeconds;
            }

            if (chordLatched)
            {
                for (int i = 0; i < rawActions.Length; i++)
                {
                    if (rawActions[i]) suppressed[i] = true;
                    deferred[i] = false;
                }
            }
            else
            {
                for (int i = 0; i < rawActions.Length; i++)
                {
                    if (!deferred[i]) continue;
                    // Let go before the window ended: still a press, for one frame
                    if (!rawActions[i]) { rawActions[i] = true; deferred[i] = false; }
                    else if (now >= deferUntil) deferred[i] = false;
                }
            }

            rawActions[settings] = fire;
            suppressed[settings] = false;
            rawActions[recenter] = click;
            suppressed[recenter] = false;
            Array.Copy(rawBeforeChord, prevRaw, prevRaw.Length);
            prevChord[0] = left;
            prevChord[1] = right;
            prevChordAny = any;
        }

        static void LogBackend(string name)
        {
            if (loggedBackend) return;
            loggedBackend = true;
            Plugin.LoggerInstance.LogInfo("VR input backend: " + name);
        }
    }

    // Drives VRControls.Update every frame even while DFU's InputManager is paused (menus open)
    public class VRControlsDriver : MonoBehaviour
    {
        static VRControlsDriver instance;

        public static void Ensure()
        {
            if (instance != null) return;
            GameObject go = new GameObject("DFUVR_VRControls");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<VRControlsDriver>();
        }

        void Update()
        {
            VRControls.Update();
            HeadsetRate.Tick();
        }
    }
}
