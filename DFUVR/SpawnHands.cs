using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SpatialTracking;
using static DaggerfallWorkshop.Game.InputManager;//for slots

namespace DFUVR
{
    public class Hands:MonoBehaviour
    {
        public static GameObject rHand;
        public static GameObject lHand;

        // The player's hands (HandSkeleton: always shown, used for fingertip poking). Var.leftHand/rightHand
        // track the physical left/right controllers, whatever the handedness setting.
        static void CreateHandSkeletons(Transform left, Transform right, GameObject controllerPrefab)
        {
            HandSkeleton.Create(left, VRHand.Left, lHand);
            HandSkeleton.Create(right, VRHand.Right, rHand);
            SetSkeletonTemplate(controllerPrefab);
        }

        static void SetSkeletonTemplate(GameObject controllerPrefab)
        {
            Renderer renderer = controllerPrefab != null ? controllerPrefab.GetComponentInChildren<Renderer>() : null;
            if (renderer != null && renderer.sharedMaterial != null)
                HandSkeleton.Template = renderer.sharedMaterial;
        }

        // Controller models for screens without the game's VR rig (title menu): tracked hands under the given tracking space
        internal static void SpawnTitleControllers(Transform trackingSpace)
        {
            AssetBundle assetBundle = AssetBundle.LoadFromFile(Path.Combine(Paths.PluginPath, "AssetBundles/assetbundle2"));
            if (assetBundle == null) return;
            GameObject controllerPrefab = assetBundle.LoadAsset<GameObject>("vr_controller_01_mrhat");
            foreach (VRHand hand in new[] { VRHand.Left, VRHand.Right })
            {
                GameObject tracked = new GameObject(hand + "TitleController");
                tracked.transform.SetParent(trackingSpace, false);
                tracked.AddComponent<TrackedPoseDriver>().SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController,
                    hand == VRHand.Left ? TrackedPoseDriver.TrackedPose.LeftPose : TrackedPoseDriver.TrackedPose.RightPose);
                GameObject model = CreateControllerModel(hand + "ControllerModel", tracked.transform, hand, controllerPrefab);
                HandSkeleton.Create(tracked.transform, hand, model);
            }
            SetSkeletonTemplate(controllerPrefab);
            assetBundle.Unload(false);
        }

