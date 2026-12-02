using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;

namespace DFUVR
{
    // The player's hand: a low-poly hand in one of its premade poses (HandModel), placed on the wrist SteamVR
    // tracks for the controller. The pose follows the controller's buttons, not finger tracking:
    //   holding a weapon                          grab
    //   grip held, index finger off the trigger    point
    //   grip held, thumb off the controller        thumbs up
    //   grip held                                  fist
    //   otherwise                                  open
    // Always shown while it's tracked, in place of the controller model; bare skin in the character's race's
    // tone, or the gauntlets' leather, chain or metal when they're worn. The pointing pose's index fingertip is the poke point for the UI panel, the quick menu
    // and the VR keyboard.
    //
    // Lives on a child of a tracked controller (raw pose space) at identity: the hand's anchor (HandContact), which
    // is only moved off identity to keep the drawn hand out of walls. Without SteamVR's wrist (Unity XR
    // fallback) or without the hand model, the controller model stays and the fingertip falls back to the
    // laser origin.
    public class HandSkeleton : MonoBehaviour
    {
        public VRHand hand;
        // The controller model this hand replaces while it's tracked
        public GameObject controllerModel;
        bool hidControllerModel;

        static readonly HandSkeleton[] instances = new HandSkeleton[2];
        static int lastRefreshFrame = -1;

        // The tracked wrist, in this object's space (the controller's raw pose)
        Vector3 wristPosition;
        Quaternion wristRotation;
        bool valid;
        Vector3 indexTipWorld;
        // The model's anchor as placed on the wrist (SteamVR's right wrist frame, mirrored on a left hand),
        // in this object's space: the frame held weapons are aligned to (WeaponFit)
        Vector3 framePosition;
        Quaternion frameRotation = Quaternion.identity;

        HandModel model;
        bool modelFailed;
        GameObject glove;
        MeshFilter gloveFilter;
        Material gloveMaterial;
        int shownPose = -1;
        float nextColourCheck;

        // Material whose shader is known to be in the build (the bundled controller's)
        public static Material Template;

        public static HandSkeleton Create(Transform trackedHand, VRHand hand, GameObject controllerModel)
        {
            GameObject go = new GameObject(hand + "HandSkeleton");
            go.transform.SetParent(trackedHand, false);
            HandSkeleton skeleton = go.AddComponent<HandSkeleton>();
            skeleton.hand = hand;
            skeleton.controllerModel = controllerModel;
            instances[(int)hand] = skeleton;
            return skeleton;
        }

        // Fingertip used for poking: the tracked one, even while the drawn hand is held back by a panel
        // (HandContact). False when there's neither a hand nor a laser for that hand.
        public static bool TryGetFingertip(VRHand hand, out Vector3 position)
        {
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton != null && skeleton.valid)
            {
                position = skeleton.indexTipWorld;
                return true;
            }
            Transform pointer = VRUIInput.Pointers[(int)hand];
            position = pointer != null ? pointer.position : Vector3.zero;
            return pointer != null;
        }

