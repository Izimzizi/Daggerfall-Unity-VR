using UnityEngine;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DFUVR;
using HarmonyLib;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Questing;

namespace DFUVR
{
    public class WeaponCollision : MonoBehaviour
    {
        // Set by HeldWeapons: the item this weapon is, which equip slot it's from, and the hand holding it.
        // Without an item (older 3D models) it hits with DFU's right-hand weapon.
        public DaggerfallUnityItem item;
        public bool rightSlot = true;
        public VRHand hand = VRHand.Right;
        //public float velocityThreshold = 2.0f;

        //private Rigidbody rb;

        void Start()
        {
            //rb = GetComponent<Rigidbody>();
        }
        //private void Update()
        //{
        //    if (Input.GetKeyDown(KeyCode.Y))
        //    {

        //        WeaponManager weaponManager=GameObject.Find("PlayerAdvanced").GetComponent<WeaponManager>();
        //        weaponManager.ToggleSheath();

        //    }
        //}

        private void OnTriggerEnter(Collider other)
        {
            //Plugin.LoggerInstance.LogInfo("Hit something");
            bool hitSomething = false;

            if (other.GetComponent<DaggerfallEntityBehaviour>())
            {
                //Debug.Log("hit");
                //Vector3 relativeVelocity = rb.velocity;
                //if (relativeVelocity.magnitude > velocityThreshold)
                //{

                //Plugin.LoggerInstance.LogInfo("Hit Entity");

                //    Vector3 hitDirection = other.transform.position - transform.position;
                //    hitDirection = hitDirection.normalized;
                //    Debug.Log("Hit Direction: " + hitDirection);
                //}
                Vector3 hitDirection = other.transform.position - transform.position;
                Transform hitTransform = other.transform;
                WeaponManager weaponManager = GameObject.Find("PlayerAdvanced").GetComponent<WeaponManager>();
                DaggerfallUnityItem currentRightHandWeapon = (DaggerfallUnityItem)AccessTools.Field(typeof(WeaponManager), "currentRightHandWeapon").GetValue(weaponManager);
                hitDirection = hitDirection.normalized;
                //Debug.Log("Hit Direction: " + hitDirection);

                var playerId = GameManager.Instance.PlayerObject.GetInstanceID();
                if (playerId != other.gameObject.GetInstanceID())
                {
                    // DFU plays the hit sound of its active hand, so make it this weapon's hand for the hit
                    bool wasRightHand = weaponManager.UsingRightHand;
                    weaponManager.UsingRightHand = rightSlot;
                    try
                    {
                        weaponManager.WeaponDamage(item ?? currentRightHandWeapon, false, false, hitTransform, hitTransform.localPosition, hitDirection);
                    }
                    finally
                    {
                        weaponManager.UsingRightHand = wasRightHand;
                    }
                    hitSomething = true;
                }
            }
            else if (other.GetComponent<DaggerfallAction>())
            {
                Plugin.LoggerInstance.LogInfo("Hit action");
                DaggerfallAction action = other.GetComponent<DaggerfallAction>();
                if (Var.weaponManager != null)
                {
                    GameObject player = (GameObject)AccessTools.Field(typeof(WeaponManager), "player").GetValue(Var.weaponManager);
                    action.Receive(player, DaggerfallAction.TriggerTypes.Attack);
                    hitSomething = true;
                }
                else
                {
                    Plugin.LoggerInstance.LogError("null");
                }
            }
            else if (other.GetComponent<DaggerfallActionDoor>())
            {
                //Plugin.LoggerInstance.LogInfo("Hit door");
                DaggerfallActionDoor actionDoor = other.GetComponent<DaggerfallActionDoor>();
                if (actionDoor)
                {
                    actionDoor.AttemptBash(true);
                    hitSomething = true;
                }
            }

            if (hitSomething)
                VRControls.Haptic(hand, 0.6f);
        }
    }
}
