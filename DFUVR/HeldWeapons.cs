using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;

namespace DFUVR
{
    // What each hand holds. DFU equips a right-hand and a left-hand slot and swings one of them at a time;
    // in VR both are held at once (dual wielding):
    //   - the right-hand slot goes in the main hand and the left-hand slot in the off hand. The main hand is
    //     the right controller, or the left one in left-handed mode (Settings.txt line 6).
    //   - a bow always goes in the off hand (the bow hand) whichever slot it's in, and the main hand draws it.
    //   - a shield (DFU's left-hand slot) is held in the off hand, face out; put away it hangs on the back.
    // Each held weapon hits with its own item (WeaponCollision.item), so dual weapons deal their own damage.
    public static class HeldWeapons
    {
        static DaggerfallUnityItem shownRight, shownLeft, shownShield;

        // Held shield: the face this far outward from the off hand's controller, in metres
        const float ShieldOut = 0.06f;
        static readonly Vector3 ShieldOnBack = new Vector3(0f, 0.15f, -0.22f);
        static bool shownSheathed;

        // Put-away weapons on the body: one-handed ones hang hilt up at the sheath (the off hand's on the other
        // hip), bows and long weapons lie across the back. Positions are in the body's frame (Var.body: under
        // the head, turning with it), in metres.
        const float BackCarryLength = 1.1f;                       // weapons this long or longer go on the back
        static readonly Vector3 BackGrip = new Vector3(0.12f, 0.32f, -0.17f);   // over the main hand's shoulder (x mirrored for the left)
        static readonly Vector3 BowOnBack = new Vector3(0f, 0.2f, -0.2f);
        const float DrawReach = 0.2f;                             // how close the main hand must be to a grip on the back to draw

        // Grips of the put-away weapons on the back, where the main hand can grab to draw (SheathController)
        static readonly System.Collections.Generic.List<Transform> backGrips = new System.Collections.Generic.List<Transform>();

        public static bool NearBackGrip(Vector3 position)
        {
            foreach (Transform grip in backGrips)
                if (grip != null && (grip.position - position).sqrMagnitude < DrawReach * DrawReach)
                    return true;
            return false;
        }

        public static GameObject MainObject { get { return Var.weaponObject; } }
        public static GameObject OffObject { get { return Var.offHandWeaponObject; } }

        // Whether something is held in that hand (its controller model stays hidden)
        public static bool Holding(VRHand hand)
        {
            Transform handTransform = HandObject(hand) != null ? HandObject(hand).transform : null;
            return handTransform != null &&
                ((Var.weaponObject != null && Var.weaponObject.transform.IsChildOf(handTransform)) ||
                 (Var.offHandWeaponObject != null && Var.offHandWeaponObject.transform.IsChildOf(handTransform)));
        }

        // Something visible is held in that hand (a weapon hidden while a menu is open doesn't count)
        public static bool HoldingShown(VRHand hand)
        {
            Transform handTransform = HandObject(hand) != null ? HandObject(hand).transform : null;
            return handTransform != null &&
                ((Var.weaponObject != null && Var.weaponObject.activeInHierarchy && Var.weaponObject.transform.IsChildOf(handTransform)) ||
                 (Var.offHandWeaponObject != null && Var.offHandWeaponObject.activeInHierarchy && Var.offHandWeaponObject.transform.IsChildOf(handTransform)));
        }

        static GameObject HandObject(VRHand hand) { return hand == VRHand.Left ? Var.leftHand : Var.rightHand; }
        static GameObject ControllerModel(VRHand hand) { return hand == VRHand.Left ? Hands.lHand : Hands.rHand; }

        static DaggerfallUnityItem WeaponIn(ItemEquipTable equip, EquipSlots slot)
        {
            DaggerfallUnityItem item = equip.GetItem(slot);
            return item != null && item.ItemGroup == ItemGroups.Weapons ? item : null;
        }

        static DaggerfallUnityItem ShieldIn(ItemEquipTable equip)
        {
            DaggerfallUnityItem item = equip.GetItem(EquipSlots.LeftHand);
            return SpriteWeapon.IsShield(item) ? item : null;
        }

