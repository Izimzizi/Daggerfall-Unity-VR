using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Daggerfall's menu buttons (inventory, spellbook, pause menu...) look pressed in while the laser's
    // trigger or the fingertip holds them down, and for a moment after a click: a dark shade with a
    // sunken bevel (dark top and left edges, light bottom and right), one Daggerfall pixel wide. Most of
    // DFU's buttons are hotspots over their window's background picture, so the picture can't move;
    // the bevel is what makes it read as pushed in.
    [HarmonyPatch(typeof(Button), "Draw")]
    static class ButtonPressEffect
    {
        const float AfterClickSeconds = 0.15f;
        static readonly Color Shade = new Color(0f, 0f, 0f, 0.3f);
        static readonly Color DarkEdge = new Color(0f, 0f, 0f, 0.6f);
        static readonly Color LightEdge = new Color(1f, 1f, 0.85f, 0.3f);

        static readonly AccessTools.FieldRef<BaseScreenComponent, bool> leftHeld =
            AccessTools.FieldRefAccess<BaseScreenComponent, bool>("leftMouseWasHeldDown");

        static Button lastClicked;
        static float lastClickedAt;

        // Clicked within the last moment (Panel3D sinks its key for it too)
        internal static bool RecentlyClicked(Button button)
        {
            return button == lastClicked && Time.unscaledTime - lastClickedAt < AfterClickSeconds;
        }

        internal static void Clicked(Button button)
        {
            lastClicked = button;
            lastClickedAt = Time.unscaledTime;
        }

        static AudioClip clickClip;

        // Daggerfall's button "thonk" (the inventory's), for the world menus
        internal static void PlayClick()
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            if (ui == null) return;
            try { ui.PlayOneShot(DaggerfallWorkshop.SoundClips.ButtonClick); }
            catch (System.Exception e) { Plugin.LoggerInstance.LogWarning("Click sound: " + e.Message); }
        }

        // Something that can't be chosen now was pressed: two dull knocks in the hand (no sound of its own: tried, not wanted)
        const float SecondKnock = 0.09f;
        static float knockAt = -1f;
        static VRHand knockHand;

        internal static void Refuse(VRHand hand)
        {
            VRControls.Haptic(hand, 0.03f, 0.6f);
            knockHand = hand;
            knockAt = Time.unscaledTime + SecondKnock;
        }

        // Once a frame (VRUIInput)
        internal static void Tick()
        {
            if (knockAt < 0f || Time.unscaledTime < knockAt) return;
            knockAt = -1f;
            VRControls.Haptic(knockHand, 0.03f, 0.6f);
        }

        [HarmonyPostfix]
        static void Postfix(Button __instance)
        {
            if (!__instance.Enabled)
                return;
            // Every game button clicks like the inventory's; buttons with a sound of their own keep it
            if (__instance.ClickSound == null)
            {
                if (clickClip == null && VRUIInput.TrackedUI != null)
                    clickClip = VRUIInput.TrackedUI.GetAudioClip(DaggerfallWorkshop.SoundClips.ButtonClick);
                if (clickClip != null)
                    __instance.ClickSound = clickClip;
            }
            bool pressed = (__instance.MouseOverComponent && leftHeld(__instance)) ||
                (__instance == lastClicked && Time.unscaledTime - lastClickedAt < AfterClickSeconds);
            if (!pressed || Panel3D.Shaped(__instance))
                return;

            Rect r = __instance.Rectangle;
            if (r.width < 2f || r.height < 2f)
                return;
            float edge = Mathf.Clamp(Mathf.Round(__instance.Scale.x), 1f, Mathf.Min(r.width, r.height) / 4f);

            Fill(r, Shade);
            Fill(new Rect(r.x, r.y, r.width, edge), DarkEdge);
            Fill(new Rect(r.x, r.y + edge, edge, r.height - edge), DarkEdge);
            Fill(new Rect(r.x + edge, r.yMax - edge, r.width - edge, edge), LightEdge);
            Fill(new Rect(r.xMax - edge, r.y + edge, edge, r.height - 2 * edge), LightEdge);
        }

        // Through DFU's own helper (the mod doesn't reference Unity's IMGUI module)
        static readonly Rect WholeTexture = new Rect(0, 0, 1, 1);
        static void Fill(Rect rect, Color color)
        {
            DaggerfallUI.DrawTextureWithTexCoords(rect, Texture2D.whiteTexture, WholeTexture, true, color);
        }
    }

    // Remembers the clicked button, so a quick click still shows pressed for a moment
    [HarmonyPatch(typeof(BaseScreenComponent), "MouseClick")]
    static class ButtonPressClickPatch
    {
        [HarmonyPostfix]
        static void Postfix(BaseScreenComponent __instance)
        {
            Button button = __instance as Button;
            if (button != null)
                ButtonPressEffect.Clicked(button);
        }
    }
}
