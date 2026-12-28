using UnityEngine;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DFUVR;
using HarmonyLib;
using System.Collections.Generic;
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
        // An empty hand's own (SpawnHands puts one on each): it hits as a fist, with DFU's hand-to-hand damage
        public bool fist;

        // How fast it has to come (m/s in the player's own metres, against the body, so neither walking nor turning
        // counts). Any touch of an enemy with a weapon is a hit, but townspeople die of one, and walk into a drawn weapon
        // by themselves; and a hand closes near people and doors for other reasons than hitting them.
        const float PersonSpeed = 2f, FistSpeed = 1.5f;
        // The same hand hits the same one again after this at the earliest: a flail's handle and head are one blow
        const float HitsAgainAfter = 0.35f;

        // Its far end: the corner of its collider furthest from the grip
        Vector3 end;
        Vector3 endWas;
        bool tracked;
        float speed;
        // What it touches but came to too slowly: a swing from there still hits
        readonly HashSet<Collider> waiting = new HashSet<Collider>();
        // When each hand last hit whom
        static readonly Dictionary<int, float>[] lastHits = { new Dictionary<int, float>(), new Dictionary<int, float>() };

        void Start()
        {
            Collider own = GetComponent<Collider>();
            BoxCollider box = own as BoxCollider;
            MeshCollider mesh = own as MeshCollider;
            SphereCollider sphere = own as SphereCollider;
            if (sphere != null) end = sphere.center;
            Bounds bounds = box != null ? new Bounds(box.center, box.size) : mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.bounds : new Bounds(end, Vector3.zero);
            Vector3 e = bounds.extents, c = bounds.center;
            end = c + new Vector3(c.x < 0f ? -e.x : e.x, c.y < 0f ? -e.y : e.y, c.z < 0f ? -e.z : e.z);
        }

        void Update()
        {
            // (nor does what the hand did while a menu held the time)
            if (Var.VRParent == null || Time.deltaTime <= 0f)
            {
                tracked = false;
                speed = 0f;
                return;
            }
            Vector3 tip = transform.TransformPoint(end);
            if (!fist)
            {
                // As the real hand has it: a wall pushes the drawn one back as fast as the player walks at it (HandContact)
                Transform holder = HandContact.Holder(hand);
                GameObject controller = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
                if (holder != null && controller != null) tip = controller.transform.TransformPoint(holder.InverseTransformPoint(tip));
            }
            Vector3 now = Var.VRParent.transform.InverseTransformPoint(tip);
            float moved = (now - endWas).magnitude;
            // (a jump is a recentre or lost tracking, not a swing)
            speed = tracked && moved < 0.6f ? Mathf.Lerp(speed, moved / Time.deltaTime, 0.5f) : 0f;
            endWas = now;
            tracked = true;
            // Opening the hand after a punch isn't using what it points at
            if (fist && speed >= FistSpeed && FistReady) HandTouch.UseGrip(hand);
        }

        void OnDisable()
        {
            waiting.Clear();
            tracked = false;
            speed = 0f;
        }

        // Fists hit when the weapons are drawn (toggled at the sheath) and there are none: a hand closed on something
        // else, or pointing, isn't one
        bool FistReady
        {
            get
            {
                WeaponManager weapons = GameManager.Instance.WeaponManager;
                return weapons != null && !weapons.Sheathed && Var.currentWeaponName == null && !HeldWeapons.Holding(hand)
                    && VRControls.Grip(hand) && !HandSkeleton.ShowsPointing(hand)
                    && !GameManager.Instance.PlayerEntity.IsParalyzed
                    // (a hand with a spell in it casts it as it opens, and doesn't punch: DFU puts the weapons away too)
                    && !GameManager.Instance.PlayerEffectManager.HasReadySpell && !GameManager.Instance.PlayerSpellCasting.IsPlayingAnim
                    && !PhysicalClimbing.Engaged && !PhysicalClimbing.Holding(hand)
                    && !VRUIInput.IsUIOpen() && !WorldMenu.AnyOpen && !VRSettingsWindow.Blocking && !WeaponFit.Adjusting && !SheathPlacer.Active;
            }
        }

        // Hits whom it touches, unless it's too slow (false: it may yet)
        bool Hit(DaggerfallEntityBehaviour target)
        {
            if (target == GameManager.Instance.PlayerEntityBehaviour) return true;
            if (fist && (speed < FistSpeed || !FistReady)) return false;
            if (speed < PersonSpeed && target.GetComponent<MobilePersonNPC>() != null) return false;

            Dictionary<int, float> last = lastHits[(int)hand];
            int id = target.GetInstanceID();
            float when;
            if (last.TryGetValue(id, out when) && Time.time - when < HitsAgainAfter) return true;
            last[id] = Time.time;

            Transform hitTransform = target.transform;
            Vector3 hitDirection = (hitTransform.position - transform.position).normalized;
            WeaponManager weaponManager = GameManager.Instance.WeaponManager;
            DaggerfallUnityItem currentRightHandWeapon = (DaggerfallUnityItem)AccessTools.Field(typeof(WeaponManager), "currentRightHandWeapon").GetValue(weaponManager);
            // DFU plays the hit sound of its active hand, so make it this weapon's hand for the hit
            bool wasRightHand = weaponManager.UsingRightHand;
            weaponManager.UsingRightHand = rightSlot;
            try
            {
                weaponManager.WeaponDamage(fist ? null : item ?? currentRightHandWeapon, false, false, hitTransform, hitTransform.localPosition, hitDirection);
            }
            finally
            {
                weaponManager.UsingRightHand = wasRightHand;
            }
            VRControls.Haptic(hand, 0.6f);
            return true;
        }

        private void OnTriggerEnter(Collider other)
        {
            DaggerfallEntityBehaviour target = other.GetComponent<DaggerfallEntityBehaviour>();
            if (target != null)
            {
                if (!Hit(target)) waiting.Add(other);
                return;
            }
            if (fist && (speed < FistSpeed || !FistReady)) return;

            bool hitSomething = false;
            if (other.GetComponent<DaggerfallAction>())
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

        private void OnTriggerStay(Collider other)
        {
            if (waiting.Count == 0 || !waiting.Contains(other)) return;
            DaggerfallEntityBehaviour target = other.GetComponent<DaggerfallEntityBehaviour>();
            if (target == null || Hit(target)) waiting.Remove(other);
        }

        private void OnTriggerExit(Collider other) { waiting.Remove(other); }
    }
}
