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
    // string through the arrow rest, faster the further the string was drawn.
    //
    // The string stays in the drawing hand, and the arrow points from it over the arrow rest. The bow turns
    // about its own grip, which stays in the bow hand's fist, to line up with the drawing hand.
    //
    // The arrow rest, the string's ends and the point of the drawing hand that holds the string can be moved
    // in the headset (WeaponFit's adjust mode) and are kept in WeaponFit.txt.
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
        Vector3 tipTop, tipBottom, restNock, rest;
        Vector3 builtTop, builtBottom;   // the string's ends from the picture
        // The arrow rest hasn't been moved by hand: it sits on top of the bow hand's fist (HandRest)
        bool restFromHand;
        // Where the arrow's back end sits on the string (the nocking point), when it's been moved up or down
        // the string; otherwise level with the rest
        Vector3 nockingPoint;
        bool nockingSet;
        // The arrow's turn about its own shaft (degrees), so its nock and fletching sit the right way on the string
        float arrowRoll;
        Vector2 arrowShaft;      // the arrow model's shaft line (x, y in its own axes)
        int template;
        float drawLength;
        DaggerfallUnityItem item;
        VRHand bowHand = VRHand.Left, drawHand = VRHand.Right;
        bool drawing, hasArrow;
        float draw;

        public VRHand BowHand { get { return bowHand; } }
        public VRHand DrawHand { get { return drawHand; } }

        public void Configure(int template, Transform upper, Transform lower, Vector3 tipTop, Vector3 tipBottom, Color stringColour, float drawLength)
        {
            this.template = template;
            this.upper = upper;
            this.lower = lower;
            builtTop = tipTop;
            builtBottom = tipBottom;
            this.drawLength = Mathf.Max(0.1f, drawLength);
            ApplyFit();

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
            ApplyFit();
        }

        // The adjusted arrow rest (default: on top of the bow hand, as the hand guides the arrow) and string
        // ends (default the picture's)
        public void ApplyFit()
        {
            bool right = bowHand == VRHand.Right;
            restFromHand = !WeaponFit.HasBowPoint(template, "rest");
            rest = restFromHand ? HandRest() : WeaponFit.BowPoint(template, "rest", Vector3.zero, right);
            nockingSet = WeaponFit.HasBowPoint(template, "nocking point");
            nockingPoint = WeaponFit.BowPoint(template, "nocking point", Vector3.zero, right);
            arrowRoll = WeaponFit.ArrowRoll(template, right);
            tipTop = WeaponFit.BowPoint(template, "top", builtTop, right);
            tipBottom = WeaponFit.BowPoint(template, "bottom", builtBottom, right);
            UpdateRestNock();
        }

        // The string's rest point, where it's grabbed and the arrow's back end sits: the nocking point if it's
        // been set, else the point on the string nearest the arrow rest (the arrow square to the string)
        void UpdateRestNock()
        {
            restNock = OnString(nockingSet ? nockingPoint : rest);
            Vector3 along = rest - restNock;
            arrowAxis = along.sqrMagnitude > 0.0004f ? along.normalized : Vector3.forward;
        }

        // The point on the resting string (between its ends) nearest a point, in the bow's frame
        Vector3 OnString(Vector3 p)
        {
            Vector3 line = tipTop - tipBottom;
            float t = line.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - tipBottom, line) / line.sqrMagnitude) : 0.5f;
            return tipBottom + line * t;
        }

        // The arrow's line in the bow's frame, from its back end on the string over the rest
        Vector3 arrowAxis = Vector3.forward;

        // The side of the bow the arrow goes on, in the bow's frame: away from the drawing hand (the left of
        // the bow for a bow in the left hand). Zero when unknown.
        Vector3 SideAxis()
        {
            Transform bowController = bowHand == VRHand.Left ? (Var.leftHand != null ? Var.leftHand.transform : null) : (Var.rightHand != null ? Var.rightHand.transform : null);
            Vector3 side = bowController != null
                ? transform.InverseTransformDirection(bowController.right * (bowHand == VRHand.Left ? -1f : 1f))
                : Vector3.zero;
            side.y = 0f;
            return side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.zero;
        }

        const float RestAbove = 0.006f;    // the arrow shaft's radius: it lies on the hand, not in it
        const float RestNear = 0.06f;      // the hand's points this close to the bow's grip are the fist around it
        const float RestSide = 0.008f;     // how far to the arrow's side of the bow's middle a point must be (past the riser)
        const float RestBeside = 0.012f;   // the arrow's distance from the bow's middle: the riser's half width and the shaft
        static readonly System.Collections.Generic.List<Vector3> handPoints = new System.Collections.Generic.List<Vector3>();

        // The top of the bow hand's fist around the grip, in the bow's frame (the bow's +Y is up): where the
        // arrow lies when you shoot off the hand. The grip itself without the hand model.
        Vector3 HandRest()
        {
            if (item == null || !HandSkeleton.TryGetGrabVertices(bowHand, handPoints))
                return Vector3.zero;
            // On the arrow's side of the bow, on top of the knuckles there
            Vector3 side = SideAxis();
            Vector3 best = Vector3.zero;
            float top = float.MinValue;
            foreach (Vector3 world in handPoints)
            {
                Vector3 p = transform.InverseTransformPoint(world);
                if (p.x * p.x + p.z * p.z > RestNear * RestNear || Mathf.Abs(p.y) > 0.15f || p.y <= top)
                    continue;
                if (side != Vector3.zero && Vector3.Dot(p, side) < RestSide)
                    continue;
                top = p.y;
                best = p;
            }
            if (top == float.MinValue)
                return Vector3.zero;
            // Just beside the riser on that side, at the knuckles' height, so the arrow runs nearly straight
            // from the string in the bow's middle
            if (side != Vector3.zero)
                best += side * (RestBeside - Vector3.Dot(best, side));
            return best + Vector3.up * (RestAbove / Mathf.Max(1e-5f, transform.lossyScale.y));
        }

        // The adjustable points in the bow's frame (WeaponFitAdjuster): "rest" (where the shaft touches the
        // bow), "nocking point" (where its back end sits on the string), "top" and "bottom" (the string's ends)
        public Vector3 GetPoint(string name)
        {
            return name == "rest" ? rest : name == "nocking point" ? restNock : name == "top" ? tipTop : tipBottom;
        }

        // The rest only slides up and down the bow (it stays beside the riser on top of the hand), and the
        // nocking point up and down the string
        public void SetPoint(string name, Vector3 local)
        {
            if (name == "rest")
                local = new Vector3(rest.x, local.y, rest.z);
            else if (name == "nocking point")
                local = OnString(local);
            WeaponFit.SetBowPoint(template, name, local, bowHand == VRHand.Right);
            ApplyFit();
        }

        public float ArrowRoll { get { return arrowRoll; } }

        public void SetArrowRoll(float degrees)
        {
            WeaponFit.SetArrowRoll(template, Mathf.Repeat(degrees + 180f, 360f) - 180f, bowHand == VRHand.Right);
            ApplyFit();
        }

        // The arrow, for WeaponFitAdjuster: it's shown on the string while adjusting
        public Transform Arrow { get { return arrow; } }
        public float ArrowLengthMetres { get { return arrowIsModel ? arrowBounds.size.z : ArrowLength; } }

        // The arrow as it lies now: its back end on the string and its tip
        public void GetArrowLine(out Vector3 back, out Vector3 tip)
        {
            Quaternion rotation;
            ArrowPoseAt(lastNock, out back, out rotation);
            tip = back + rotation * Vector3.forward * ArrowLengthMetres;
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
                    arrowShaft = ShaftLine(filter.sharedMesh, arrowBounds);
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

        // The arrow's tip (its frontmost points) marks the shaft's line; the bounds' middle is off it when
        // the fletching sticks out to one side
        static Vector2 ShaftLine(Mesh mesh, Bounds bounds)
        {
            try
            {
                Vector3[] vertices = mesh.vertices;
                float front = bounds.max.z - bounds.size.z * 0.02f;
                Vector2 sum = Vector2.zero;
                int count = 0;
                foreach (Vector3 v in vertices)
                    if (v.z >= front) { sum += new Vector2(v.x, v.y); count++; }
                if (count > 0)
                    return sum / count;
            }
            catch (System.Exception) { }
            return new Vector2(bounds.center.x, bounds.center.y);
        }

        Quaternion AimFrame(Vector3 nock)
        {
            return Quaternion.LookRotation(AimDirection(nock), transform.up);
        }

        // The arrow's back end and turn: its back on the string, lying over the arrow rest
        void ArrowPoseAt(Vector3 nock, out Vector3 back, out Quaternion rotation)
        {
            back = nock;
            rotation = AimFrame(back) * Quaternion.AngleAxis(arrowRoll, Vector3.forward);
        }

        // The drawn arrow: its back end on the string, pointing along the shot
        void PlaceArrow(Vector3 nock)
        {
            Vector3 back;
            Quaternion rotation;
            ArrowPoseAt(nock, out back, out rotation);
            if (!arrowIsModel)
            {
                Place(arrow, back, back + rotation * Vector3.forward * ArrowLength, ArrowWidth);
                return;
            }
            arrow.rotation = rotation;
            arrow.localScale = Vector3.one;
            Vector3 modelBack = new Vector3(arrowShaft.x, arrowShaft.y, arrowBounds.min.z);
            arrow.position = back - arrow.TransformVector(modelBack);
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

        // Where the drawing hand holds the string
        Vector3 DrawPoint(Transform hand)
        {
            return hand.TransformPoint(WeaponFit.NockPoint(drawHand));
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
            // The rest follows the hand until it's moved by hand (the hand's pose settles after the bow is built)
            if (restFromHand && !drawing)
            {
                rest = HandRest();
                UpdateRestNock();
            }
            Transform hand = DrawHandTransform();
            Vector3 restNockWorld = transform.TransformPoint(restNock);

            if (!drawing)
            {
                bool atString = hand != null && VRControls.TriggerDown(drawHand) && !WorldMenu.Hovering &&
                    Mathf.Min((DrawPoint(hand) - restNockWorld).sqrMagnitude, (hand.position - restNockWorld).sqrMagnitude) < GrabRadius * GrabRadius;
                if (atString && WeaponFit.Adjusting)
                {
                    // Adjusting: the trigger at the string sets where the hand holds it (the string, where it is now)
                    WeaponFit.SetNockPoint(drawHand, hand.InverseTransformPoint(restNockWorld));
                    VRToast.Show("String point set", 1.5f);
                    VRControls.Haptic(drawHand, 0.05f, 0.5f);
                }
                else if (atString)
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

            // Drawn, the bow turns in the bow hand to point from the drawing hand over the rest, so the drawing
            // hand aims (HeldFit puts it back in the hand each frame)
            if (drawing && hand != null)
            {
                PivotTowards(DrawPoint(hand));
                restNockWorld = transform.TransformPoint(restNock);
            }

            // Where the string is pulled to
            Vector3 nock = restNockWorld;
            draw = 0f;
            if (drawing)
            {
                // Towards the hand, never forward of the bow's arrow line, at most a full draw
                Vector3 pull = DrawPoint(hand) - restNockWorld;
                Vector3 forward = transform.TransformDirection(arrowAxis).normalized;
                float ahead = Vector3.Dot(pull, forward);
                if (ahead > 0f)
                    pull -= forward * ahead;
                pull = Vector3.ClampMagnitude(pull, drawLength);
                nock = restNockWorld + pull;
                draw = pull.magnitude / drawLength;
            }
            lastNock = nock;
            // The arrow as it's shown this frame (after the bow turned): the next frame's shot flies along it
            ArrowPoseAt(nock, out lastBack, out lastRotation);

            float bend = draw * MaxBend;
            Quaternion upperBend = Quaternion.Euler(-bend, 0f, 0f), lowerBend = Quaternion.Euler(bend, 0f, 0f);
            upper.localRotation = upperBend;
            lower.localRotation = lowerBend;
            Place(stringTop, transform.TransformPoint(upperBend * tipTop), nock, StringWidth);
            Place(stringBottom, transform.TransformPoint(lowerBend * tipBottom), nock, StringWidth);

            // While adjusting the fit, the arrow lies on the resting string so it can be moved
            bool showArrow = drawing ? hasArrow : WeaponFit.Adjusting;
            arrow.gameObject.SetActive(showArrow);
            if (showArrow)
                PlaceArrow(nock);
        }

        Vector3 lastNock, lastBack;
        Quaternion lastRotation = Quaternion.identity;

        const float PivotFull = 0.08f;   // metres of draw by which the bow fully follows the drawing hand

        // Turns the bow about its grip (its origin, where it sits in the bow hand's fist, so it never leaves the
        // hand) so its arrow line runs from the drawing hand over the rest. The bow hand's turn only cants it.
        void PivotTowards(Vector3 drawPoint)
        {
            // Eased in over the first few centimetres, so taking hold of the string doesn't jerk the bow
            float pulled = Vector3.Distance(drawPoint, transform.TransformPoint(restNock));
            float weight = Mathf.Clamp01(pulled / PivotFull);
            Vector3 up = transform.up;
            Quaternion start = transform.rotation;
            // Twice: turning about the grip moves the rest a little, which changes the line to it
            for (int i = 0; i < 2; i++)
            {
                Vector3 wanted = transform.TransformPoint(rest) - drawPoint;
                Vector3 current = transform.TransformDirection(arrowAxis);
                if (wanted.sqrMagnitude < 1e-6f || current.sqrMagnitude < 1e-8f)
                    break;
                if (Mathf.Abs(Vector3.Dot(wanted.normalized, up)) > 0.98f || Mathf.Abs(Vector3.Dot(current.normalized, up)) > 0.98f)
                    break;
                Quaternion turn = Quaternion.LookRotation(wanted, up) * Quaternion.Inverse(Quaternion.LookRotation(current, up));
                transform.rotation = turn * transform.rotation;
            }
            transform.rotation = Quaternion.Slerp(start, transform.rotation, weight);
        }

        // From the arrow's back end on the string over the rest
        Vector3 AimDirection(Vector3 back)
        {
            Vector3 stringLine = transform.TransformPoint(rest) - back;
            return stringLine.sqrMagnitude > 0.0025f ? stringLine.normalized : transform.TransformDirection(arrowAxis).normalized;
        }

        // Whether this hand is drawing the string (it makes a fist, HandSkeleton)
        public bool DrawingWith(VRHand hand) { return drawing && hand == drawHand && isActiveAndEnabled; }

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
            // Along the arrow as it was last shown, from its middle (this runs before this frame's turn of the
            // bow, so the bow's pose now isn't the one the arrow was drawn with)
            Vector3 back = lastBack;
            Vector3 direction = lastRotation * Vector3.forward;
            missile.Caster = GameManager.Instance.PlayerEntityBehaviour;
            missile.TargetType = TargetTypes.SingleTargetAtRange;
            missile.ElementType = ElementTypes.None;
            missile.IsArrow = true;
            missile.IsArrowSummoned = summoned;
            // Starts where the drawn arrow lay (SpawnMissilePatch centres DFU's arrow model on the missile)
            missile.CustomAimPosition = back + direction * (ArrowLengthMetres * 0.5f);
            missile.CustomAimDirection = direction;
            missile.MovementSpeed *= Mathf.Lerp(MinSpeed, 1f, draw);
            // DFU damages arrow hits with the bow it was shot from
            AccessTools.Field(typeof(WeaponManager), "lastBowUsed").SetValue(weaponManager, item);

            VRControls.Haptic(drawHand, 0.05f, 0.5f);
            VRControls.Haptic(bowHand, 0.08f, 0.6f);
        }
    }
}