        static GameObject CreateControllerModel(string name, Transform trackedHand, VRHand hand, GameObject fallbackPrefab)
        {
            GameObject holder = new GameObject(name);
            holder.transform.SetParent(trackedHand, false);

            GameObject fallback = Instantiate(fallbackPrefab);
            fallback.transform.SetParent(holder.transform, false);
            fallback.transform.localPosition = Vector3.zero;
            fallback.transform.localRotation = Quaternion.Euler(0, 180, 0);
            holder.layer = fallback.layer;

            Renderer fallbackRenderer = fallback.GetComponentInChildren<Renderer>();
            ControllerRenderModel model = holder.AddComponent<ControllerRenderModel>();
            model.hand = hand;
            model.fallback = fallback;
            model.template = fallbackRenderer != null ? fallbackRenderer.sharedMaterial : null;
            return holder;
        }
        public static void Spawn()
        {
            //creating Hands
            Var.rightHand = new GameObject("RightHand");
            Var.leftHand = new GameObject("LeftHand");

            Var.rightHand.transform.parent = GameObject.Find("VRParent").transform;
            Var.leftHand.transform.parent = GameObject.Find("VRParent").transform;


            TrackedPoseDriver rightTracker=Var.rightHand.AddComponent<TrackedPoseDriver>();
            TrackedPoseDriver leftTracker = Var.leftHand.AddComponent<TrackedPoseDriver>();

            rightTracker.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.RightPose);
            leftTracker.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.LeftPose);

            SphereCollider rCollider=Var.rightHand.AddComponent<SphereCollider>();
            SphereCollider lCollider = Var.leftHand.AddComponent<SphereCollider>();

            rCollider.radius = 0.0668935f;
            lCollider.radius = 0.0668935f;
            rCollider.isTrigger = true;
            lCollider.isTrigger=true;
            Var.rightHand.AddComponent<HandLabel>().rightHand=true;
            Var.leftHand.AddComponent<HandLabel>().rightHand = false;

            if (Var.leftHanded) {
                Var.rightHand.GetComponent<HandLabel>().rightHand = false;
                Var.leftHand.GetComponent<HandLabel>().rightHand = true;
            }
            
            // Fists: with no weapon equipped the hands hit with these same colliders
            foreach (VRHand hand in new[] { VRHand.Left, VRHand.Right })
            {
                WeaponCollision fist = (hand == VRHand.Left ? Var.leftHand : Var.rightHand).AddComponent<WeaponCollision>();
                fist.fist = true;
                fist.hand = hand;
            }

            //Rigidbody rHandBody=Var.rightHand.AddComponent<Rigidbody>();
            //Rigidbody lHandBody = Var.leftHand.AddComponent<Rigidbody>();

            //rHandBody.useGravity=false;
            //lHandBody.useGravity=false;

            string pluginFolderPath = Paths.PluginPath;


            string assetBundlePath = Path.Combine(pluginFolderPath, "AssetBundles/assetbundle2");


            AssetBundle assetBundle = AssetBundle.LoadFromFile(assetBundlePath);

            GameObject controllerPrefab = assetBundle.LoadAsset<GameObject>("vr_controller_01_mrhat");

            // rHand/lHand are toggled by other code to hide the controllers. They show SteamVR's model
            // of the connected controller; the bundled Vive wand is only a fallback.
            // Everything drawn on a hand hangs from its anchor, which keeps it out of walls (HandContact)
            HandContact.Create(Var.leftHand.transform, Var.rightHand.transform);
            Transform rightHolder = HandContact.Holder(VRHand.Right);
            Transform leftHolder = HandContact.Holder(VRHand.Left);
            rHand = CreateControllerModel("RightControllerModel", rightHolder, VRHand.Right, controllerPrefab);
            lHand = CreateControllerModel("LeftControllerModel", leftHolder, VRHand.Left, controllerPrefab);
            CreateHandSkeletons(leftHolder, rightHolder, controllerPrefab);
            WristHUD.Spawn(Var.leftHand.transform, Var.rightHand.transform, Var.VRCamera.transform);
            Var.InitModels();


            if (Var.leftHanded) { Var.handCam = Var.leftHand.AddComponent<Camera>(); }
            else { Var.handCam = Var.rightHand.AddComponent<Camera>(); }
            Var.handCam.stereoTargetEye=StereoTargetEyeMask.None;
            // Only its place and direction are used (PlayerActivate); on, it drew the whole world once more each frame
            Var.handCam.enabled = false;
            //Var.weaponObject = new GameObject("weapon");
            Var.body = new GameObject("Body");
            Var.body.AddComponent<BodyRotationController>();

            Var.body.AddComponent<SheathController>();
            WorldMenuDriver.Ensure();
            assetBundle.Unload(false);
            try
            {
                string watchBundlePath = Path.Combine(pluginFolderPath, "AssetBundles/watchandfonts");

                AssetBundle watchBundle = AssetBundle.LoadFromFile(watchBundlePath);

                GameObject watch = Instantiate(watchBundle.LoadAsset<GameObject>("Watch"));
                watch.AddComponent<WatchController>();

                watchBundle.Unload(false);
                watch.transform.SetParent(HandContact.Holder(VRHand.Left), false);
            }
            catch (Exception ex) { Plugin.LoggerInstance.LogError(ex.ToString()); }
            //example slot
            //putting new slots as static objects in Var would be good
            //Var.slot1 = Var.body.AddComponent<Slot>();
            //Var.slot1.Init(null, Actions.Jump, 0, new Vector3(0, 0, 0), 0, 0, 0);
        }
    }
}