        public static bool IsBow(DaggerfallUnityItem item)
        {
            return item != null && DaggerfallUnity.Instance.ItemHelper.ConvertItemToAPIWeaponType(item) == WeaponTypes.Bow;
        }

        // True when the equipment or sheath state differs from what is shown
        public static bool Changed(WeaponManager weaponManager)
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return false;
            ItemEquipTable equip = GameManager.Instance.PlayerEntity.ItemEquipTable;
            return WeaponIn(equip, EquipSlots.RightHand) != shownRight || WeaponIn(equip, EquipSlots.LeftHand) != shownLeft ||
                ShieldIn(equip) != shownShield ||
                (weaponManager != null && weaponManager.Sheathed != shownSheathed) ||
                (waitingForBody && Var.body != null);
        }

        // Put-away weapons couldn't be shown yet because the body wasn't there
        static bool waitingForBody;

        public static void Clear()
        {
            waitingForBody = false;
            if (Var.weaponObject != null)
                Object.Destroy(Var.weaponObject);
            if (Var.offHandWeaponObject != null)
                Object.Destroy(Var.offHandWeaponObject);
            Var.weaponObject = null;
            Var.offHandWeaponObject = null;
            Var.currentWeaponName = null;
            backGrips.Clear();
            foreach (GameObject piece in gear)
                if (piece != null) Object.Destroy(piece);
            gear.Clear();
            hipGear = 0;
            if (Hands.rHand != null) Hands.rHand.SetActive(true);
            if (Hands.lHand != null) Hands.lHand.SetActive(true);
        }

        public static void Refresh(WeaponManager weaponManager)
        {
            Clear();
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return;
            ItemEquipTable equip = GameManager.Instance.PlayerEntity.ItemEquipTable;
            DaggerfallUnityItem right = WeaponIn(equip, EquipSlots.RightHand);
            DaggerfallUnityItem left = WeaponIn(equip, EquipSlots.LeftHand);
            DaggerfallUnityItem shield = ShieldIn(equip);
            bool sheathed = weaponManager != null && weaponManager.Sheathed;
            shownRight = right;
            shownLeft = left;
            shownShield = shield;
            shownSheathed = sheathed;

            // Slot to hand: right slot in the main hand, left slot in the off hand; a bow in the off hand
            VRHand main = VRControls.Dominant, off = VRControls.OffHand;
            DaggerfallUnityItem inMain = null, inOff = null;
            bool mainFromRightSlot = true, offFromRightSlot = false;
            if (IsBow(right) || IsBow(left))
            {
                inOff = IsBow(right) ? right : left;
                offFromRightSlot = inOff == right;
                inMain = inOff == right ? left : right;
                mainFromRightSlot = inMain == right;
            }
            else
            {
                inMain = right;
                inOff = left;
            }
            // A single one-handed weapon in the left slot still goes in the main hand
            if (inMain == null && inOff != null && !IsBow(inOff))
            {
                inMain = inOff;
                mainFromRightSlot = offFromRightSlot;
                inOff = null;
            }

            Var.currentWeaponName = inMain != null ? inMain.LongName : inOff != null ? inOff.LongName : null;
            // Scabbards and belt loops, drawn or not
            AddGear(inMain, false);
            AddGear(inOff, true);
            if (Var.body == null && (inMain != null || inOff != null))
                waitingForBody = true;

            if (shield != null && inOff == null)
                Var.offHandWeaponObject = sheathed ? StowShield(shield) : HoldShield(shield, off);

            if (sheathed)
            {
                if (inMain != null)
                    Var.weaponObject = SpriteWeapon.Supports(inMain) ? Stow(inMain, false) : Create3D(inMain, main, mainFromRightSlot, true);
                if (inOff != null && SpriteWeapon.Supports(inOff))
                    Var.offHandWeaponObject = Stow(inOff, true);
                return;
            }

            if (inMain != null)
                Var.weaponObject = Hold(inMain, main, mainFromRightSlot);
            if (inOff != null)
                Var.offHandWeaponObject = Hold(inOff, off, offFromRightSlot);
        }

