using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using DaggerfallConnect;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Formulas;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.Questing;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using HarmonyLib.Tools;
using UnityEngine;
using UnityEngine.EventSystems;
using static DaggerfallWorkshop.Game.InputManager;
using static UnityEngine.GraphicsBuffer;
using UnityEngine.XR;
using UnityEngine.XR.Provider;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Game.MagicAndEffects.MagicEffects;

namespace DFUVR
{

    
    //initialize UI
    [HarmonyPatch(typeof(DaggerfallUI), "Start")]
    public class MenuPatch : MonoBehaviour
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallUI __instance)
        {
            __instance.StartCoroutine(UI.Spawn());
            
            

        }
    }
    //needed for UI. attaches a render texture reference to the UI
    [HarmonyPatch(typeof(GameManager), "Start")]
    public class CalibratePatch : MonoBehaviour
    {
        [HarmonyPostfix]
        static void Postfix(GameManager __instance)
        {
            __instance.StartCoroutine(UI.CalibrateDelayed());

        }
    }

    //this patch fixes the orientation of moving npcs
    [HarmonyPatch(typeof(MobilePersonBillboard), "Start")]
    public class MobileNPCOrientationFix
    {
        [HarmonyPostfix]
        static void Postfix(MobilePersonBillboard __instance)
        {
            AccessTools.Field(typeof(MobilePersonBillboard), "mainCamera").SetValue(__instance, Var.VRCamera);


        }
    }
    //This adjusts the time to be properly formatted on the watch.
    [HarmonyPatch(typeof(DaggerfallDateTime), "ShortTimeString")]
    public class ShortTimeStringPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallDateTime __instance, ref string __result)
        {
            __result = string.Format("{0:00}:{1:00} {2:00} {3} 3E{4}", __instance.Hour, __instance.Minute, __instance.Day + 1, __instance.MonthName, __instance.Year);
            return false;

        }
    }

    // Spells and arrows go off on the first collider they touch, and only what has an entity on that very object is
    // hit. The mod's hands, weapons, body slots, sheath and menus have colliders flat Daggerfall Unity doesn't, so
    // every missile, whoever sent it, flies through all of those. A missile also spends its first physics step at the
    // world's origin (DFU puts it at the caster in its first Update), where the mod keeps its spare weapon models.
    [HarmonyPatch(typeof(DaggerfallMissile), "Start")]
    public class SpawnMissilePatch : MonoBehaviour
    {
        static readonly List<Collider> own = new List<Collider>();

        // Everything the mod adds round the player. The player's own body isn't in it: that's what enemies aim at.
        static List<Collider> OwnColliders()
        {
            own.Clear();
            AddFrom(Var.VRParent);
            AddFrom(Var.body);
            AddFrom(Var.weaponObject);
            AddFrom(Var.offHandWeaponObject);
            AddFrom(GameObject.Find("VRUI"));
            foreach (HandObject handObject in Var.handObjects.Values)
                AddFrom(handObject.gameObject);
            foreach (HandObject handObject in Var.handObjectsByName.Values)
                AddFrom(handObject.gameObject);
            return own;
        }

        static void AddFrom(GameObject root)
        {
            if (root == null) return;
            foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                if (collider.enabled && !(collider is CharacterController))
                    own.Add(collider);
        }

        [HarmonyPostfix]
        static void Postfix(DaggerfallMissile __instance)
        {
            // The missile's own sphere, and an arrow's model
            List<Collider> mine = OwnColliders();
            foreach (Collider missile in __instance.GetComponentsInChildren<Collider>())
                if (missile.enabled)
                    foreach (Collider collider in mine)
                        Physics.IgnoreCollision(collider, missile);

            GameObject goModel = (GameObject)AccessTools.Field(typeof(DaggerfallMissile), "goModel").GetValue(__instance);
            //Vector3 direction = (Vector3)AccessTools.Field(typeof(DaggerfallMissile), "direction").GetValue(__instance);

            //goModel.transform.localPosition=Var.rightHand.transform.position+new Vector3(1,0,0);
            //goModel.transform.localRotation=Var.rightHand.transform.rotation;
            //Physics.IgnoreCollision(Var.rightHand.GetComponent<Collider>(), goModel.GetComponent<Collider>());

            //goModel.layer = 0;
            //Transform rightHandTransform = Var.rightHand.transform;

            ////// Set the arrow's rotation to match the right hand's rotation
            ////goModel.transform.localRotation = rightHandTransform.rotation;

            //// Set the arrow's position to be 1 meter in front of the hand's position
            //Vector3 spawnOffset = rightHandTransform.right * 1f;  // 1 meter in front of the hand
            //goModel.transform.localPosition = rightHandTransform.position + spawnOffset;
            //goModel.layer = __instance.gameObject.layer;
            //Plugin.LoggerInstance.LogInfo("Pointig towards" + Var.rightHand.transform.forward);
            //Ensure the arrow's collider ignores the hand's collider



            if (goModel == null)
                return;
            MeshFilter arrowMesh = goModel.GetComponent<MeshFilter>();
            if (arrowMesh != null && arrowMesh.sharedMesh != null)
            {
                ArrowModelAlign align = __instance.gameObject.AddComponent<ArrowModelAlign>();
                align.model = goModel.transform;
                align.centre = arrowMesh.sharedMesh.bounds.center;
            }

            // The player's own arrows leave from the hand, so they mustn't hit the body behind it. Enemies' must be able to.
            Collider arrowCollider = goModel.GetComponent<Collider>();
            Collider playerCollider = GameManager.Instance.PlayerObject.GetComponent<Collider>();
            if (arrowCollider != null && playerCollider != null && __instance.Caster == GameManager.Instance.PlayerEntityBehaviour)
                Physics.IgnoreCollision(playerCollider, arrowCollider);

            //Plugin.LoggerInstance.LogInfo("Bowed");
            //Var.debugSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            //Var.debugSphere.GetComponent<Collider>().enabled = false;

            //__instance.gameObject.AddComponent <CollisionFixMissile>();

            //AccessTools.Field(typeof(DaggerfallMissile), "direction").SetValue(__instance,Var.rightHand.transform.forward);

        }
    }

    [HarmonyPatch(typeof(PlayerDeath), "PlayerEntity_OnDeath")]
    public class PlayerDeathPatch : MonoBehaviour
    {
        static void Prefix(PlayerDeath __instance)
        {
            HeldWeapons.Clear();
        }
    }

    //[HarmonyPatch(typeof(DaggerfallMissile), "Start")]
    //public class SpawnMissileCameraPatch : MonoBehaviour
    //{
    //    [HarmonyPrefix]
    //    static void Prefix(DaggerfallMissile __instance)
    //    {


    //    }
    //}
    //[HarmonyPatch(typeof(DaggerfallMissile), "DoCollision")]
    //public static class DebugImpact
    //{
    //    [HarmonyPrefix]
    //    static void Prefix(DaggerfallMissile __instance, Collision collision, Collider other)
    //    {
    //        Plugin.LoggerInstance.LogInfo("Entered Missile hit");
    //        try
    //        {
    //            Plugin.LoggerInstance.LogInfo("Hit Something: " + other.gameObject.name);
    //        }
    //        catch (Exception e) { }
    //        try
    //        {
    //            Plugin.LoggerInstance.LogInfo("Hit Something: " + collision.gameObject.name);


    //        }
    //        catch { }
    //    }
    //}
    //[HarmonyPatch(typeof(DaggerfallMissile), "DoMissile")]
    //public static class DebugImpactTrigger
    //{
    //    [HarmonyPostfix]
    //    static void Postfix(DaggerfallMissile __instance)
    //    {


    //        GameObject goModel = (GameObject)AccessTools.Field(typeof(DaggerfallMissile), "goModel").GetValue(__instance);
    //        __instance.transform.position = goModel.transform.position;
    //        Plugin.LoggerInstance.LogInfo(__instance.transform.position);
    //    }
    //}
    //[HarmonyPatch(typeof(DaggerfallMissile), "Update")]
    //public static class DebugUpdateMissile
    //{
    //    [HarmonyPostfix]
    //    static void Postfix(DaggerfallMissile __instance)
    //    {
    //        //AccessTools.Field(typeof(DaggerfallMissile),"impactDetected").SetValue(__instance,false);
    //        //GameObject myBillboard = (GameObject)AccessTools.Field(typeof(DaggerfallMissile), "myBillboard").GetValue(__instance);
    //        //Plugin.LoggerInstance.LogInfo(__instance.transform.position);
    //        //__instance.GetComponent<Collider>().transform.position = __instance.transform.position;
    //        //Var.debugSphere.transform.position = __instance.GetComponent<Collider>().transform.position;//__instance.transform.position;
    //    }
    //}
    //[HarmonyPatch(typeof(DaggerfallAction), "UserInputHandler")]
    //public class HideAfterInputPatch : MonoBehaviour
    //{
    //    [HarmonyPostfix]
    //    static void Postfix(UserInterfaceManager __instance)
    //    {
    //        Var.activeWindowCount--;
    //        //Plugin.LoggerInstance.LogInfo(Var.activeWindowCount);
    //        if (Var.activeWindowCount < 2)
    //        {
    //            //Plugin.LoggerInstance.LogInfo("Exited Window");
    //            GameObject vrui = GameObject.Find("VRUI");
    //            GameObject laserPointer = GameObject.Find("LaserPointer");
    //            GameObject idleParent;
    //            if (GameObject.Find("IdleParent") == null)
    //            {
    //                idleParent = new GameObject("IdleParent");
    //                idleParent.transform.position = Vector3.zero;

    //                //This is the HUD
    //                idleParent.AddComponent<HUDSpawner>();
    //            }
    //            else
    //            {
    //                idleParent = GameObject.Find("IdleParent");

    //            }

    //            vrui.transform.SetParent(idleParent.transform);
    //            laserPointer.transform.SetParent(idleParent.transform);
    //            vrui.transform.localPosition = Vector3.zero;
    //            vrui.transform.localRotation = Quaternion.identity;
    //            laserPointer.transform.localPosition = Vector3.zero;
    //        }

    //    }

    //}
    //[HarmonyPatch(typeof(DaggerfallAction), "ShowTextWithInput")]
    //public class InputNotifPatch : MonoBehaviour
    //{
    //    [HarmonyPostfix]
    //    static void Postfix(UserInterfaceManager __instance)
    //    {
    //        //Plugin.LoggerInstance.LogInfo("Entered Window");
    //        GameObject vrui = GameObject.Find("VRUI");
    //        GameObject laserPointer = GameObject.Find("LaserPointer");
    //        GameObject vrParent = GameObject.Find("VRParent");
    //        vrui.transform.SetParent(vrParent.transform);
    //        laserPointer.transform.SetParent(vrParent.transform);
    //        CoroutineRunner.Instance.StartRoutine(PushPatch.Waiter1());
    //        //laserPointer.transform.localPosition = Vector3.zero;
    //        Var.activeWindowCount++;

    //    }

    //}
    //shows UI, recalibrates its position and repositions the player so that enemies can actually hit them
    [HarmonyPatch(typeof(UserInterfaceManager), "PushWindow")]
    public class PushPatch : MonoBehaviour
    {
        private static PushPatch __pInstance; 

        void Awake()
        {
            __pInstance = this;
        }

        // Whether this window is the first one over the HUD. Asked of DFU's own stack, not counted: DFU also closes
        // windows that aren't there any more (a court's fine, a quest taken with a Talk button), which a count
        // of pushes and pops takes for one more closed.
        [HarmonyPrefix]
        static void Prefix(UserInterfaceManager __instance, out bool __state)
        {
            __state = PopPatch.NoWindow(__instance);
        }

        [HarmonyPostfix]
        static void Postfix(UserInterfaceManager __instance, bool __state)
        {
            //Plugin.LoggerInstance.LogInfo("Entered Window");
            GameObject vrui = GameObject.Find("VRUI");
            GameObject laserPointer = GameObject.Find("LaserPointer");
            GameObject vrParent = GameObject.Find("VRParent");
            // Title menu: no VR rig, the panel stays where UI.Spawn put it
            if (vrui == null || laserPointer == null || vrParent == null)
                return;
            vrui.transform.SetParent(vrParent.transform);
            laserPointer.transform.SetParent(vrParent.transform);
            if (__state)
                CoroutineRunner.Instance.StartRoutine(Waiter1());
            //laserPointer.transform.localPosition = Vector3.zero;

        }
        //static IEnumerator Waiter1()
        //{
        //    //Plugin.LoggerInstance.LogInfo("Started Coroutine");
        //    GameObject vrui = GameObject.Find("VRUI");
        //    yield return new WaitForSecondsRealtime(0.2f);
        //    //vrui.transform.localPosition = Var.VRCamera.transform.localPosition + new Vector3(0, 0, 2f);
        //    Transform vrCameraTransform = Var.VRCamera.transform;
        //    Vector3 uiPositionInFront = vrCameraTransform.position + vrCameraTransform.forward * 2f;
        //    vrui.transform.localPosition = vrui.transform.parent.InverseTransformPoint(uiPositionInFront);
        //    vrui.transform.rotation = Quaternion.LookRotation(vrui.transform.position - vrCameraTransform.position);
        //}
        public static IEnumerator Waiter1()
        {
            GameObject vrui = GameObject.Find("VRUI");
            //delay is strictly necessary.
            yield return new WaitForSecondsRealtime(0.2f);
            // After the rig is recentred (the head over the character, facing its way), or a few seconds
            float giveUp = Time.realtimeSinceStartup + 10f;
            while (!Recenter.Done && Time.realtimeSinceStartup < giveUp)
                yield return null;
            // In front of the player, pulled in front of walls (triggers and the mod's own objects don't count).
            // Not once the window has closed again meanwhile: the panel is parked then
            if (VRUIInput.IsUIOpen())
                PanelGrab.PlaceInFront(vrui.transform, Var.VRCamera.transform, PanelGrab.DefaultDistance);
            /*
            Transform vrCameraTransform = Var.VRCamera.transform;
            Vector3 forwardFlat = Vector3.ProjectOnPlane(vrCameraTransform.forward, Vector3.up).normalized;
            Vector3 uiPositionInFront = vrCameraTransform.position + forwardFlat * 1.5f;
            vrui.transform.localPosition = vrui.transform.parent.InverseTransformPoint(uiPositionInFront);
            Vector3 lookDirection = uiPositionInFront - vrCameraTransform.position;
            lookDirection.y = 0; 
            vrui.transform.rotation = Quaternion.LookRotation(lookDirection);
            FixObstruction(vrui);
            */


            // The rig itself is recentred by Recenter (once the head is tracked, before this panel is placed)
            Var.VRParent = GameObject.Find("VRParent");

            //GameObject playerAdvanced = GameObject.Find("PlayerAdvanced");
            //GameObject smoothTransform = GameObject.Find("SmoothFollower");
            //GameObject vrParent = GameObject.Find("VRParent");
            //Transform originalParent = vrParent.transform.parent;
            //GameObject tempObject = new GameObject("tempObject");


            //tempObject.transform.position = playerAdvanced.transform.position;
            //tempObject.transform.rotation = playerAdvanced.transform.rotation;
            //vrParent.transform.parent = tempObject.transform;

            //CharacterController characterController = playerAdvanced.GetComponent<CharacterController>();
            //characterController.enabled = false;

            //playerAdvanced.transform.position = new Vector3(Var.VRCamera.transform.position.x, playerAdvanced.transform.position.y, Var.VRCamera.transform.position.z);
            //playerAdvanced.transform.rotation = Quaternion.Euler(0, Var.VRCamera.transform.eulerAngles.y, 0);
            //smoothTransform.transform.localPosition = Vector3.zero;

            //vrParent.transform.parent = smoothTransform.transform;
            //vrParent.transform.localPosition = new Vector3(0, vrParent.transform.localPosition.y, 0);
            //characterController.center = Vector3.zero;
            //characterController.enabled = true;

            //GameObject.Destroy(tempObject);
            //GameObject playerAdvanced = GameObject.Find("PlayerAdvanced");
            //GameObject smoothTransform = GameObject.Find("SmoothFollower");
            //GameObject vrParent = GameObject.Find("VRParent");
            //Transform originalParent = vrParent.transform.parent;
            //GameObject tempObject = new GameObject("tempObject");

            //tempObject.transform.position = playerAdvanced.transform.position;
            //tempObject.transform.rotation = playerAdvanced.transform.rotation;

            //vrParent.transform.parent = tempObject.transform;
            //CharacterController characterController = playerAdvanced.GetComponent<CharacterController>();
            //characterController.enabled = false;

            //Vector3 vrCameraLocalOffset = Var.VRCamera.transform.localPosition;
            //playerAdvanced.transform.position = new Vector3(
            //    Var.VRCamera.transform.position.x - vrCameraLocalOffset.x,
            //    playerAdvanced.transform.position.y,
            //    Var.VRCamera.transform.position.z - vrCameraLocalOffset.z
            //);

            //playerAdvanced.transform.rotation = Quaternion.Euler(0, Var.VRCamera.transform.eulerAngles.y, 0);
            //smoothTransform.transform.localPosition = Vector3.zero;
            //vrParent.transform.parent = smoothTransform.transform;
            //vrParent.transform.localPosition = new Vector3(0, vrParent.transform.localPosition.y, 0);

            //characterController.center = Vector3.zero;
            //characterController.enabled = true;
            //GameObject.Destroy(tempObject);


            //var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            //sphere.GetComponent<Collider>().enabled = false;
            //sphere.transform.position = GameObject.Find("PlayerAdvanced").transform.position;

            //var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            //cube.GetComponent<Collider>().enabled = false;
            //cube.transform.position = Camera.main.transform.position;

            //var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            //capsule.GetComponent<Collider>().enabled = false;
            //capsule.transform.position=Var.VRCamera.transform.position;

            //to fix the hitboxes of levers being too small
            if (GameObject.Find("Dungeon") != null)
            {
                GameObject dungeon = GameObject.Find("Dungeon");

                DaggerfallAction[] actions=dungeon.GetComponentsInChildren<DaggerfallAction>();

                foreach (DaggerfallAction action in actions)
                {
                    if (action.gameObject.GetComponent<BoxCollider>() == null)
                    {

                        BoxCollider boxCollider = action.gameObject.AddComponent<BoxCollider>();
                        boxCollider.isTrigger = true;
                        boxCollider.size = new Vector3(1, 1, 1);

                    }
                }
            }

            Var.body.GetComponent<BodyRotationController>().ResetRotation();



        }
        //This prevents the UI from spawning inside of an object.
        static void FixObstruction(GameObject vrui)
        {
            Transform vrCameraTransform = Var.VRCamera.transform;
            Ray ray = new Ray(vrCameraTransform.position, vrui.transform.position - vrCameraTransform.position);
            RaycastHit hit;

            int layerMask = ~LayerMask.GetMask("Automap");

            if (Physics.Raycast(ray, out hit, Mathf.Infinity, layerMask))
            {
                
                if (hit.transform != vrui.transform)
                {
                    //Plugin.LoggerInstance.LogInfo($"Obstruction found: {hit.transform.name}");

                    Vector3 newUIPosition = hit.point + hit.normal * 0.1f; 
                    vrui.transform.position = newUIPosition;
                    Vector3 lookDirection = newUIPosition - vrCameraTransform.position;
                    lookDirection.y = 0; 
                    vrui.transform.rotation = Quaternion.LookRotation(lookDirection);
                }
            }
        }

    }
    
    //[HarmonyPatch(typeof(DaggerfallUI), "PopupMessage")]
    //public class PopuphPatch : MonoBehaviour
    //{
    //    [HarmonyPostfix]
    //    static void Postfix(DaggerfallUI __instance)
    //    {
    //        Plugin.LoggerInstance.LogInfo("Entered Window");
    //        GameObject vrui = GameObject.Find("VRUI");
    //        GameObject laserPointer = GameObject.Find("LaserPointer");
    //        GameObject vrParent = GameObject.Find("VRParent");
    //        vrui.transform.SetParent(vrParent.transform);
    //        laserPointer.transform.SetParent(vrParent.transform);

    //    }

    //}

    //hides UI when all windows are closed
    [HarmonyPatch(typeof(UserInterfaceManager), "PopWindow")]
    public class PopPatch : MonoBehaviour
    {
        // Nothing but the HUD is open
        public static bool NoWindow(UserInterfaceManager manager)
        {
            return manager.TopWindow == null || manager.TopWindow is DaggerfallHUD;
        }

        [HarmonyPostfix]
        static void Postfix(UserInterfaceManager __instance)
        {
            // Title menu: no VR rig. Parking the panel here would hide the startup menu when a window over
            // it (Mods, Settings) closes.
            if (GameObject.Find("VRParent") == null)
                return;
            if (NoWindow(__instance))
            {
                //Plugin.LoggerInstance.LogInfo("Exited Window");
                GameObject vrui = GameObject.Find("VRUI");
                GameObject laserPointer = GameObject.Find("LaserPointer");
                GameObject idleParent;
                if (GameObject.Find("IdleParent") == null)
                {
                    idleParent = new GameObject("IdleParent");
                    idleParent.transform.position = Vector3.zero;
                    // The wrist HUD (WristHUD) reads DFU's UI texture directly; nothing films this spot
                }
                else
                {
                    idleParent = GameObject.Find("IdleParent");

                }

                vrui.transform.SetParent(idleParent.transform);
                vrui.transform.localPosition=Vector3.zero;
                vrui.transform.localRotation = Quaternion.identity;
                // The laser stays on the hand (its tracked pose is relative to VRParent) so the
                // wrist quick menu and VR settings window can use it; SPC hides the line when nothing needs pointing at.
            }

        }

    }
    //handles most vr input, calibration mode and fixes some necessary settings.
    [HarmonyPatch(typeof(InputManager), "Update")]
    public class ControllerPatch : MonoBehaviour
    {
        // Height, floor, world scale and laser tilt are set straight from the VR settings window's Player page
        // (no calibration mode), each saved as it changes

        static void ApplyHeight()
        {
            GameObject vrparent = GameObject.Find("VRParent");
            if (vrparent != null)
                vrparent.transform.localPosition = new Vector3(vrparent.transform.localPosition.x, (float)Var.heightOffset, vrparent.transform.localPosition.z);
        }

        // Moves the VR rig up by change metres (world)
        static void RaiseRig(float change, string what)
        {
            Var.heightOffset += change;
            ApplyHeight();
            Plugin.LoggerInstance.LogInfo(what + ": offset " + Var.heightOffset.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        }

        // Moves the VR rig so SteamVR's floor (the tracking origin) is the game's floor: the cellar's on the
        // title menu, the character's feet in game. For standing players whose SteamVR floor is set up right.
        public static void MatchFloor()
        {
            GameObject vrparent = GameObject.Find("VRParent");
            if (vrparent == null) return;
            float floor, eye;
            if (!LoadingRoom.TryGetFloor(out floor, out eye))
            {
                CharacterController controller = GameManager.HasInstance ? GameManager.Instance.PlayerController : null;
                if (controller == null) return;
                if (GameManager.Instance.PlayerMotor.IsCrouching)
                {
                    Plugin.LoggerInstance.LogInfo("Match floor skipped: player is crouching");
                    return;
                }
                Transform t = controller.transform;
                floor = t.TransformPoint(controller.center).y - controller.height * 0.5f * t.lossyScale.y;
            }
            RaiseRig(floor - vrparent.transform.position.y, "Match floor");
        }

        public static void MatchFloorAndSave()
        {
            MatchFloor();
            Var.SaveHeight();
        }

        // World scale: stand straight, and the rig is scaled so the eyes (their height above SteamVR's floor,
        // times the scale) are the character's, with SteamVR's floor on the game's floor
        public static void FitToCharacter()
        {
            GameObject vrparent = GameObject.Find("VRParent");
            if (vrparent == null || Var.VRCamera == null) return;
            float realEye = Var.VRCamera.transform.localPosition.y;
            if (realEye < 0.5f)
            {
                Plugin.LoggerInstance.LogInfo("Fit to character skipped: eyes " + realEye.ToString("0.00") + " m above SteamVR's floor (seated, or the floor isn't set up)");
                return;
            }
            float floor, eye;
            if (!LoadingRoom.TryGetFloor(out floor, out eye))
            {
                Camera flatCamera = GameManager.Instance.MainCamera;
                CharacterController controller = GameManager.Instance.PlayerController;
                if (flatCamera == null || controller == null) return;
                if (GameManager.Instance.PlayerMotor.IsCrouching)
                {
                    Plugin.LoggerInstance.LogInfo("Fit to character skipped: player is crouching");
                    return;
                }
                Transform t = controller.transform;
                floor = t.TransformPoint(controller.center).y - controller.height * 0.5f * t.lossyScale.y;
                eye = flatCamera.transform.position.y - floor;
            }
            // Standing adults' eyes are within about this of a character's; further off, the player is seated or
            // SteamVR's floor is wrong, and scaling would be far too much
            float ratio = eye / realEye;
            if (ratio < 0.8f || ratio > 1.3f)
            {
                Plugin.LoggerInstance.LogInfo("Fit to character skipped: scale " + ratio.ToString("0.00") + " (eyes " + realEye.ToString("0.00") + " m, character's " + eye.ToString("0.00") + " m)");
                VRToast.Show("Match World Scale needs you standing straight. Seated? Use Auto Height.", 4f);
                return;
            }
            SetWorldScale(ratio);
            MatchFloor();
            Var.SaveHeight();
            Plugin.LoggerInstance.LogInfo("Fit to character: eyes " + realEye.ToString("0.00") + " m, character's " + eye.ToString("0.00") + " m, scale " + Var.worldScale.ToString("0.00"));
        }

        // Sets the rig's scale, keeping the floor (VRParent's origin) where it is
        public static void SetWorldScale(float scale)
        {
            Var.worldScale = Mathf.Clamp(scale, Var.MinWorldScale, Var.MaxWorldScale);
            GameObject vrparent = GameObject.Find("VRParent");
            if (vrparent != null)
                vrparent.transform.localScale = Vector3.one * Var.worldScale;
        }

        // The Player page's Floor arrows: the rig up or down a centimetre a step, saved
        public static void StepHeight(int step)
        {
            RaiseRig(step * 0.01f, "Floor");
            Var.SaveHeight();
        }

        // The Player page's Laser Tilt arrows: a degree a step, saved
        public static void StepLaserTilt(int step)
        {
            Var.laserPitchOffset = Mathf.Clamp(Mathf.Round(Var.laserPitchOffset) + step, -90f, 90f);
            Var.SaveHeight();
        }

        // The settings window's World Scale arrows: a step of 0.01, saved
        public static void StepWorldScale(int step)
        {
            SetWorldScale(Mathf.Round(Var.worldScale * 100f + step) / 100f);
            Var.SaveHeight();
        }

        // Moves the VR rig so the headset sits at the character's eye height. DFU keeps its flat-screen
        // camera there (it lowers it when crouched, so this needs the player standing), and that camera
        // shares SmoothFollower with VRParent, so the world-space difference is the offset change.
        public static void AutoHeight()
        {
            if (Var.VRCamera == null) return;
            // Your own size, as before world scale: undo any Match World Scale first (before measuring the
            // eyes, which the scale moves). Saved with the height by AutoHeightAndSave.
            SetWorldScale(1f);
            // On the title menu the cellar is the floor (the character isn't placed yet)
            float floor, eye;
            if (LoadingRoom.TryGetFloor(out floor, out eye))
            {
                RaiseRig(floor + eye - Var.VRCamera.transform.position.y, "Auto height (cellar)");
                return;
            }
            Camera flatCamera = GameManager.Instance.MainCamera;
            if (flatCamera == null) return;
            if (GameManager.Instance.PlayerMotor.IsCrouching)
            {
                Plugin.LoggerInstance.LogInfo("Auto height skipped: player is crouching");
                return;
            }
            RaiseRig(flatCamera.transform.position.y - Var.VRCamera.transform.position.y, "Auto height");
        }

        // Auto height outside calibration (the first-start welcome), saved straight away
        public static void AutoHeightAndSave()
        {
            AutoHeight();
            Var.SaveHeight();
        }

        private static bool changedCam = false;
        static float setupStarted = -10f;
        public static bool bindingCalibrated=false;
        [HarmonyPrefix]
        
        static void Prefix(InputManager __instance)
        {
            __instance.EnableController=false;
            Screen.fullScreen = true;

            // Title menu: no VR rig yet (it is built when a game loads), and everything below needs it
            if (Var.VRCamera == null)
                return;

            //the default bindings. I'll move this somewhere else later. This really shouldn't be in update.
            //#region Bindings
            //InputManager.Instance.SetBinding(Var.lStickButton, Actions.Run, true);
            //InputManager.Instance.SetBinding(KeyCode.UpArrow, InputManager.Actions.ToggleConsole, true);
            //InputManager.Instance.SetBinding(Var.acceptButton, InputManager.Actions.ActivateCenterObject, true);
            //InputManager.Instance.SetBinding(Var.cancelButton, InputManager.Actions.Inventory, true);
            //InputManager.Instance.SetBinding(Var.gripButton, InputManager.Actions.RecastSpell, true);
            //InputManager.Instance.SetBinding(Var.rStickButton, InputManager.Actions.CastSpell, true);
            //#endregion

            //handles the player collision and makes it room scale
            if (Var.charControllerCalibrated)
            {
                // The head in VRParent's parent's frame (VRParent is turned and shifted by Recenter, and scaled)
                Transform rig = Var.VRParent.transform;
                Vector3 head = rig.localPosition + rig.localRotation * Vector3.Scale(Var.VRCamera.transform.localPosition, rig.localScale);
                Var.characterController.center = new Vector3(head.x, Var.characterController.center.y, head.z);
            }
            else if (!Var.charControllerCalibrated&&Var.characterController!=null)
            {
                // Once, not every frame until it's done (started again only if it never finished)
                if (GameManager.Instance.IsPlayingGame() && Time.realtimeSinceStartup - setupStarted > 5f)
                {
                    setupStarted = Time.realtimeSinceStartup;
                    CoroutineRunner.Instance.StartCoroutine(Waiter2());
                    //GameObject.Find("PLayerAdvanced").AddComponent<MeshFilter>();
                    


                }

            }
            //if (Input.GetKeyDown(KeyCode.L))
            //{
            //    Plugin.LoggerInstance.LogInfo("Sending");
            //    //System.Windows.Forms.SendKeys.Send("L");
            //    KeySender.PressKey(System.Windows.Forms.Keys.L,false);
            //    KeySender.PressKey(System.Windows.Forms.Keys.L, true);
            //    Plugin.LoggerInstance.LogInfo("Sent");
            //}

            //snap turning
            SnapTurnProvider.Snap();

            
            GameObject exterior = GameObject.Find("Exterior");

            //this atleast creates a sense of day and night
            if (exterior != null )//&& Var.skyboxToggle)
            {
                //Plugin.LoggerInstance.LogInfo(exterior.activeSelf);
                Var.VRCamera.clearFlags = CameraClearFlags.Nothing;
            }
            else { Var.VRCamera.clearFlags = CameraClearFlags.Skybox; }
            if (!bindingCalibrated) 
            {
                AccessTools.Method(typeof(InputManager), "UpdateBindingCache").Invoke(__instance, null);
                //__instance.UpdateBindingCache();
                bindingCalibrated = true;

            }
            
            //Plugin.LoggerInstance.LogInfo(Time.fixedDeltaTime);
            
        }
        public static IEnumerator Waiter2() {
            //Plugin.LoggerInstance.LogInfo("Coroutine 2");
            yield return new WaitForSecondsRealtime(1);
            Var.charControllerCalibrated = true;
            GameObject vrparent = GameObject.Find("VRParent");
            vrparent.transform.localPosition = new Vector3(vrparent.transform.localPosition.x, (float)Var.heightOffset, vrparent.transform.localPosition.z);
            // VR controls are injected as DFU actions (VRGameplayActionsPatch); the player's key bindings are left alone
            GameManager.Instance.SpeedChanger.ToggleRun = Var.toggleRun;
            // (the spare weapon models stay off: they lie at the world's origin, and HeldWeapons turns its own copies on)
        }
    }

    //[HarmonyPatch(typeof(DaggerfallInputMessageBox))]
    //public static class DaggerfallInputMessageBoxPatch 
    //{
    //    [HarmonyPrefix]
    //    public 
    //}

    //this patch fixes the orientation of most daggerfall billboards. 
    //[HarmonyPatch(typeof(DaggerfallBillboard), "Update")]
    //public class BillboardDirectionPatch:MonoBehaviour {
    //    [HarmonyPrefix]
    //    static void Prefix(DaggerfallBillboard __instance)
    //    {
    //        AccessTools.Field(typeof(DaggerfallBillboard),"mainCamera").SetValue(__instance,Var.VRCamera);


    //    }

    //}
    [HarmonyPatch(typeof(DaggerfallBillboard), "Start")]
    public class BillboardDirectionPatch : MonoBehaviour
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallBillboard __instance)
        {
            AccessTools.Field(typeof(DaggerfallBillboard), "mainCamera").SetValue(__instance, Var.VRCamera);


        }

    }

    //The Skybox hurts in the eyes as it's just a static image with a wrong depth. It's better to remove it for now
    [HarmonyPatch(typeof(DaggerfallSky), "OnPostRender")]
    public class SkyRemover
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallSky __instance)
        {
            if (Var.skyboxToggle)
            {
                AccessTools.Method(typeof(DaggerfallSky), "UpdateSkyRects").Invoke(__instance, null);
                return false;
            }
            else
            {
                return true;
            }

        }
    }
    [HarmonyPatch(typeof(InputManager), "GetUIScrollMovement")]
    public class UIScrollPatch
    {
        [HarmonyPrefix]
        static bool Prefix(InputManager __instance, ref float __result)
        {
            //float vertical = Input.GetAxis("Axis5");
            //float vertical = Input.GetAxis(Var.rThumbStickVertical);
            __result = VRControls.MenuScroll.y;
            return false;
        }
    }

    // Plates and pads only go off when they're stepped on, which DFU tells by the contact being straight below the
    // character's own place. In VR the capsule is under the head, up to a room's size off that, and what was stepped on
    // counted as walked into: it's asked again from the capsule's middle.
    [HarmonyPatch(typeof(DaggerfallActionCollision), nameof(DaggerfallActionCollision.OnCharacterCollided))]
    public class StepOnPatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallActionCollision __instance, out bool __state) { __state = __instance.Colliding; }

        [HarmonyPostfix]
        static void Postfix(DaggerfallActionCollision __instance, ControllerColliderHit hit, Transform other, bool __state)
        {
            // (DFU keeps the first contact until it has acted on it)
            if (__state || hit.controller == null) return;
            Vector3 middle = hit.controller.transform.TransformPoint(hit.controller.center);
            middle.y = other.position.y;
            if ((hit.point - middle).normalized.y < -0.9f)
                __instance.CollisionType = DaggerfallAction.TriggerTypes.WalkOn;
        }
    }

    [HarmonyPatch(typeof(LevitateMotor), "Update")]
    public class LevitationPatch
    {
        [HarmonyPrefix]
        static void Prefix(LevitateMotor __instance) 
        {
            // Only while DFU uses it up: it keeps adding to one sum, which is spent (and cleared) while levitating or
            // swimming, so what's added on foot would throw the player across the map on the first stroke
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (!(__instance.IsLevitating || __instance.IsSwimming) || player == null || player.IsParalyzed || Var.VRCamera == null)
                return;

            //float inputX1 = Input.GetAxis("Axis1");
            //float inputY1 = Input.GetAxis("Axis2");

            //float inputX1 = Input.GetAxis(Var.lThumbStickHorizontal);
            //float inputY1 = Input.GetAxis(Var.lThumbStickVertical);

            Vector2 moveStick = VRControls.Move;
            float inputX1 = moveStick.x;
            float inputY1 = moveStick.y;

            PlayerMotor playerMotor=(PlayerMotor)AccessTools.Field(typeof(LevitateMotor),"playerMotor").GetValue(__instance);
            Camera playerCamera=Var.VRCamera;
            PlayerGroundMotor groundMotor =(PlayerGroundMotor)AccessTools.Field(typeof(LevitateMotor),"groundMotor").GetValue(__instance);

            if (inputX1 != 0.0f || inputY1 != 0.0f)
            {
                float inputModifyFactor = (inputX1 != 0.0f && inputY1 != 0.0f && playerMotor.limitDiagonalSpeed) ? .7071f : 1.0f;
                try
                {
                    AccessTools.Method(typeof(LevitateMotor), "AddMovement").Invoke(__instance, new object[] { playerCamera.transform.TransformDirection(new Vector3(inputX1 * inputModifyFactor, 0, inputY1 * inputModifyFactor)),false });
                }
                catch { Plugin.LoggerInstance.LogError("Error levitating"); }
                //AddMovement(playerCamera.transform.TransformDirection(new Vector3(inputX * inputModifyFactor, 0, inputY * inputModifyFactor)));
            }
            //groundMotor.MoveWithMovingPlatform((Vector3)AccessTools.Field(typeof(LevitateMotor), "moveDirection").GetValue(__instance));
            //Plugin.LoggerInstance.LogInfo((Vector3)AccessTools.Field(typeof(LevitateMotor), "moveDirection").GetValue(__instance));
            //AccessTools.Field(typeof(LevitateMotor), "moveDirection").SetValue(__instance,Vector3.zero);
            //Plugin.LoggerInstance.LogInfo((Vector3)AccessTools.Field(typeof(LevitateMotor), "moveDirection").GetValue(__instance));

            //moveDirection = Vector3.zero;


        }
    }
    //fixes Arrow and spell directions
    // Keeps an arrow's model on the missile's path. DFU puts the model's origin (at the arrow's tip) on the
    // missile, and in VR it was drawn well to the side of where the missile really flies and hits. Every
    // frame the model's mesh is centred on the missile instead.
    public class ArrowModelAlign : MonoBehaviour
    {
        public Transform model;
        public Vector3 centre;   // the mesh's centre in its own space

        void LateUpdate()
        {
            if (model == null)
            {
                Destroy(this);
                return;
            }
            model.position = transform.position - (model.TransformPoint(centre) - model.position);
        }
    }

    [HarmonyPatch(typeof(DaggerfallMissile), "GetAimDirection")]
    public class MissileDirectionPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallMissile __instance, ref Vector3 __result)
        {
            
            if (__instance.CustomAimDirection != Vector3.zero)
            {
                __result = __instance.CustomAimDirection;
                return;
            }

            Vector3 aimDirection = Vector3.zero;
            DaggerfallEntityBehaviour caster = (DaggerfallEntityBehaviour)AccessTools.Field(typeof(DaggerfallMissile), "caster").GetValue(__instance);
            EnemySenses enemySenses = (EnemySenses)AccessTools.Field(typeof(DaggerfallMissile), "enemySenses").GetValue(__instance);

            if (caster == GameManager.Instance.PlayerEntityBehaviour)
            {
                aimDirection = (Var.leftHanded ? Var.leftHand : Var.rightHand).transform.forward;
            }
            else if (enemySenses != null)
            {
                Vector3 predictedPosition;
                if (DaggerfallUnity.Settings.EnhancedCombatAI)
                    predictedPosition = enemySenses.PredictNextTargetPos(__instance.MovementSpeed);
                else
                    predictedPosition = enemySenses.LastKnownTargetPos;

                if (predictedPosition == EnemySenses.ResetPlayerPos)
                    aimDirection = caster.transform.forward;
                else
                    aimDirection = (predictedPosition - caster.transform.position).normalized;

                if (__instance.IsArrow && enemySenses.Target?.EntityType == EntityTypes.Player && GameManager.Instance.PlayerMotor.IsCrouching)
                    aimDirection += Vector3.down * 0.05f;
            }

           
            __result = aimDirection;
        }
    }
    //fixes Arrow and spell position
    [HarmonyPatch(typeof(DaggerfallMissile), "GetAimPosition")]
    public class MissilePositionPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallMissile __instance, ref Vector3 __result)
        {
            DaggerfallEntityBehaviour caster = (DaggerfallEntityBehaviour)AccessTools.Field(typeof(DaggerfallMissile), "caster").GetValue(__instance);

            if (__instance.CustomAimPosition != Vector3.zero)
            {
                __result = __instance.CustomAimPosition;
                return;
            }

            Vector3 aimPosition = caster.transform.position;
            if (caster == GameManager.Instance.PlayerEntityBehaviour)
            {
                aimPosition = (Var.leftHanded ? Var.leftHand : Var.rightHand).transform.position;
            }
            

            
            __result = aimPosition;
        }
    }

    [HarmonyPatch(typeof(DaggerfallMissile), "GetEntityTargetInTouchRange")]
    public class TouchSpellPatch
    {
        const float Radius = DaggerfallMissile.SphereCastRadius, Back = 0.1f;
        static readonly Collider[] near = new Collider[32];

        // DFU casts from the caster's aim, whoever that is. The player's touch comes from the main hand: DFU asks
        // with the flat camera's aim as it's cast (CastReadySpell), then with the hand's (MissilePositionPatch).
        // Triggers aren't in the way (the mod's hands and slots are some, and hid the player from enemies' touch), but for
        // those that are someone: townspeople's bodies are triggers.
        [HarmonyPrefix]
        static bool Prefix(Vector3 aimPosition, Vector3 aimDirection, ref DaggerfallEntityBehaviour __result)
        {
            __result = null;
            GameObject main = Var.leftHanded ? Var.leftHand : Var.rightHand;
            Camera flat = GameManager.Instance.MainCamera;
            bool players = main != null && (Same(aimPosition, main.transform.position) || flat != null && Same(aimPosition, flat.transform.position));
            RaycastHit hit;
            if (!players)
            {
                if (Physics.SphereCast(new Ray(aimPosition - aimDirection * Back, aimDirection), Radius, out hit, DaggerfallMissile.TouchRange,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    __result = hit.transform.GetComponent<DaggerfallEntityBehaviour>();
                return false;
            }

            DaggerfallEntityBehaviour self = GameManager.Instance.PlayerEntityBehaviour;
            Vector3 position = main.transform.position, forward = main.transform.forward;
            // Whoever the hand is on: a cast leaves out what it starts in
            float nearest = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(position, Radius, near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                DaggerfallEntityBehaviour entity = near[i].GetComponent<DaggerfallEntityBehaviour>();
                if (entity == null || entity == self) continue;
                float distance = (near[i].bounds.ClosestPoint(position) - position).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                __result = entity;
            }
            if (__result != null) return false;
            // Else the first thing the hand points at, but for the player's own body
            nearest = float.MaxValue;
            foreach (RaycastHit each in Physics.SphereCastAll(position - forward * Back, Radius, forward, DaggerfallMissile.TouchRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (each.collider.isTrigger && each.collider.GetComponent<DaggerfallEntityBehaviour>() == null) continue;
                // (at no distance: it was in the cast's start)
                if (each.distance <= 0f || each.distance >= nearest || each.transform.GetComponent<DaggerfallEntityBehaviour>() == self) continue;
                nearest = each.distance;
                __result = each.transform.GetComponent<DaggerfallEntityBehaviour>();
            }
            return false;
        }

        static bool Same(Vector3 a, Vector3 b) { return (a - b).sqrMagnitude < 1e-4f; }
    }

    //makes stuff like doors interacteable
    [HarmonyPatch(typeof(PlayerActivate), "Update")]
    public class PlayerActivatePatch : MonoBehaviour 
    {
        [HarmonyPrefix]
        static void Prefix(PlayerActivate __instance)
        {
            //Plugin.LoggerInstance.LogInfo("EnteredGrippingPhase");
            //InputManager.Instance.SetBinding(KeyCode.UpArrow, InputManager.Actions.ToggleConsole, true);
            //InputManager.Instance.SetBinding(Var.acceptButton, InputManager.Actions.ActivateCenterObject, true);
            //InputManager.Instance.SetBinding(Var.cancelButton, InputManager.Actions.Inventory, true);
            
            AccessTools.Field(typeof(PlayerActivate), "mainCamera").SetValue(__instance, Var.handCam);

        }
    
    }
    //Sets reference for later use
    [HarmonyPatch(typeof(ClimbingMotor), "Start")]
    public class ClimbingMotorStartPatch
    {
        [HarmonyPostfix]
        static void Postfix(ClimbingMotor __instance) { Var.climbingMotor = __instance; }
    }
    //Sets reference for later use
    [HarmonyPatch(typeof(WeaponManager), "Start")]
    public class WeaponManagerStartPatch
    {
        [HarmonyPostfix]
        static void Postfix(WeaponManager __instance) { Var.weaponManager = __instance; }
    }
    //fixes bows
    [HarmonyPatch(typeof(WeaponManager), "Update")]
    public class BowPatch:MonoBehaviour
    {
        [HarmonyPostfix]
        static void Prefix(WeaponManager __instance) 
        {
            #region Fields
            PlayerEntity playerEntity =(PlayerEntity)AccessTools.Field(typeof(WeaponManager), "playerEntity").GetValue(__instance);
            DaggerfallUnityItem lastBowUsed = (DaggerfallUnityItem)AccessTools.Field(typeof(WeaponManager), "lastBowUsed").GetValue(__instance);
            bool usingRightHand = (bool)AccessTools.Field(typeof(WeaponManager), "usingRightHand").GetValue(__instance);
            DaggerfallUnityItem currentRightHandWeapon = (DaggerfallUnityItem)AccessTools.Field(typeof(WeaponManager), "currentRightHandWeapon").GetValue(__instance);
            DaggerfallUnityItem currentLeftHandWeapon = (DaggerfallUnityItem)AccessTools.Field(typeof(WeaponManager), "currentLeftHandWeapon").GetValue(__instance);
            #endregion
            // Pixel-art bows are drawn by hand instead (BowDraw)
            if (BowDraw.Held != null)
                return;
            if (!__instance.Sheathed) {
                if (__instance.ScreenWeapon.WeaponType == WeaponTypes.Bow)
                {
                    if (VRControls.TriggerDown(VRControls.Dominant) && !WorldMenu.Hovering)
                    {
                        
                        DaggerfallMissile missile = Instantiate(__instance.ArrowMissilePrefab);
                        if (missile)
                        {
                            // Remove arrow
                            ItemCollection playerItems = playerEntity.Items;
                            DaggerfallUnityItem arrow = playerItems.GetItem(ItemGroups.Weapons, (int)Weapons.Arrow, allowQuestItem: false, priorityToConjured: true);
                            if (arrow == null)
                            {
                                Destroy(missile.gameObject);
                                return;
                            }
                            bool isArrowSummoned = arrow.IsSummoned;
                            playerItems.RemoveOne(arrow);

                            missile.Caster = GameManager.Instance.PlayerEntityBehaviour;
                            missile.TargetType = TargetTypes.SingleTargetAtRange;
                            missile.ElementType = ElementTypes.None;
                            missile.IsArrow = true;
                            missile.IsArrowSummoned = isArrowSummoned;
                            //Plugin.LoggerInstance.LogInfo("Bow almost used");
                            lastBowUsed = usingRightHand ? currentRightHandWeapon : currentLeftHandWeapon; ;
                            //Plugin.LoggerInstance.LogInfo("Bow used");
                        }
                    }
            } }
        
        }
    }
    //Grants skill points whenever the player hits an enemy
    [HarmonyPatch(typeof(WeaponManager), "WeaponDamage")]
    public class ExperiencePatch : MonoBehaviour
    {
        // The weapon that hit, not DFU's active hand: in VR both hands' weapons (and arrows) hit
        [HarmonyPostfix]
        static void Postfix(WeaponManager __instance, DaggerfallUnityItem strikingWeapon)
        {
            PlayerEntity playerEntity = (PlayerEntity)AccessTools.Field(typeof(WeaponManager), "playerEntity").GetValue(__instance);
            if (strikingWeapon == null)
                playerEntity.TallySkill(DFCareer.Skills.HandToHand, 1);
            else
                playerEntity.TallySkill(strikingWeapon.GetWeaponSkillID(), 1);
            playerEntity.TallySkill(DFCareer.Skills.CriticalStrike, 1);
        }
    }


    //
    [HarmonyPatch(typeof(WeaponManager), "ToggleSheath")]
    public class CorrectWeaponPatch : MonoBehaviour
    {
        // Rebuilds what both hands hold (HeldWeapons)
        [HarmonyPostfix]
        internal static void Postfix(WeaponManager __instance)
        {
            HeldWeapons.Refresh(__instance);
        }
    }

    [HarmonyPatch(typeof(WeaponManager), "ApplyWeapon")]
    public class ApplyWeaponPatch : MonoBehaviour
    {
        [HarmonyPostfix]
        static void Postfix(WeaponManager __instance)
        {
            if (HeldWeapons.Changed(__instance))
                HeldWeapons.Refresh(__instance);
        }
    }

    //fixes the billboard orientation of enemies
    [HarmonyPatch(typeof(DaggerfallMobileUnit), "Update")]
    public class UnitOrientationPatch : MonoBehaviour
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallMobileUnit __instance)
        {
            
            AccessTools.Field(typeof(DaggerfallMobileUnit), "mainCamera").SetValue(__instance, Var.VRCamera);

        }

    }




    //hard binds the thumbsticks to player movement. Makes movement smooth in all directions
    [HarmonyPatch(typeof(FrictionMotor), "GroundedMovement")]
    public class GroundedMovementPatch : MonoBehaviour
    {
        [HarmonyPrefix]
        static bool Prefix(FrictionMotor __instance, ref Vector3 moveDirection) 
        {
            #region Fields
            bool sliding = (bool)AccessTools.Field(typeof(FrictionMotor), "sliding").GetValue(__instance);
            RaycastHit hit = (RaycastHit)AccessTools.Field(typeof(FrictionMotor), "hit").GetValue(__instance);
            PlayerMotor playerMotor = (PlayerMotor)AccessTools.Field(typeof(FrictionMotor), "playerMotor").GetValue(__instance);
            bool playerControl = (bool)AccessTools.Field(typeof(FrictionMotor), "playerControl").GetValue(__instance);
            #endregion
            //SetSliding();
            AccessTools.Method(typeof(FrictionMotor), "SetSliding").Invoke(__instance, null);

            
            if ((sliding && __instance.slideWhenOverSlopeLimit) || (__instance.slideOnTaggedObjects && hit.collider.tag == "Slide"))
            {
                Vector3 hitNormal = hit.normal;
                moveDirection = new Vector3(hitNormal.x, -hitNormal.y, hitNormal.z);
                Vector3.OrthoNormalize(ref hitNormal, ref moveDirection);
                moveDirection *= __instance.slideSpeed;
                AccessTools.Field(typeof(FrictionMotor), "playerControl").SetValue(__instance, false);
                playerControl = false;
            }
            
            else
            {

                //float inputX = Input.GetAxis("Axis1");
                //float inputY = Input.GetAxis("Axis2");
                //float inputX = Input.GetAxis(Var.lThumbStickHorizontal);
                //float inputY = Input.GetAxis(Var.lThumbStickVertical);

                Vector2 moveStick = VRControls.Move;
                float inputX = moveStick.x;
                float inputY = moveStick.y;


                if (GameManager.Instance.PlayerEntity.IsParalyzed)
                {
                    inputX = 0;
                    inputY = 0;
                }
                //float inputModifyFactor = (inputX != 0.0f && inputY != 0.0f && playerMotor.limitDiagonalSpeed) ? .7071f : 1.0f;
                //it's really disorienting in vr when the player moves faster in one direction than the other.
                float inputModifyFactor = 1.0f;
                moveDirection = new Vector3(inputX * inputModifyFactor, 0, inputY * inputModifyFactor);
                // Where the head faces, whether it looks up or down: turned by its pitch as well, part of the push went
                // into the floor, and walking slowed down
                Transform head = Var.VRCamera.transform;
                Vector3 facing = head.forward - head.up * head.forward.y;
                facing.y = 0f;
                if (facing.sqrMagnitude > 1e-6f)
                    moveDirection = Quaternion.LookRotation(facing) * moveDirection;
                moveDirection *= playerMotor.Speed;
                AccessTools.Field(typeof(FrictionMotor), "playerControl").SetValue(__instance, true);
                playerControl = true;


                if (!GameManager.Instance.PlayerEntity.IsParalyzed)
                {
                    AccessTools.Method(typeof(FrictionMotor), "HeadDipHandling").Invoke(__instance, null);
                }
            }
            //Plugin.LoggerInstance.LogInfo($"sliding: {sliding}, hit: {hit}, playerControl: {playerControl}, moveDirection: {moveDirection}");
            return false;
            

        }
    }

    [HarmonyPatch(typeof(PlayerFootsteps),"FixedUpdate")]
    //this is to fix the annoying bug with an infinite amount of footstep sounds playing all at once
    public class FootstepPatch
    {
        public static float cooldown = 0.1f;
        private static float lastStepTime=0;
        [HarmonyPrefix]
        static bool Prefix(PlayerFootsteps __instance) 
        {
            if (Time.time - lastStepTime < cooldown)
            {
                return false;
            }
            lastStepTime = Time.time;
            return true;

        
        }
    }
    //fixes the automap orientation. Automap is currently not bound to any key though
    [HarmonyPatch(typeof(Automap), "UpdateAutomapStateOnWindowPush")]
    public class AutomapPatch : MonoBehaviour 
    {
        [HarmonyPrefix]
        static void Prefix(Automap __instance) 
        {
            #region Fields
            GameObject gameObjectPlayerAdvanced = (GameObject)AccessTools.Field(typeof(Automap), "gameObjectPlayerAdvanced").GetValue(__instance);
            GameObject gameobjectPlayerMarkerArrow = (GameObject)AccessTools.Field(typeof(Automap), "gameobjectPlayerMarkerArrow").GetValue(__instance);
            GameObject gameobjectBeaconPlayerPosition = (GameObject)AccessTools.Field(typeof(Automap), "gameobjectBeaconPlayerPosition").GetValue(__instance);
            Vector3 rayPlayerPosOffset = (Vector3)AccessTools.Field(typeof(Automap), "rayPlayerPosOffset").GetValue(__instance);
            #endregion
            AccessTools.Method(typeof(Automap), "CreateTeleporterMarkers").Invoke(__instance, null);
            //CreateTeleporterMarkers();
            AccessTools.Method(typeof(Automap), "SetActivationStateOfMapObjects").Invoke(__instance, new object[]{true});
            //SetActivationStateOfMapObjects(true);

            GameObject vrCamera = GameObject.Find("VRCamera");

            gameobjectPlayerMarkerArrow.transform.position = gameObjectPlayerAdvanced.transform.position;
            gameobjectPlayerMarkerArrow.transform.rotation = vrCamera.transform.rotation;

            gameobjectBeaconPlayerPosition.transform.position = gameObjectPlayerAdvanced.transform.position + rayPlayerPosOffset;

            // create camera (if not present) that will render automap level geometry
            AccessTools.Method(typeof(Automap), "CreateAutomapCamera").Invoke(__instance, null);
            //CreateAutomapCamera();

            // create lights that will light automap level geometry
            AccessTools.Method(typeof(Automap), "CreateLightsForAutomapGeometry").Invoke(__instance, null);
            //CreateLightsForAutomapGeometry();
            AccessTools.Method(typeof(Automap), "UpdateMicroMapTexture").Invoke(__instance, null);
            //UpdateMicroMapTexture();
            AccessTools.Method(typeof(Automap), "UpdateSlicingPositionY").Invoke(__instance, null);
            return;
            //UpdateSlicingPositionY();

        }
        
    
    }

    [HarmonyPatch(typeof(HUDCompass),"Update")]
    public class CompassPatch
    {
        [HarmonyPrefix]
        static void Prefix(HUDCompass __instance)
        {
            AccessTools.Field(typeof(HUDCompass), "compassCamera").SetValue(__instance, Var.VRCamera);

        }
    }
    //[HarmonyPatch(typeof(ClimbingMotor), "GetClimbedWallInfo")]
    //public static class Patch_GetClimbedWallInfo
    //{
    //    static void Postfix(ClimbingMotor __instance)
    //    {
    //        if (Var.VRCamera != null)
    //        {
    //            // Override myLedgeDirection only if it's zero (i.e., no wall detected)
    //            Vector3 currentDirection = (Vector3)AccessTools.Field(typeof(ClimbingMotor), "myLedgeDirection").GetValue(__instance);
    //            if (currentDirection == Vector3.zero)
    //            {
    //                AccessTools.Field(typeof(ClimbingMotor), "myLedgeDirection")
    //                    .SetValue(__instance, Var.VRCamera.transform.forward);
    //            }
    //        }
    //    }
    //}


    // ClimbingMotor.ClimbingCheck is replaced in PhysicalClimbing.cs

    //we don't want mouse controls
    [HarmonyPatch(typeof(PlayerMouseLook), "Update")]
    public class MousePatch : MonoBehaviour
    {
        [HarmonyPrefix]
        //We need to completely get rid of it.
        static bool Prefix(PlayerMouseLook __instance)
        {
            return false;
        
        }
    }
    // Owns the UI render texture so it no longer depends on the monitor resolution.
    // DFU draws its IMGUI in screen-pixel layout space and Unity stretches that over the whole
    // active render texture, so the texture only needs the screen's *aspect ratio*, not its size.
    // Its height comes from Settings.txt (Var.uiTextureHeight) and its width follows the aspect.
    [HarmonyPatch(typeof(UserInterfaceRenderTarget), "CheckTargetTexture")]
    public class UIPatch
    {
        static readonly AccessTools.FieldRef<UserInterfaceRenderTarget, RenderTexture> targetTextureRef =
            AccessTools.FieldRefAccess<UserInterfaceRenderTarget, RenderTexture>("targetTexture");
        static readonly AccessTools.FieldRef<UserInterfaceRenderTarget, Vector2> targetSizeRef =
            AccessTools.FieldRefAccess<UserInterfaceRenderTarget, Vector2>("targetSize");
        static readonly AccessTools.FieldRef<UserInterfaceRenderTarget, Panel> parentPanelRef =
            AccessTools.FieldRefAccess<UserInterfaceRenderTarget, Panel>("parentPanel");
        static readonly MethodInfo raiseOnCreate = AccessTools.Method(typeof(UserInterfaceRenderTarget), "RaiseOnCreateTargetTexture");

        static RenderTexture mipTexture;
        static bool mipHooked;
        static int mipFrame = -1;

        static void MakeMips(Camera camera)
        {
            if (mipFrame == Time.frameCount || mipTexture == null || !mipTexture.IsCreated()) return;
            mipFrame = Time.frameCount;
            mipTexture.GenerateMips();
        }

        [HarmonyPrefix]
        static bool Prefix(UserInterfaceRenderTarget __instance)
        {
            int height = Mathf.Max(240, Var.uiTextureHeight);
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            int width = Mathf.RoundToInt(height * aspect);

            // Custom panel stack is laid out in texture pixels; compensate for Unity's screen-space stretch
            targetSizeRef(__instance) = new Vector2(width, height);
            Panel parentPanel = parentPanelRef(__instance);
            if (parentPanel != null)
            {
                parentPanel.RootSize = new Vector2(width, height);
                parentPanel.Scale = new Vector2((float)Screen.width / width, (float)Screen.height / height);
                parentPanel.AutoSize = AutoSizeModes.None;
            }

            RenderTexture targetTexture = targetTextureRef(__instance);
            if (targetTexture != null && targetTexture.IsCreated() && targetTexture.width == width && targetTexture.height == height)
                return false;

            if (targetTexture != null)
                targetTexture.Release();

            // Mipmapped and trilinear: the panel is usually seen smaller than the texture, which shimmers
            // without mips. DFU's art is already about 7 texels a pixel here, so it stays sharp close up.
            // DFU draws into it with IMGUI after the cameras have rendered, so the mips are made before the
            // next frame's first camera renders (MakeMips) rather than whenever it stops being active.
            targetTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                useMipMap = true,
                autoGenerateMips = false,
                anisoLevel = 4,
            };
            mipTexture = DFArt.Register(targetTexture);
            if (!mipHooked)
            {
                Camera.onPreRender += MakeMips;
                mipHooked = true;
            }
            // Always smooth (DFU's render target asks for point), unless Smooth Pixel Art is off (Graphics section)
            DFArt.RegisterSmoothFilter(targetTexture);
            targetTexture.name = "DFUVR UI RenderTexture";
            targetTexture.Create();
            targetTextureRef(__instance) = targetTexture;
            Plugin.LoggerInstance.LogInfo($"Created VR UI RenderTexture {width}x{height}, {targetTexture.filterMode} (DFU asked for {__instance.FilterMode})");

            if (__instance.OutputImage)
                __instance.OutputImage.texture = targetTexture;

            raiseOnCreate.Invoke(__instance, null);
            return false;
        }
    }
    //[HarmonyPatch(typeof(Application),nameof(Application.Quit))]
    //public class ResetMonPatch
    //{
    //    [HarmonyPrefix]
    //    static void ResetRes(Application __instance)
    //    {

    //    }
    //}

    //Initialize the plugin
    [BepInPlugin("com.Lokius.DFUVR", "DFUVR", "0.9.1")]
    public class Plugin:BaseUnityPlugin
    {
        public static ManualLogSource LoggerInstance;
        void Awake()
        {

            Harmony harmony = new Harmony("com.Lokius.DFUVR");
            harmony.PatchAll();
            LoggerInstance = Logger;
            //LoggerInstance.LogInfo(Screen.currentResolution.refreshRate);
            //XRSettings.loadedDeviceName
            LoggerInstance.LogInfo(XRSettings.loadedDeviceName);
            LoggerInstance.LogInfo(XRSettings.eyeTextureResolutionScale);

            VRControlsDriver.Ensure();

            //GameObject resSetter = new GameObject("ResSetter");
            //resSetter.AddComponent<DisplayManager>();
            //DontDestroyOnLoad(resSetter);
            //string[] joystickNames = Input.GetJoystickNames();
            //Plugin.LoggerInstance.LogInfo("Joysticks:"+joystickNames.Length);

            Var.Initialize();
            


            //Time.fixedDeltaTime = 1f / 80f;



        }
        


    }
}
