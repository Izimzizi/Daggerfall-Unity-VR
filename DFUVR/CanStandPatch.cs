using DaggerfallWorkshop.Game;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // DFU only lets a crouched player stand when nothing is above them: a sphere cast straight up
    // from the CharacterController. That cast also hits trigger colliders and the mod's own objects
    // (hand spheres, sheath and body slots, the held weapon, the UI panel), which in VR are usually
    // above the crouched body, so the player could get stuck crouched. Same cast, minus those.
    [HarmonyPatch(typeof(PlayerHeightChanger), "CanStand")]
    public class CanStandPatch
    {
        static readonly AccessTools.FieldRef<PlayerHeightChanger, CharacterController> controllerRef =
            AccessTools.FieldRefAccess<PlayerHeightChanger, CharacterController>("controller");
        static readonly AccessTools.FieldRef<PlayerHeightChanger, float> standDistanceRef =
            AccessTools.FieldRefAccess<PlayerHeightChanger, float>("camCrouchToStandDist");

        static readonly RaycastHit[] hits = new RaycastHit[16];

        [HarmonyPrefix]
        static bool Prefix(PlayerHeightChanger __instance, ref bool __result)
        {
            CharacterController controller = controllerRef(__instance);
            if (controller == null) return true;

            Ray ray = new Ray(controller.transform.position, Vector3.up);
            int count = Physics.SphereCastNonAlloc(ray, controller.radius, hits, standDistanceRef(__instance),
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            __result = true;
            for (int i = 0; i < count; i++)
            {
                Transform hit = hits[i].transform;
                if (hit == controller.transform || IsModObject(hit)) continue;
                __result = false;
                break;
            }
            return false;
        }

        internal static bool IsModObject(Transform t)
        {
            Transform vrParent = Var.VRParent != null ? Var.VRParent.transform : null;
            for (; t != null; t = t.parent)
            {
                if (t == vrParent) return true;
                string name = t.name;
                if (name == "VRParent" || name == "IdleParent" || name == "VRUI") return true;
            }
            return false;
        }
    }
}