        // Builds the item's held object in a hand and hides that hand's controller
        static GameObject Hold(DaggerfallUnityItem item, VRHand hand, bool rightSlot)
        {
            GameObject held = null;
            if (SpriteWeapon.Supports(item))
            {
                held = SpriteWeapon.Create(item);
                if (held != null)
                {
                    // Its grip in the hand, aligned to the drawn hand or the controller (WeaponFit)
                    held.transform.SetParent(HandContact.Holder(hand), false);
                    HeldFit fit = held.AddComponent<HeldFit>();
                    fit.hand = hand;
                    fit.template = item.TemplateIndex;
                    fit.Apply();
                }
            }
            if (held == null)
                held = Create3D(item, hand, rightSlot, false);
            if (held == null)
                return null;

            foreach (WeaponCollision collision in held.GetComponentsInChildren<WeaponCollision>(true))
            {
                collision.item = item;
                collision.rightSlot = rightSlot;
                collision.hand = hand;
            }
            BowDraw bow = held.GetComponent<BowDraw>();
            if (bow != null)
                bow.Setup(item, hand);
            GameObject controller = ControllerModel(hand);
            if (controller != null)
                controller.SetActive(false);
            return held;
        }

        // The shield on the off hand's forearm, face out (the shield's -X is outward from a left hand)
        static GameObject HoldShield(DaggerfallUnityItem item, VRHand hand)
        {
            GameObject shield = SpriteWeapon.CreateShield(item);
            if (shield == null)
                return null;
            shield.transform.SetParent(HandContact.Holder(hand), false);
            bool left = hand == VRHand.Left;
            // On a right hand the shield is mirrored (not turned), so its straps still run towards the elbow
            shield.transform.localScale = new Vector3(left ? 1f : -1f, 1f, 1f);
            // Placed like the weapons, so Adjust Fit can move it (the default: face out from the controller)
            HeldFit fit = shield.AddComponent<HeldFit>();
            fit.hand = hand;
            fit.template = item.TemplateIndex;
            fit.fallback = new Vector3(ShieldOut, 0f, 0f);
            fit.Apply();
            GameObject controller = ControllerModel(hand);
            if (controller != null)
                controller.SetActive(false);
            return shield;
        }

        // The shield on the back, face out behind the player
        static GameObject StowShield(DaggerfallUnityItem item)
        {
            Transform body = Var.body != null ? Var.body.transform : null;
            if (body == null)
            {
                waitingForBody = true;
                return null;
            }
            GameObject shield = SpriteWeapon.CreateShield(item);
            if (shield == null)
                return null;
            shield.transform.SetParent(body, false);
            shield.transform.localPosition = ShieldOnBack;
            // The face (-X) towards the body's back (-Z), the picture upright
            shield.transform.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            return shield;
        }

