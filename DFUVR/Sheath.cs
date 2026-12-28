using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using BepInEx;
using DaggerfallWorkshop.Game;
using UnityEngine.XR;


namespace DFUVR
{
    public class SheathController : MonoBehaviour 
    {
        public static GameObject sheath;
        public static GameObject sphere;
        public static SphereCollider sphereCollider;
        public static GameObject sheathOB;
        private static bool gripFlag=false;
        private static bool alreadyGripped=false;
        void Start()
        {
            sphere = new GameObject("Sphere");
            sphere.transform.parent=GameObject.Find("Body").transform;
            if (GameObject.Find("Body") == null) { Plugin.LoggerInstance.LogError("Body not found. Are you a ghost? Or did I just fuck smthn up?"); }
            //sphere.transform.localPosition = new Vector3(-0.155f,0,0);
            //sphere.transform.localPosition = Var.sheathOffset;
            //sphere.transform.localPosition = sphere.transform.parent.InverseTransformPoint(Var.sheathOffset);
            sphere.transform.Rotate(-231.724f, 0, 0);
            
            
            sphere.transform.localScale = new Vector3(0.25f, 0.25f, 0.25f);
            
            sphereCollider = sphere.AddComponent<SphereCollider>();
            sphereCollider.radius = 0.25f;
            sphereCollider.isTrigger = true;
            Var.sphereObject = sphere;
            sphere.AddComponent<SheathCollision>();

            Rigidbody rb=sphere.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity=false;
            //DebugSphere.CreateVisualizer(sphereCollider);

            string assetBundlePath = Path.Combine(Paths.PluginPath, "AssetBundles/weapons");


            AssetBundle assetBundle = AssetBundle.LoadFromFile(assetBundlePath);

            GameObject sheathInstance = assetBundle.LoadAsset<GameObject>("Sheath");

            GameObject sheath = Instantiate(sheathInstance);

            sheath.transform.parent = sphere.transform;
            sheath.transform.localRotation = Quaternion.identity;

            sheathOB = sheath;
            // The old 3D scabbard isn't shown: pixel weapons have their own (HeldWeapons, SpriteWeapon.CreateScabbard).
            // It stays as the place 3D fallback weapons hang from.
            foreach (Renderer renderer in sheath.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            //GameObject sheath = new GameObject("Sheath");
            //sheath.transform.parent = sphere.transform;
            //sheath.transform.localRotation = Quaternion.identity;

            assetBundle.Unload(false);
            Var.sheathObject=sheath;

            //sphere.transform.localPosition = sphere.transform.parent.InverseTransformPoint(Var.sheathOffset);
            sphere.transform.localPosition = Var.sheathOffset;
            // A belt round the waist, at the sheath's height (Belt.cs)
            Belt.Create(sphere.transform.parent);

        }
        //this will handle all interaction with the Sheath

        void Update()
        {
            // Weapon hand grip draws or sheathes once per grab (not while a menu is open: grip moves the panel)
            if (VRUIInput.IsUIOpen() || WeaponFit.Adjusting || VRSettingsWindow.Blocking || SheathPlacer.Active) { alreadyGripped = true; return; }
            gripFlag = VRControls.Grip(VRControls.Dominant);
            if (!gripFlag) { alreadyGripped = false; }
            // At the sheath, or at the grip of a weapon on the back
            GameObject mainHand = VRControls.Dominant == VRHand.Left ? Var.leftHand : Var.rightHand;
            bool atBack = gripFlag && !alreadyGripped && mainHand != null && HeldWeapons.NearBackGrip(mainHand.transform.position);
            if ((gripFlag && (SheathCollision.flag || atBack))&&!alreadyGripped)
            {
                alreadyGripped = true;
                WeaponManager weaponManager = GameObject.Find("PlayerAdvanced").GetComponent<WeaponManager>();
                weaponManager.ToggleSheath();
                // With nothing to draw it's the fists that are ready or not, which can't be seen
                if (Var.currentWeaponName == null)
                    VRToast.Show(weaponManager.Sheathed ? "Fists down" : "Fists up", 1f);
                
                
            }
            

        }
    
    
    }
}
