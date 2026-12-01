using UnityEngine;

namespace DFUVR
{
    // Placing the sheath, from the VR settings window's Player page (Place Sheath). The window closes and
    // the sheath stays where it is until a hand grips it (within GrabReach of it, or of the off-hand side's
    // mirror image): then it follows that hand until grip is let go. Quick Menu or the settings hold saves
    // it (Settings.txt line 3) and brings the window back (WorldMenuDriver); B (Inventory) puts it back
    // where it was. Meanwhile grip does nothing else (no drawing, body slots, activating or climbing).
    //
    // The sheath is Var.sphereObject (SheathController), in the body's frame; what hangs at the hip follows
    // it every frame (FollowSheath), so the scabbard and a sheathed weapon move with it.
    public class SheathPlacer : MonoBehaviour
    {
        public static SheathPlacer Instance { get; private set; }
        public static bool Active { get { return Instance != null; } }

        // How close (metres, the player's own) a hand must be to take hold of it
        const float GrabReach = 0.12f;
        // Where Reset Sheath puts it (the shipped Settings.txt's), in the body's frame
        static readonly Vector3 DefaultPosition = new Vector3(-0.1195f, 0.0789f, -0.0283f);

        Vector3 startPosition;
        int hand = -1;
        bool mirrored;
        Vector3 offset;
        GameObject marker;
        static bool cancelHeld;

        public static void Begin()
        {
            if (Instance != null) return;
            if (Var.sphereObject == null)
            {
                VRToast.Show("The sheath is placed in game: load a game first", 3f);
                return;
            }
            Instance = new GameObject("SheathPlacer").AddComponent<SheathPlacer>();
        }

        void Awake()
        {
            startPosition = Var.sphereObject.transform.localPosition;
            // With nothing at the hip, a belt loop shows where the sheath is
            if (!HeldWeapons.HasHipGear && Var.sphereObject.transform.parent != null)
            {
                marker = SpriteWeapon.CreateBeltLoop();
                if (marker != null)
                {
                    marker.transform.SetParent(Var.sphereObject.transform.parent, false);
                    marker.transform.localRotation = HeldWeapons.HipRotation;
                    marker.AddComponent<FollowSheath>().Place();
                }
            }
            VRToast.Show("Grip the sheath to move it. Quick Menu: save. B: cancel", 4f);
            Plugin.LoggerInstance.LogInfo("Placing the sheath");
        }

        void OnDestroy()
        {
            if (marker != null) Destroy(marker);
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (Var.sphereObject == null)
            {
                Destroy(gameObject);
                return;
            }
            Transform sheath = Var.sphereObject.transform;
            Transform body = sheath.parent;
            if (body == null) return;

            if (hand >= 0)
            {
                Transform held = HandTransform((VRHand)hand);
                if (held == null || !VRControls.Grip((VRHand)hand))
                {
                    hand = -1;
                    return;
                }
                Vector3 target = body.InverseTransformPoint(held.position) + offset;
                if (mirrored) target.x = -target.x;
                sheath.localPosition = target;
                Var.sheathOffset = target;
                return;
            }

            for (int h = 0; h < 2; h++)
            {
                VRHand which = (VRHand)h;
                Transform held = HandTransform(which);
                if (held == null || !VRControls.GripDown(which)) continue;
                Vector3 local = body.InverseTransformPoint(held.position);
                Vector3 at = sheath.localPosition;
                Vector3 mirror = new Vector3(-at.x, at.y, at.z);
                float reach = GrabReach;
                bool near = (local - at).sqrMagnitude < reach * reach;
                bool nearMirror = !near && (local - mirror).sqrMagnitude < reach * reach;
                if (!near && !nearMirror) continue;
                hand = h;
                mirrored = nearMirror;
                offset = (mirrored ? mirror : at) - local;
                VRControls.Haptic(which, 0.05f, 0.6f);
                break;
            }
        }

        static Transform HandTransform(VRHand hand)
        {
            GameObject go = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            return go != null ? go.transform : null;
        }

        // Keeps where it is now (Quick Menu or the settings hold)
        public static void Stop()
        {
            if (Instance == null) return;
            Destroy(Instance.gameObject);
            Instance = null;
            Var.SaveHeight();
            VRToast.Show("Sheath saved", 1.5f);
            Plugin.LoggerInstance.LogInfo("Sheath placed at " + Var.sphereObject.transform.localPosition.ToString("F3"));
        }

        // Puts it back where it was (B)
        public static void Cancel()
        {
            if (Instance == null) return;
            if (Var.sphereObject != null)
            {
                Var.sphereObject.transform.localPosition = Instance.startPosition;
                Var.sheathOffset = Instance.startPosition;
            }
            Destroy(Instance.gameObject);
            Instance = null;
            cancelHeld = true;
            VRToast.Show("Sheath not moved", 1.5f);
        }

        // Back to where the mod puts it at first, saved
        public static void Reset()
        {
            if (Var.sphereObject == null)
            {
                VRToast.Show("The sheath is placed in game: load a game first", 3f);
                return;
            }
            Var.sphereObject.transform.localPosition = DefaultPosition;
            Var.sheathOffset = DefaultPosition;
            Var.SaveHeight();
            VRToast.Show("Sheath back at the hip", 1.5f);
        }

        // The B that cancelled must not also open the inventory (VRActionPatches)
        public static bool BlocksInventory
        {
            get
            {
                if (cancelHeld && !VRControls.Get(VRAction.Inventory))
                    cancelHeld = false;
                return Active || cancelHeld;
            }
        }
    }

    // Keeps something hanging at the hip where the sheath is (the off hand's side mirrored), in its
    // parent's frame (the body, like the sheath)
    public class FollowSheath : MonoBehaviour
    {
        public bool offSide;

        void LateUpdate() { Place(); }

        public void Place()
        {
            if (Var.sphereObject == null || transform.parent == null) return;
            Vector3 at = transform.parent.InverseTransformPoint(Var.sphereObject.transform.position);
            if (offSide) at.x = -at.x;
            transform.localPosition = at;
        }
    }
}
