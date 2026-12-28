using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // What's there in the game panel's place, for the rest of the mod to ask: the spell maker's altar (SpellAltar) or the potion
    // maker's cauldron (PotionCauldron). (The automap's console is asked by itself, AutomapVR.)
    static class PanelStandIn
    {
        // Once a frame while a window is open (PanelGrab)
        public static void Ensure()
        {
            SpellAltar.Ensure();
            PotionCauldron.Ensure();
        }

        public static bool There { get { return SpellAltar.ReplacesPanel || PotionCauldron.ReplacesPanel; } }

        // DFU doesn't draw this window
        public static bool HidesWindow(UserInterfaceWindow w) { return SpellAltar.HidesWindow(w) || PotionCauldron.HidesWindow(w); }

        // This hand has hold of something of it: no laser, no poking
        public static bool HandOn(VRHand hand) { return SpellAltar.HandOn(hand) || PotionCauldron.HandOn(hand); }

        // This hand's trigger would take hold of something there, not bring out its laser
        public static bool Reaches(VRHand hand) { return PotionCauldron.Reaches(hand); }

        // A hand with its fingertip there points without grip held
        public static bool AutoPoints(VRHand hand, Vector3 tip) { return SpellAltar.AutoPoints(hand, tip); }

        public static void NoLaser() { FloatingStones.NoLaser(); }

        // What the laser is on (world)
        public static bool PointAt(Transform aim, out Vector3 point, out Vector3 normal)
        {
            return PotionCauldron.ReplacesPanel ? PotionCauldron.PointAt(aim, out point, out normal) : SpellAltar.PointAt(aim, out point, out normal);
        }

        // What stops this hand (pointing: its fingertip): which way that faces, and how far past it the hand is (world metres)
        public static bool TryRest(VRHand hand, bool pointing, out Vector3 front, out float past)
        {
            if (PotionCauldron.TryRest(hand, pointing, out front, out past)) return true;
            return pointing && SpellAltar.TryRest(hand, out front, out past);
        }

        // How far round from the tracked hand this one is drawn, and where (both in its tracked transform): something open lies on
        // it that faces the eyes
        public static bool TryTurn(VRHand hand, out Quaternion turn, out Vector3 at) { return PotionCauldron.TryTurn(hand, out turn, out at); }

        // Back in front of the player
        public static void Recenter()
        {
            SpellAltar.Recenter();
            PotionCauldron.Recenter();
        }
    }
}
