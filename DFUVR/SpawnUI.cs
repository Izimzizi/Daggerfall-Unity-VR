using BepInEx;
using BepInEx.Logging;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;
using HarmonyLib;
using System.Reflection;
using HarmonyLib.Tools;
using System;
namespace DFUVR
{
    public class UI : MonoBehaviour
    {

        // Start is called before the first frame update
        void Start()
        {

        }

        // Update is called once per frame
        void Update()
        {

        }
        public static IEnumerator Spawn()
        {
            // DFU's startup scene (the options window before the title menu) has no player rig. Players can turn
            // that window off in DFU's own settings, and then the game scene is the first scene this runs in, so
            // the scene is told apart by the player's SmoothFollower, not by being first.
            bool startupScene = GameObject.Find("SmoothFollower") == null;
            bool startupScreen = startupScene;
            
            string assetBundlePath = Path.Combine(Paths.PluginPath, "AssetBundles", "assetbundle0");


            AssetBundle assetBundle = AssetBundle.LoadFromFile(assetBundlePath);

            Mesh mesh = assetBundle.LoadAsset<Mesh>("uWC_Board");
            Material wMat = assetBundle.LoadAsset<Material>("uWC_Unlit");


            assetBundle.Unload(false);
            GameObject vrui = new GameObject("VRUI");
            UICamera.AddUI(vrui);
            MeshFilter mFilter = vrui.AddComponent<MeshFilter>();
            mFilter.mesh = mesh;
            MeshRenderer meshRenderer = vrui.AddComponent<MeshRenderer>();
            meshRenderer.material = wMat;
            MeshCollider collider = vrui.AddComponent<MeshCollider>();
            collider.convex = true;
            vrui.AddComponent<PanelGrab>();
            vrui.AddComponent<Panel3D>();
            if (startupScene)
            {
                GameObject parentObject = new GameObject("CamParent");

                GameObject cam = Camera.main.gameObject;
                GameObject tracker = new GameObject("Tracker");
                TrackedPoseDriver trackedPoseDriver = tracker.AddComponent<TrackedPoseDriver>();
                trackedPoseDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Head);
                //parentObject.transform.position = cam.transform.position-new Vector3(0,-1.2f,0);
                //parentObject.transform.position = new Vector3(-33-cam.transform.localPosition.x,-10, -54.41f-cam.transform.localPosition.z);
                //cam.transform.Rotate(0, -90, 0);
                cam.transform.parent = parentObject.transform;
                //Debug.Log(tracker.transform.position.x);
                //parentObject.transform.position = new Vector3(-33 - cam.transform.localPosition.x, -10, -54.41f - cam.transform.localPosition.z);
                // Wait for the headset's pose (at least a second, as before), then turn and shift the camera's
                // parent so the head is at the same spot facing the same way every time, wherever SteamVR's
                // tracking origin has drifted to (the startup window and its town behind it are laid out for that)
                yield return new WaitForSecondsRealtime(1);
                float giveUp = Time.realtimeSinceStartup + 5f;
                while (tracker.transform.localPosition.sqrMagnitude < 1e-6f && Time.realtimeSinceStartup < giveUp)
                    yield return null;
                Vector3 tracked = tracker.transform.localPosition;
                Vector3 facing = tracker.transform.localRotation * Vector3.forward;
                Vector3 top = tracker.transform.localRotation * Vector3.up;
                Vector3 flat = facing - top * facing.y;
                float trackedYaw = flat.x * flat.x + flat.z * flat.z > 1e-6f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : 0f;
                // The old fixed turn (-90 degrees), now from the head's own facing instead of the tracking origin's
                Quaternion turn = Quaternion.Euler(0f, -90f - trackedYaw, 0f);
                parentObject.transform.rotation = turn;
                Vector3 shift = turn * new Vector3(tracked.x, 0f, tracked.z);
                parentObject.transform.position = new Vector3(-shift.x, -10, -shift.z);
                Plugin.LoggerInstance.LogInfo("Startup scene recentred: head tracked at " + tracked.ToString("F2") + " facing " + trackedYaw.ToString("0")
                    + " degrees; camera now at " + cam.transform.position.ToString("F2") + " facing " + cam.transform.eulerAngles.y.ToString("0"));
                //parentObject.transform.position = new Vector3(-cam.);
                //cam.transform.position = Vector3.zero;



                // Same panel as in game: DFU's UI is rendered into it (Calibrate below), sized by screen aspect
                Transform head = Camera.main.transform;
                PanelGrab.PlaceInFront(vrui.transform, head, PanelGrab.DefaultDistance);
                float startupAspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
                vrui.transform.localScale = new Vector3(UIPanelHeight * startupAspect, UIPanelHeight, 1);

                try
                {
                    GameObject menuWorld = GameObject.Find("DaggerfallBlock [CUSTAA06.RMB]");
                    menuWorld.transform.localPosition = new Vector3(55, 0, -40);
                    menuWorld.transform.localRotation = Quaternion.Euler(0, 270, 0);
                }
                catch
                {
                    Plugin.LoggerInstance.LogError("Background world not found");
                }

            }
            else
            {
                GameObject cameraObject = new GameObject("VRCamera");
                GameObject vrparent = new GameObject("VRParent");
                vrparent.transform.parent = GameObject.Find("SmoothFollower").transform;

                //cameraObject.transform.parent = GameObject.Find("SmoothFollower").transform;
                cameraObject.transform.parent = vrparent.transform;

                Camera.main.stereoTargetEye = StereoTargetEyeMask.None;
                Camera.main.gameObject.GetComponent<AudioListener>().enabled = false;
                Var.VRCamera = cameraObject.AddComponent<Camera>();
                Var.VRCamera.stereoTargetEye = StereoTargetEyeMask.Both;
                Var.VRCamera.nearClipPlane = 0.01f;
                Var.VRCamera.gameObject.AddComponent<AudioListener>().enabled = true;

                int automapLayer = LayerMask.NameToLayer("Automap");
                // The house or ship shown while buying one is a model in the scene, which only its window's camera is to
                // draw (12 is what DaggerfallBankPurchasePopUp takes without the layer)
                int purchaseLayer = LayerMask.NameToLayer("BankPurchase");
                if (purchaseLayer < 0) purchaseLayer = 12;
                Var.VRCamera.cullingMask = ~((1 << automapLayer) | (1 << purchaseLayer));

                Var.VRCamera.farClipPlane = Camera.main.farClipPlane;
                FlatCamera.Rest(Camera.main, (1 << automapLayer) | (1 << purchaseLayer));

                vrparent.transform.localPosition = new Vector3(0, (float)Var.heightOffset, 0);
                vrparent.transform.localScale = Vector3.one * Var.worldScale;


                //GameObject laserPointer = GameObject.Find("LaserPointer");
                //laserPointer.transform.parent = vrparent.transform;

                //vrui.transform.position = Var.VRCamera.transform.position + new Vector3(0, 1.5f, 2f);

                //vrui.transform.parent = GameObject.Find("SmoothFollower").transform;
                vrui.transform.parent = vrparent.transform;
                // Keep the panel height and follow the screen aspect, which is the aspect DFU lays its UI out in
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
                vrui.transform.localScale = new Vector3(UIPanelHeight * aspect, UIPanelHeight, 1);

                Hands.Spawn();

                // Head over the character, facing its way, once tracked (Recenter); the cellar and panels wait for it
                Var.VRParent = vrparent;
                Recenter.RigBuilt();

                // No world is loaded until a game starts, so stand in a small room meanwhile
                LoadingRoom.Create(vrparent.transform);




            }


