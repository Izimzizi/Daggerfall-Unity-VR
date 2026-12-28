using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // The menus' laser is the second way to press things. They're within a fingertip's reach, and a beam that's always
    // there is in the way of that, so it's away until a trigger is pulled: that pull only brings it out, in that hand, and
    // the ones after it click. It goes again as soon as the hand points with a finger or takes hold of something, a finger
    // is on a menu, or it hasn't been used for a while. Everything that aims or clicks with a laser asks here (SPC draws
    // it, VRUIInput and WorldMenu find what it's on). The Player page's Laser has it out all the time instead (Always).
    static class MenuLaser
    {
        // Settings.txt line 20
        internal static bool Always;

        // The hand it's out in (-1: neither), and whether the pull that brought it out is still held
        static int hand = -1;
        static bool calling;
        static float usedAt, aimedAt;
        static int updated = -1;
        // The last frame each hand's fingertip was at a menu
        static readonly int[] fingerAt = { -10, -10 };

        // Away again after so long without a press, and pointing at no menu (seconds)
        const float Idle = 8f, Astray = 2.5f;
        const float StickMoved = 0.2f;

        static bool Finger(int h) { return Time.frameCount - fingerAt[h] <= 1; }

        // Told each frame: a hand's fingertip is at a menu, and the laser is on one
        internal static void AtFinger(VRHand which) { fingerAt[(int)which] = Time.frameCount; }
        internal static void OnMenu() { aimedAt = Time.unscaledTime; }

        internal static string Name { get { return Always ? "Always On" : "Pull Trigger"; } }

        // This hand's laser is there
        internal static bool Out(VRHand which)
        {
            Update();
            return Always ? !Finger((int)which) : hand == (int)which;
        }

        // The hand it's out in while it isn't always there, or null
        internal static VRHand? OutIn { get { Update(); return hand >= 0 ? (VRHand?)hand : null; } }

        // Its trigger, as the laser's: not the pull that only brought it out
        internal static bool Held(VRHand which) { return Out(which) && !calling && VRControls.TriggerHeld(which); }
        internal static bool Down(VRHand which) { return Out(which) && !calling && VRControls.TriggerDown(which); }

        // The trigger or the menus' select button
        internal static bool PressHeld(VRHand which) { return Out(which) && !calling && (VRControls.TriggerHeld(which) || VRControls.Get(VRAction.MenuSelect)); }
        internal static bool PressDown(VRHand which) { return Out(which) && !calling && (VRControls.TriggerDown(which) || VRControls.Down(VRAction.MenuSelect)); }

        // Menu Info with the laser
        internal static bool InfoHeld(VRHand which) { return Out(which) && !calling && VRControls.Get(VRAction.MenuInfo); }

        // A pull that takes hold of something with this hand's laser: while the other's holds on to it, this one may join
        // without being brought out first
        internal static bool Takes(VRHand which)
        {
            VRHand other = which == VRHand.Left ? VRHand.Right : VRHand.Left;
            return Down(which) || !Always && VRControls.TriggerDown(which) && Held(other);
        }

        // Both hands' lasers may take hold by grip (the travel map's pinch): it's out in one of them
        internal static bool Gripping { get { Update(); return Always || hand >= 0; } }

        // Without a laser the menus' scroll stick still scrolls what the hand points at
        internal static bool Scrolls { get { return VRControls.MenuScroll.magnitude > StickMoved || Mathf.Abs(VRControls.Turn.y) > StickMoved; } }

        static bool TravelMap
        {
            get
            {
                DaggerfallUI ui = VRUIInput.TrackedUI;
                return ui != null && ui.UserInterfaceManager != null && ui.UserInterfaceManager.TopWindow is DaggerfallTravelMapWindow;
            }
        }

        // This hand is doing something else: pointing (grip held; on the travel map two grips pinch with the lasers), or
        // holding a menu, the automap's globe, a dial or the wheel of icons, or typing
        static bool Busy(VRHand which)
        {
            return VRControls.Grip(which) && !TravelMap || PanelGrip.Holding(which) || AutomapVR.HandOn(which) || PanelStandIn.HandOn(which);
        }

        // Once a frame, before anything is aimed at
        static void Update()
        {
            if (updated == Time.frameCount) return;
            updated = Time.frameCount;
            if (Always)
            {
                hand = -1;
                calling = false;
                return;
            }
            bool window = VRUIInput.IsUIOpen(), menu = WorldMenu.AnyOpen;
            float now = Time.unscaledTime;
            if (hand >= 0)
            {
                VRHand own = (VRHand)hand;
                bool held = VRControls.TriggerHeld(own) || VRControls.Get(VRAction.MenuSelect) || VRControls.Get(VRAction.MenuInfo);
                if (!held) calling = false;
                if (held || VRControls.Grip(own)) usedAt = aimedAt = now;
                if (!window && !menu || Busy(own) || Finger(0) || Finger(1) || now - usedAt > Idle || now - aimedAt > Astray) hand = -1;
                // (a drag with it isn't interrupted)
                else if (held && !calling) return;
            }
            if (!window && !menu) return;
            for (int h = 0; h < 2; h++)
                if (h != hand && VRControls.TriggerDown((VRHand)h)) Bring((VRHand)h, window);
            if (hand < 0 && !Finger(0) && !Finger(1) && (VRControls.Down(VRAction.MenuSelect) || VRControls.Down(VRAction.MenuInfo)))
                Bring(VRUIInput.ActiveHand, window);
        }

        static void Bring(VRHand which, bool window)
        {
            if (Busy(which) || PanelStandIn.Reaches(which) || VRUIInput.AimOf(which) == null) return;
            // The game's windows take either hand's; the mod's own menus the main hand's. With only the quick menu open the
            // trigger is the game's too, unless it's aimed at the menu
            if (!window || VRSettingsWindow.Welcoming)
            {
                if (which != VRControls.Dominant) return;
                if (!VRSettingsWindow.Blocking && !WorldMenu.LaserMeets(VRUIInput.AimOf(which))) return;
            }
            hand = (int)which;
            calling = true;
            usedAt = aimedAt = Time.unscaledTime;
            VRControls.Haptic(which, 0.01f, 0.25f);
        }
    }
}