        // A pixel weapon put away on the body, with its colliders off (a flail's chain still swings)
        static GameObject Stow(DaggerfallUnityItem item, bool offHandSide)
        {
            Transform body = Var.body != null ? Var.body.transform : null;
            if (body == null)
                waitingForBody = true;
            GameObject stowed = body != null ? SpriteWeapon.Create(item) : null;
            if (stowed == null)
                return null;
            foreach (Collider collider in stowed.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            stowed.transform.SetParent(body, false);

            PlaceStowed(stowed.transform, item, stowed.GetComponent<MeshFilter>().sharedMesh, offHandSide, true);
            return stowed;
        }

        // Hanging at the hip: hilt up at the sheath, blade down and a little back, the flat facing out
        public static readonly Quaternion HipRotation = HipTurn();
        static Quaternion HipTurn()
        {
            Vector3 tip = new Vector3(0f, -1f, -0.35f).normalized;
            return Quaternion.LookRotation(tip, Vector3.Cross(tip, Vector3.right));
        }

        // Where a put-away weapon (or its scabbard or belt loop, in the same frame) goes on the body (its
        // parent): bows and long weapons across the back, the rest at the sheath, following it (FollowSheath)
        // with the off hand's on the other hip. Returns whether it's at the hip.
        static bool PlaceStowed(Transform stowed, DaggerfallUnityItem item, Mesh mesh, bool offHandSide, bool isWeapon)
        {
            // The main hand's side: the shoulder a weapon on the back is drawn over
            float mainSide = VRControls.Dominant == VRHand.Right ? 1f : -1f;
            bool isBow = IsBow(item);
            float length = mesh == null ? 0f : isBow ? mesh.bounds.size.y : mesh.bounds.max.z;   // melee: from the grip to the tip
            if (isBow)
            {
                // Across the back, upper limb over the main hand's shoulder, string against the back
                Vector3 along = new Vector3(mainSide * 0.6f, 1f, 0f).normalized;
                stowed.localPosition = BowOnBack;
                stowed.localRotation = Quaternion.LookRotation(Vector3.back, along);
                return false;
            }
            if (length >= BackCarryLength)
            {
                // Across the back, grip over the main hand's shoulder, the flat against the back
                Vector3 tip = new Vector3(-mainSide * 0.5f, -1f, 0f).normalized;
                Vector3 grip = BackGrip;
                grip.x *= mainSide;
                stowed.localPosition = grip;
                stowed.localRotation = Quaternion.LookRotation(tip, Vector3.Cross(tip, Vector3.forward));
                if (isWeapon)
                    backGrips.Add(stowed);
                return false;
            }
            FollowSheath follow = stowed.gameObject.AddComponent<FollowSheath>();
            follow.offSide = offHandSide;
            follow.Place();
            stowed.localRotation = HipRotation;
            return true;
        }

        // What stays on the body whether the weapon is drawn or not: a blade's scabbard, or a belt loop for
        // anything else, where the weapon hangs when put away
        static readonly System.Collections.Generic.List<GameObject> gear = new System.Collections.Generic.List<GameObject>();
        static int hipGear;

        // Something hangs at the hip (SheathPlacer shows a belt loop when nothing does)
        public static bool HasHipGear { get { return hipGear > 0; } }

        static void AddGear(DaggerfallUnityItem item, bool offHandSide)
        {
            Transform body = Var.body != null ? Var.body.transform : null;
            if (item == null || body == null || !SpriteWeapon.Supports(item) || IsBow(item))
                return;
            GameObject piece = SpriteWeapon.IsBlade(item) ? SpriteWeapon.CreateScabbard(item) : SpriteWeapon.CreateBeltLoop();
            if (piece == null)
                return;
            piece.transform.SetParent(body, false);
            if (PlaceStowed(piece.transform, item, SpriteWeapon.WeaponMesh(item), offHandSide, false))
                hipGear++;
            gear.Add(piece);
        }

        // The plugin's own 3D models, for anything without pixel art
        static GameObject Create3D(DaggerfallUnityItem item, VRHand hand, bool rightSlot, bool sheathed)
        {
            WeaponTypes weaponType = DaggerfallUnity.Instance.ItemHelper.ConvertItemToAPIWeaponType(item);
            HandObject handObject = null;
            string name = item.LongName ?? "";
            if (weaponType != WeaponTypes.Bow && Var.handObjectsByName.ContainsKey(name))
                handObject = Var.handObjectsByName[name];
            else if (weaponType == WeaponTypes.None || !Var.handObjects.TryGetValue(weaponType, out handObject))
            {
                Plugin.LoggerInstance.LogWarning("No hand model for '" + name + "' (" + weaponType + "); showing the controllers");
                return null;
            }

            GameObject held = Object.Instantiate(handObject.gameObject);
            Collider collider = held.GetComponent<Collider>();
            if (sheathed)
            {
                if (collider != null) collider.enabled = false;
                held.transform.SetParent(Var.sheathObject.transform);
                held.transform.localPosition = handObject.sheatedPositionOffset;
                held.transform.localRotation = handObject.sheatedRotationOffset;
            }
            else
            {
                if (collider != null) collider.enabled = true;
                held.transform.SetParent(HandContact.Holder(hand));
                held.transform.localPosition = handObject.unsheatedPositionOffset;
                held.transform.localRotation = handObject.unsheatedRotationOffset;
            }
            held.SetActive(true);
            return held;
        }
    }
}