            CreateMenuController();
            Var.isFirst = false;

            if (startupScreen)
                yield return Calibrate();



        }
        // Height of the in-game UI panel in meters; width follows the screen aspect
        public const float UIPanelHeight = 1.08f;
        // Distance of the startup-screen panel from the head, in meters

        public static IEnumerator CalibrateDelayed()
        {
            yield return new WaitForSecondsRealtime(1);
            yield return Calibrate();
        }

        public static IEnumerator Calibrate()
        {

            string assetBundlePath = Path.Combine(Paths.PluginPath, "AssetBundles", "assetbundle1");


            AssetBundle assetBundle = AssetBundle.LoadFromFile(assetBundlePath);

            Shader uIShader = assetBundle.LoadAsset<Shader>("UniShade");



            assetBundle.Unload(false);
            //Debug.Log("Entered Coroutine");
            GameObject vrui = GameObject.Find("VRUI");
            if (vrui == null || vrui.GetComponent<UserInterfaceRenderTarget>() != null)
                yield break;
            UserInterfaceRenderTarget newTarget = vrui.AddComponent<UserInterfaceRenderTarget>();
            //wTexture.type = WindowTextureType.Desktop;
            
            //wTexture.desktopIndex = 1;
            yield return new WaitForSecondsRealtime(1);

            //wTexture.desktopIndex = 0;
            //yield return new WaitForSecondsRealtime(0.1f);
            //wTexture.type = WindowTextureType.Window;
            DaggerfallUI daggerfallUI = GameObject.Find("DaggerfallUI").GetComponent<DaggerfallUI>();
            FieldInfo directionField = AccessTools.Field(typeof(DaggerfallUI), "customRenderTarget");//customRenderTarget is private so I have to get it using AccessTools.Field
            if (directionField != null)
            {
                directionField.SetValue(daggerfallUI, newTarget);
            }
            MeshRenderer meshRenderer = vrui.GetComponent<MeshRenderer>();
            Material cMat = new Material(uIShader);
            meshRenderer.material = cMat;
            // The render texture is recreated when the screen aspect changes, so keep the material in sync
            vrui.AddComponent<UITextureBinder>().Init(newTarget, cMat);
            //vrui.SetActive(true);
            Var.isCalibrated = true;



            //Debug.Log("I hope this worked");

        }
        public static void CreateMenuController()
        {
            try
            {
                GameObject emptyObject = new GameObject("LaserPointer");
                // Tracked poses are relative to the parent, so the laser must share the head's tracking space:
                // VRParent in game, CamParent on the startup and first-start screens
                Camera head = Var.VRCamera != null ? Var.VRCamera : Camera.main;
                Transform trackingSpace = head != null ? head.transform.parent : null;
                if (trackingSpace != null)
                    emptyObject.transform.SetParent(trackingSpace, false);
                Plugin.LoggerInstance.LogInfo("Laser tracking space: " + (trackingSpace != null ? trackingSpace.name : "world") + " (camera " + (head != null ? head.name : "none") + ")");
                // SPC styles the beam
                LineRenderer lineRenderer = emptyObject.AddComponent<LineRenderer>();

                TrackedPoseDriver trackedPoseDriver = emptyObject.AddComponent<TrackedPoseDriver>();
                trackedPoseDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.RightPose);

                if (Var.leftHanded) { trackedPoseDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.LeftPose); }

                SPC spcScript = emptyObject.AddComponent<SPC>();
                spcScript.Initialize(lineRenderer, trackedPoseDriver);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError(e.ToString());
            }
        }
        public static void HideUI()
        {
            GameObject.Find("VRUI").SetActive(false);
        }
        public static void ShowUI() 
        {
            GameObject.Find("VRUI").SetActive(true);
        }
    }
}


