using System.Reflection;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // DFU's single sprites (flats and loot: DaggerfallBillboard; enemies: DaggerfallMobileUnit; townspeople:
    // MobilePersonBillboard) turn each Update to the direction the camera looks, like its batched trees do in their
    // shaders. In VR every small head turn turns every sprite about its middle. With VRShaders.TreesFaceYou (Settings.txt
    // line 17, the settings window's Sprites Face You) a postfix turns them again, towards the head's position: turning
    // the head turns nothing, and walking past a sprite turns it slowly. Enemies' and townspeople's facing pictures are
    // DFU's own choice, from the camera's position, so they don't change. Each patch is skipped if DFU's method is missing.
    static class SpritesFaceYou
    {
        // Turns t to face the head about the vertical (or fully, for DFU's FaceY billboards). DFU's forward is the
        // way to the camera: it looks along minus the camera's forward.
        public static void Face(Transform t, bool faceY)
        {
            if (!VRShaders.TreesFaceYou || !Application.isPlaying) return;
            Camera camera = Var.VRCamera;
            if (camera == null) return;
            Vector3 toHead = camera.transform.position - t.position;
            if (!faceY) toHead.y = 0f;
            if (toHead.sqrMagnitude < 1e-6f) return;
            t.rotation = Quaternion.LookRotation(toHead);
        }

        public static MethodBase Update<T>() { return AccessTools.Method(typeof(T), "Update"); }
    }

    [HarmonyPatch]
    static class BillboardFaceYouPatch
    {
        // DFU's cached renderer, or GetComponent if this DFU version has no such field
        static readonly System.Func<DaggerfallBillboard, MeshRenderer> Renderer = RendererField();

        static System.Func<DaggerfallBillboard, MeshRenderer> RendererField()
        {
            try
            {
                AccessTools.FieldRef<DaggerfallBillboard, MeshRenderer> field =
                    AccessTools.FieldRefAccess<DaggerfallBillboard, MeshRenderer>("meshRenderer");
                return billboard => field(billboard);
            }
            catch (System.Exception) { return billboard => billboard.GetComponent<MeshRenderer>(); }
        }

        static bool Prepare() { return SpritesFaceYou.Update<DaggerfallBillboard>() != null; }
        static MethodBase TargetMethod() { return SpritesFaceYou.Update<DaggerfallBillboard>(); }

        static void Postfix(DaggerfallBillboard __instance)
        {
            // As DFU: a hidden billboard (an editor marker carrying a treasure's 3D replacement) isn't turned
            MeshRenderer renderer = Renderer(__instance);
            if (renderer == null || !renderer.enabled) return;
            SpritesFaceYou.Face(__instance.transform, __instance.FaceY);
        }
    }

    [HarmonyPatch]
    static class MobileUnitFaceYouPatch
    {
        static bool Prepare() { return SpritesFaceYou.Update<DaggerfallMobileUnit>() != null; }
        static MethodBase TargetMethod() { return SpritesFaceYou.Update<DaggerfallMobileUnit>(); }

        static void Postfix(DaggerfallMobileUnit __instance)
        {
            SpritesFaceYou.Face(__instance.transform, false);
        }
    }

    [HarmonyPatch]
    static class MobilePersonFaceYouPatch
    {
        static bool Prepare() { return SpritesFaceYou.Update<MobilePersonBillboard>() != null; }
        static MethodBase TargetMethod() { return SpritesFaceYou.Update<MobilePersonBillboard>(); }

        static void Postfix(MobilePersonBillboard __instance)
        {
            SpritesFaceYou.Face(__instance.transform, false);
        }
    }
}