        // The placed hand's frame relative to its controller (the tracked transform this lives under). False
        // without the hand model or SteamVR's wrist.
        public static bool TryGetHandFrame(VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton != null && skeleton.valid)
            {
                position = skeleton.framePosition;
                rotation = skeleton.frameRotation;
                return true;
            }
            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        // The grab pose's vertices where the hand is now, in world space (for fitting things to the hand, like
        // the bow's arrow rest). False without the hand model or SteamVR's wrist.
        public static bool TryGetGrabVertices(VRHand hand, System.Collections.Generic.List<Vector3> world)
        {
            world.Clear();
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.glove == null)
                return false;
            if (skeleton.grabVertices == null)
                skeleton.grabVertices = skeleton.model.poses[skeleton.model.Pose("grab")].vertices;
            Matrix4x4 toWorld = skeleton.glove.transform.localToWorldMatrix;
            foreach (Vector3 v in skeleton.grabVertices)
                world.Add(toWorld.MultiplyPoint3x4(v));
            return world.Count > 0;
        }

        Vector3[] grabVertices;

        // The middle of a pose's mesh, relative to the hand's controller (this object sits at identity on it)
        public static bool TryGetPoseCentre(VRHand hand, string pose, out Vector3 local)
        {
            local = Vector3.zero;
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.glove == null)
                return false;
            Mesh mesh = skeleton.model.poses[skeleton.model.Pose(pose)];
            Transform glove = skeleton.glove.transform;
            local = glove.localPosition + glove.localRotation * mesh.bounds.center;
            return true;
        }

        // A capsule round the pose the hand shows now (its mesh's bounds, along their longest side), relative to
        // the hand's controller like TryGetPoseCentre. False without the hand model or SteamVR's wrist.
        public static bool TryGetPoseCapsule(VRHand hand, out Vector3 a, out Vector3 b, out float radius)
        {
            a = b = Vector3.zero;
            radius = 0f;
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.glove == null || skeleton.gloveFilter.sharedMesh == null)
                return false;
            Bounds bounds = skeleton.gloveFilter.sharedMesh.bounds;
            Vector3 extents = bounds.extents;
            int longest = extents.x >= extents.y && extents.x >= extents.z ? 0 : extents.y >= extents.z ? 1 : 2;
            float other1 = extents[(longest + 1) % 3], other2 = extents[(longest + 2) % 3];
            radius = Mathf.Clamp(Mathf.Max(other1, other2), 0.025f, 0.05f);
            Vector3 axis = Vector3.zero;
            axis[longest] = Mathf.Max(0f, extents[longest] - radius);
            Transform glove = skeleton.glove.transform;
            a = glove.localPosition + glove.localRotation * (bounds.center - axis);
            b = glove.localPosition + glove.localRotation * (bounds.center + axis);
            return true;
        }

        // Frame-guarded so pokes read this frame's hand whichever script asks first
        public static void Refresh()
        {
            if (lastRefreshFrame == Time.frameCount) return;
            lastRefreshFrame = Time.frameCount;
            for (int h = 0; h < 2; h++)
            {
                HandSkeleton skeleton = instances[h];
                if (skeleton != null && skeleton.isActiveAndEnabled)
                    skeleton.UpdateHand();
                else if (skeleton != null)
                    skeleton.valid = false;
            }
        }

        void UpdateHand()
        {
            if (model == null && !modelFailed)
                Build();
            valid = model != null && SteamVRInputBackend.TryGetWrist(hand, out wristPosition, out wristRotation);
            if (!valid)
                return;

            int pose = model.Pose(PoseName());
            if (pose != shownPose)
            {
                shownPose = pose;
                gloveFilter.sharedMesh = model.poses[pose];
            }

            // The model's anchor (its pose of SteamVR's wrist bone) goes on the tracked wrist, moved and
            // turned by the hand's placement
            Quaternion placedRotation;
            Vector3 placedPosition;
            model.Placement(out placedRotation, out placedPosition);
            framePosition = wristPosition + wristRotation * placedPosition;
            frameRotation = wristRotation * placedRotation;
            Quaternion toWrist = wristRotation * placedRotation * Quaternion.Inverse(model.anchorRotation);
            Vector3 offset = wristPosition + wristRotation * placedPosition - toWrist * model.anchorPosition;
            glove.transform.localPosition = offset;
            glove.transform.localRotation = toWrist;
            // The tracked fingertip: in the controller's space, not the solid hand's anchor's (HandContact), so
            // pokes follow the real finger while the drawn one rests on a panel
            indexTipWorld = TrackedSpace().TransformPoint(offset + toWrist * model.tip);
        }

        // The tracked controller this hand is drawn for (past the solid hand's anchor)
        Transform TrackedSpace()
        {
            Transform parent = transform.parent;
            return parent != null && HandContact.IsAnchor(parent) && parent.parent != null ? parent.parent : (parent != null ? parent : transform);
        }

        // The hand shows the pointing pose (poking with its index finger)
        public static bool ShowsPointing(VRHand hand)
        {
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            return skeleton != null && skeleton.valid && skeleton.model != null && skeleton.shownPose == skeleton.model.Pose("point");
        }

        string PoseName()
        {
            // Holding a bow's string while drawing
            if (BowDraw.Held != null && BowDraw.Held.DrawingWith(hand))
                return "fist";
            if (HeldWeapons.HoldingShown(hand))
                return "grab";
            // Near the keyboard the hand points on its own (WorldMenu.AutoPoint); last frame's fingertip
            if (!VRControls.Grip(hand))
                return valid && WorldMenu.AutoPointing(hand, indexTipWorld) ? "point" : "open";
            if (!VRControls.IndexOnTrigger(hand))
                return "point";
            if (!VRControls.ThumbResting(hand))
                return "thumbsup";
            return "fist";
        }

        void Build()
        {
            model = HandModel.Load(hand);
            if (model == null)
            {
                modelFailed = true;
                return;
            }
            glove = new GameObject("Hand");
            glove.transform.SetParent(transform, false);
            gloveFilter = glove.AddComponent<MeshFilter>();
            MeshRenderer renderer = glove.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gloveMaterial = HandModel.CreateMaterial();
            renderer.sharedMaterial = gloveMaterial;
            glove.SetActive(false);
        }

        void LateUpdate()
        {
            Refresh();
            bool show = valid && glove != null;
            if (glove != null && glove.activeSelf != show)
                glove.SetActive(show);
            if (show)
                UpdateColours();

            // The hand stands in for the controller model while it's tracked; when it's lost the model comes
            // back, unless a held weapon is hiding it (HeldWeapons)
            if (controllerModel != null)
            {
                if (show && controllerModel.activeSelf)
                {
                    controllerModel.SetActive(false);
                    hidControllerModel = true;
                }
                else if (!show && hidControllerModel)
                {
                    controllerModel.SetActive(!HeldWeapons.Holding(hand));
                    hidControllerModel = false;
                }
            }
        }

        // Bare skin, leather, or the chain or metal gauntlets' colour (checked once a second)
        void UpdateColours()
        {
            if (Time.unscaledTime < nextColourCheck)
                return;
            nextColourCheck = Time.unscaledTime + 1f;
            int look = GauntletLook();
            Races race = SkinRace();
            // Bare hands also change with the race
            int key = look == NoGauntlets ? 100 + (int)race : look;
            if (key == shownLook)
                return;
            shownLook = key;
            if (look == NoGauntlets)
                HandModel.Colour(gloveMaterial, HandModel.SkinRamp, SkinTone(race));
            else if (look == Leather)
                HandModel.Colour(gloveMaterial, HandModel.LeatherRamp, null);
            else
                HandModel.Colour(gloveMaterial, HandModel.GloveRamp, MetalColours[look]);
        }

        const int NoGauntlets = -2, Leather = -1, Chain = 10;
        int shownLook = int.MinValue;

        // The debug page's skin preview: a race whose skin the bare hands show instead of the character's
        public static Races? SkinPreview;
        public static readonly Races[] SkinRaces =
        {
            Races.Breton, Races.Redguard, Races.Nord, Races.DarkElf, Races.HighElf, Races.WoodElf, Races.Khajiit, Races.Argonian, Races.Vampire,
        };

        public static void NextSkinPreview()
        {
            int at = SkinPreview.HasValue ? System.Array.IndexOf(SkinRaces, SkinPreview.Value) : -1;
            SkinPreview = at + 1 < SkinRaces.Length ? SkinRaces[at + 1] : (Races?)null;
        }

        public static string SkinLabel
        {
            get { return SkinPreview.HasValue ? "Skin: " + SkinPreview.Value : "Skin: Character (" + SkinRace() + ")"; }
        }

        static Races SkinRace()
        {
            if (SkinPreview.HasValue)
                return SkinPreview.Value;
            PlayerEntity player = GameManager.HasInstance ? GameManager.Instance.PlayerEntity : null;
            return player != null ? player.Race : Races.Breton;
        }

        // Each race's mid skin tone (the ramp's shading is kept); werebeasts get fur
        static Color SkinTone(Races race)
        {
            switch (race)
            {
                case Races.Redguard: return new Color32(118, 76, 52, 255);
                case Races.Nord: return new Color32(204, 156, 132, 255);
                case Races.DarkElf: return new Color32(112, 106, 122, 255);
                case Races.HighElf: return new Color32(206, 172, 108, 255);
                case Races.WoodElf: return new Color32(162, 114, 74, 255);
                case Races.Khajiit: return new Color32(192, 142, 82, 255);
                case Races.Argonian: return new Color32(98, 126, 74, 255);
                case Races.Vampire: return new Color32(186, 176, 172, 255);
                case Races.Werewolf:
                case Races.Wereboar: return new Color32(104, 80, 58, 255);
                default: return HandModel.SkinRamp[5];   // Breton
            }
        }

        // Iron to Daedric (ArmorMaterialTypes 0x200..0x209), then chain
        static readonly Color[] MetalColours =
        {
            new Color32(92, 92, 98, 255), new Color32(150, 154, 160, 255), new Color32(192, 192, 202, 255), new Color32(172, 186, 160, 255),
            new Color32(172, 140, 92, 255), new Color32(150, 170, 192, 255), new Color32(92, 104, 94, 255), new Color32(44, 44, 54, 255),
            new Color32(92, 110, 72, 255), new Color32(112, 34, 34, 255), new Color32(124, 126, 130, 255),
        };

        // What's worn on the hands, by the gauntlets' material (the game's dye says SilverOrElven for leather,
        // chain and silver alike)
        static int GauntletLook()
        {
            PlayerEntity player = GameManager.HasInstance ? GameManager.Instance.PlayerEntity : null;
            DaggerfallUnityItem gloves = player != null ? player.ItemEquipTable.GetItem(EquipSlots.Gloves) : null;
            if (gloves == null)
                return NoGauntlets;
            int material = gloves.nativeMaterialValue;
            if (material >= 0x200)
                return Mathf.Clamp(material - 0x200, 0, 9);
            return material >= 0x100 ? Chain : Leather;
        }

        void OnDestroy()
        {
            if (instances[(int)hand] == this)
                instances[(int)hand] = null;
            if (gloveMaterial != null)
            {
                Destroy(gloveMaterial.mainTexture);
                Destroy(gloveMaterial);
            }
        }
    }
}
