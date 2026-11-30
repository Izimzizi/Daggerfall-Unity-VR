using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Utility;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Drawing and shooting a pixel-art bow (SpriteWeapon) held in the bow hand. The other hand grabs the
    // string with its trigger near the string's middle and pulls back: the string follows the hand, the
    // limbs bend and an arrow lies on the string. Letting go of the trigger shoots along the arrow, from the
    // string through the grip, faster the further the string was drawn.
    //
    // Bow local frame: the bow runs along Y (upper limb up), arrows fly along +Z, the string is on the -Z side.
    public class BowDraw : MonoBehaviour
    {
        // The bow being held, if any (DFU's own trigger-to-shoot is off while there is one, see BowPatch)
        public static BowDraw Held;

        const float GrabRadius = 0.15f;   // metres from the string's middle the drawing hand may grab it
        const float MaxBend = 12f;        // degrees each limb bends at full draw
        const float MinShot = 0.15f;      // draw (fraction of full) below which letting go shoots nothing
        const float MinSpeed = 0.35f;     // arrow speed at the smallest draw, as a share of DFU's arrow speed
        const float StringWidth = 0.005f;
        const float ArrowLength = 0.7f, ArrowWidth = 0.008f;   // the stand-in stick when the game's arrow model isn't found
        const uint ArrowModel = 99800;                         // Daggerfall's arrow, the one DFU shoots (DaggerfallMissile)

        Transform upper, lower, stringTop, stringBottom, arrow;
        bool arrowIsModel;
        Bounds arrowBounds;     // the arrow model's mesh bounds (its own axes, +Z towards the tip)
        Vector3 tipTop, tipBottom, restNock;
        float drawLength;
        DaggerfallUnityItem item;
        VRHand bowHand = VRHand.Left, drawHand = VRHand.Right;
        bool drawing, hasArrow;
        float draw;

        public void Configure(Transform upper, Transform lower, Vector3 tipTop, Vector3 tipBottom, Color stringColour, float drawLength)
        {
            this.upper = upper;
            this.lower = lower;
            this.tipTop = tipTop;
            this.tipBottom = tipBottom;
            this.drawLength = Mathf.Max(0.1f, drawLength);

            // The string at rest: the point on it nearest the grip is where it's grabbed and the arrow sits
            Vector3 line = tipTop - tipBottom;
            float t = line.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(-tipBottom, line) / line.sqrMagnitude) : 0.5f;
            restNock = tipBottom + line * t;

            stringTop = Stick("String top", stringColour);
            stringBottom = Stick("String bottom", stringColour);
            arrow = ArrowObject();
            arrow.gameObject.SetActive(false);
        }

        public void Setup(DaggerfallUnityItem item, VRHand hand)
        {
            this.item = item;
            bowHand = hand;
            drawHand = hand == VRHand.Left ? VRHand.Right : VRHand.Left;
            Held = this;
        }

        void OnDestroy()
        {
            if (Held == this)
                Held = null;
        }

        void OnDisable()
        {
            drawing = false;
        }

        // The game's arrow model, else a stick
        Transform ArrowObject()
        {
            try
            {
                GameObject model = GameObjectHelper.CreateDaggerfallMeshGameObject(ArrowModel, transform, ignoreCollider: true);
                MeshFilter filter = model != null ? model.GetComponent<MeshFilter>() : null;
                if (filter != null && filter.sharedMesh != null)
                {
                    model.name = "Arrow";
                    foreach (Collider c in model.GetComponentsInChildren<Collider>())
                        DestroyImmediate(c);
                    arrowBounds = filter.sharedMesh.bounds;
                    arrowIsModel = true;
                    return model.transform;
                }
                if (model != null)
                    Destroy(model);
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("No arrow model for the bow: " + e.Message);
            }
            return Stick("Arrow", new Color(0.45f, 0.33f, 0.2f));
        }

        // The drawn arrow: its back end on the string, pointing along the shot
        void PlaceArrow(Vector3 nock, Vector3 direction)
        {
            if (!arrowIsModel)
            {
                Place(arrow, nock, nock + direction * ArrowLength, ArrowWidth);
                return;
            }
            arrow.rotation = Quaternion.LookRotation(direction, transform.up);
            arrow.localScale = Vector3.one;
            Vector3 back = new Vector3(arrowBounds.center.x, arrowBounds.center.y, arrowBounds.min.z);
            arrow.position = nock - arrow.TransformVector(back);
        }

        // Where the drawn arrow's middle is: the shot starts there, so it leaves from where it lay
        Vector3 ArrowCentre(Vector3 nock, Vector3 direction)
        {
            float length = arrowIsModel ? arrowBounds.size.z : ArrowLength;
            return nock + direction * (length * 0.5f);
        }

        // A thin box: the string's halves and the stand-in arrow (no collider)
        Transform Stick(string name, Color colour)
        {
            GameObject stick = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stick.name = name;
            DestroyImmediate(stick.GetComponent<Collider>());
            stick.transform.SetParent(transform, false);
            Renderer renderer = stick.GetComponent<Renderer>();
            Shader shader = Shader.Find("Standard");
            if (shader != null)
            {
                Material material = new Material(shader) { color = colour };
                if (material.HasProperty("_Glossiness"))
                    material.SetFloat("_Glossiness", 0f);
                renderer.sharedMaterial = material;
            }
            return stick.transform;
        }

        void Place(Transform stick, Vector3 from, Vector3 to, float width)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            stick.position = (from + to) * 0.5f;
            if (length > 1e-5f)
                stick.rotation = Quaternion.LookRotation(along / length, transform.up);
            // Sticks are children of the bow; divide out its scale so the sizes are in metres
            Vector3 s = transform.lossyScale;
            stick.localScale = new Vector3(width / Mathf.Max(1e-5f, s.x), width / Mathf.Max(1e-5f, s.y), length / Mathf.Max(1e-5f, s.z));
        }

        Transform DrawHandTransform()
        {
            GameObject hand = drawHand == VRHand.Left ? Var.leftHand : Var.rightHand;
            return hand != null ? hand.transform : null;
        }

        static DaggerfallUnityItem NextArrow()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            return player != null ? player.Items.GetItem(ItemGroups.Weapons, (int)Weapons.Arrow, allowQuestItem: false, priorityToConjured: true) : null;
        }

        // After the hands have moved for this frame
        void LateUpdate()
        {
            if (upper == null)
                return;
            // Put away on the back: just a resting string (Setup is only called for a held bow)
            if (item == null)
            {
                Place(stringTop, transform.TransformPoint(tipTop), transform.TransformPoint(restNock), StringWidth);
                Place(stringBottom, transform.TransformPoint(tipBottom), transform.TransformPoint(restNock), StringWidth);
                return;
            }
            Transform hand = DrawHandTransform();
            Vector3 restNockWorld = transform.TransformPoint(restNock);

            if (!drawing)
            {
                if (hand != null && VRControls.TriggerDown(drawHand) && !QuickMenu.Hovering &&
                    (hand.position - restNockWorld).sqrMagnitude < GrabRadius * GrabRadius)
                {
                    drawing = true;
                    hasArrow = NextArrow() != null;
                    if (!hasArrow)
                        VRToast.Show("No arrows", 1.5f);
                    VRControls.Haptic(drawHand, 0.03f, 0.3f);
                }
            }
            else if (hand == null || !VRControls.TriggerHeld(drawHand))
            {
                if (draw >= MinShot && hasArrow)
                    Shoot();   // with last frame's draw and string position
                drawing = false;
            }

            // Where the string is pulled to: towards the hand, never forward of the bow, at most a full draw
            Vector3 nock = restNockWorld;
            draw = 0f;
            if (drawing)
            {
                Vector3 pull = hand.position - restNockWorld;
                Vector3 forward = transform.forward;
                float ahead = Vector3.Dot(pull, forward);
                if (ahead > 0f)
                    pull -= forward * ahead;
                pull = Vector3.ClampMagnitude(pull, drawLength);
                nock = restNockWorld + pull;
                draw = pull.magnitude / drawLength;
            }
            lastNock = nock;

            float bend = draw * MaxBend;
            Quaternion upperBend = Quaternion.Euler(-bend, 0f, 0f), lowerBend = Quaternion.Euler(bend, 0f, 0f);
            upper.localRotation = upperBend;
            lower.localRotation = lowerBend;
            Place(stringTop, transform.TransformPoint(upperBend * tipTop), nock, StringWidth);
            Place(stringBottom, transform.TransformPoint(lowerBend * tipBottom), nock, StringWidth);

            bool showArrow = drawing && hasArrow;
            arrow.gameObject.SetActive(showArrow);
            if (showArrow)
                PlaceArrow(nock, AimDirection(nock));
        }

        Vector3 lastNock;

        // From the string through the grip; straight ahead when the string is barely drawn
        Vector3 AimDirection(Vector3 nock)
        {
            Vector3 along = transform.position - nock;
            return along.sqrMagnitude > 0.0025f ? along.normalized : transform.forward;
        }

        void Shoot()
        {
            WeaponManager weaponManager = GameManager.Instance.WeaponManager;
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            DaggerfallUnityItem arrowItem = NextArrow();
            if (weaponManager == null || player == null || arrowItem == null)
                return;
            DaggerfallMissile missile = Instantiate(weaponManager.ArrowMissilePrefab);
            if (missile == null)
                return;

            bool summoned = arrowItem.IsSummoned;
            player.Items.RemoveOne(arrowItem);
            Vector3 direction = AimDirection(lastNock);
            missile.Caster = GameManager.Instance.PlayerEntityBehaviour;
            missile.TargetType = TargetTypes.SingleTargetAtRange;
            missile.ElementType = ElementTypes.None;
            missile.IsArrow = true;
            missile.IsArrowSummoned = summoned;
            // Starts where the drawn arrow lay (SpawnMissilePatch centres DFU's arrow model on the missile)
            missile.CustomAimPosition = ArrowCentre(lastNock, direction);
            missile.CustomAimDirection = direction;
            missile.MovementSpeed *= Mathf.Lerp(MinSpeed, 1f, draw);
            // DFU damages arrow hits with the bow it was shot from
            AccessTools.Field(typeof(WeaponManager), "lastBowUsed").SetValue(weaponManager, item);

            VRControls.Haptic(drawHand, 0.05f, 0.5f);
            VRControls.Haptic(bowHand, 0.08f, 0.6f);
        }
    }
}
