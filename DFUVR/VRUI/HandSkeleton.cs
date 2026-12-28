using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;

namespace DFUVR
{
    // The player's hand: a low-poly hand in one of its premade poses (HandModel), placed on the wrist SteamVR
    // tracks for the controller. The pose follows the controller's buttons, not finger tracking:
    //   carrying a menu by its edge (PanelGrip)    hold, closed round it (HandGrasp), until it lets go; its thumb goes
    //                                              along with the stick of the automap's console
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

        // The fingertip as deep into a surface facing normal as its lowest point: a finger poking at an angle touches
        // with its pad's edge, not the middle of its tip, so a key goes down, and clicks, as the drawn finger
        // meets it. Its place on the surface stays the tip's middle.
        public static bool TryGetPokePoint(VRHand hand, Vector3 normal, out Vector3 position)
        {
            if (!TryGetFingertip(hand, out position))
                return false;
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.model.pointing == null)
                return true;
            Transform space = skeleton.TrackedSpace(), glove = skeleton.glove.transform;
            Vector3 local = Quaternion.Inverse(space.rotation * glove.localRotation) * normal;
            float lowest = 0f;
            foreach (Vector3 p in skeleton.model.pointing.tipPoints)
                lowest = Mathf.Min(lowest, Vector3.Dot(p - skeleton.model.tip, local));
            position += normal * (lowest * space.lossyScale.x);
            return true;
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

        // The shape of the pose the hand shows now, and where the hand is relative to its controller like
        // TryGetPoseCentre. False without the hand model or SteamVR's wrist.
        public static bool TryGetShape(VRHand hand, out Vector3 position, out Quaternion rotation, out HandShape shape)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            shape = null;
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.glove == null || skeleton.shownPose < 0)
                return false;
            Transform glove = skeleton.glove.transform;
            position = glove.localPosition;
            rotation = glove.localRotation;
            shape = skeleton.model.shapes[skeleton.shownPose];
            return true;
        }

        // What the hand model is like in one of its poses, whatever it shows now (its own space, TryGetGlove). Null without it
        public static HandShape ShapeOf(VRHand hand, string pose)
        {
            HandSkeleton skeleton = instances[(int)hand];
            return skeleton != null && skeleton.model != null ? skeleton.model.shapes[skeleton.model.Pose(pose)] : null;
        }

        // Where the hand model is relative to its controller, whatever the pose, and whether it's a right hand. False
        // (and at the controller) without the hand model or SteamVR's wrist.
        public static bool TryGetGlove(VRHand hand, out Vector3 position, out Quaternion rotation, out bool right)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            right = hand == VRHand.Right;
            Refresh();
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton == null || !skeleton.valid || skeleton.glove == null)
                return false;
            position = skeleton.glove.transform.localPosition;
            rotation = skeleton.glove.transform.localRotation;
            right = skeleton.model.right;
            return true;
        }

        // Shapes the hand's pose for carrying a menu to one this thick (the player's metres). hand: its rotation from
        // square to the side it holds, brought within what it can hold; at: where the menu's edge is in the model.
        // console: it's the automap's
        public static void CloseRound(VRHand which, ref Quaternion hand, float thickness, out Vector3 at, bool console = false)
        {
            at = Vector3.zero;
            HandSkeleton skeleton = instances[(int)which];
            if (skeleton == null || skeleton.model == null) return;
            skeleton.model.CloseRound(ref hand, thickness, out at, console);
            skeleton.thumbOn = Vector3.zero;
        }

        // After CloseRound, for the automap's console: how far along its side from the hand's middle a thumbstick is when
        // the thumb reaches it, and the thumb laid on it (the model's space; up: out of the stick's top)
        Vector3 thumbOn, thumbUp;
        public static float StickAlong(VRHand which, float inset, float height)
        {
            HandSkeleton skeleton = instances[(int)which];
            return skeleton != null && skeleton.model != null ? skeleton.model.StickAlong(inset, height) : 0f;
        }

        public static void LayThumb(VRHand which, Vector3 on, Vector3 up)
        {
            HandSkeleton skeleton = instances[(int)which];
            if (skeleton == null || skeleton.model == null) return;
            // Only when the stick has moved
            if ((on - skeleton.thumbOn).magnitude < 0.0001f && (up - skeleton.thumbUp).magnitude < 0.005f) return;
            skeleton.thumbOn = on;
            skeleton.thumbUp = up;
            skeleton.model.LayThumb(on, up);
        }

        // The tracked controller, and what the hand is drawn under (moved from it by HandContact)
        public static Transform Tracked(VRHand hand)
        {
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton != null) return skeleton.TrackedSpace();
            Transform pointer = VRUIInput.Pointers[(int)hand];
            return pointer != null ? pointer.parent : null;
        }

        public static Transform Drawn(VRHand hand)
        {
            HandSkeleton skeleton = instances[(int)hand];
            return skeleton != null ? skeleton.transform : Tracked(hand);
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

            UpdatePose();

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

        void UpdatePose()
        {
            int pose = model.Pose(PoseName());
            if (pose == shownPose) return;
            shownPose = pose;
            gloveFilter.sharedMesh = model.poses[pose];
        }

        // The pose again, this frame: a hand has just taken or let go of a menu
        public static void RefreshPose(VRHand hand)
        {
            HandSkeleton skeleton = instances[(int)hand];
            if (skeleton != null && skeleton.valid && skeleton.model != null) skeleton.UpdatePose();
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
            // Closed round a menu's edge whatever the fingers do
            if (PanelGrip.Holding(hand))
                return "hold";
            // Holding a bow's string while drawing
            if (BowDraw.Held != null && BowDraw.Held.DrawingWith(hand))
                return "fist";
            if (HeldWeapons.HoldingShown(hand))
                return "grab";
            // An ingredient, the ladle or a ring of the potion maker's
            if (PotionCauldron.HandOn(hand))
                return PotionCauldron.PoseOf(hand);
            // Near the keyboard the hand points on its own (WorldMenu.AutoPoint); last frame's fingertip
            if (!VRControls.Grip(hand))
                return valid && (WorldMenu.AutoPointing(hand, indexTipWorld) || PanelStandIn.AutoPoints(hand, indexTipWorld)) ? "point" : "open";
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

        public static void StepSkinPreview(int step)
        {
            // The character's own, then each race's
            int at = SkinPreview.HasValue ? System.Array.IndexOf(SkinRaces, SkinPreview.Value) + 1 : 0;
            at = VRSettingsWindow.Cycle(at, step, SkinRaces.Length + 1);
            SkinPreview = at > 0 ? SkinRaces[at - 1] : (Races?)null;
        }

        public static string SkinLabel
        {
            get { return SkinPreview.HasValue ? SkinPreview.Value.ToString() : "Own (" + SkinRace() + ")"; }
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
