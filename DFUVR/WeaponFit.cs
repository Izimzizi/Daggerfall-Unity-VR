using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using DaggerfallWorkshop.Game.Items;
using UnityEngine;

namespace DFUVR
{
    // How held pixel-art weapons sit in the hands, and where a bow's arrow rests and its string runs.
    //
    // - Grips: a held weapon follows the drawn hand (HandSkeleton's placed frame), so its grip sits in the
    //   hand's grab pose whatever the controller. Without the hand model or SteamVR's wrist it follows the
    //   controller instead. Every weapon type (Dagger, Longsword, Long_Bow...) has its own offset in each of
    //   the two frames, so adjusting one never moves the others.
    //   Shields too (by their Armor name), held on the off hand's forearm.
    // - Bows, per type: the arrow rest (the arrow always lies from the string over it, and flies that way;
    //   until it's moved it sits on top of the bow hand) and the string's two ends. Shared by all bows: the
    //   point of the drawing hand that holds the string.
    //
    // Everything is set in the headset with the VR settings window (Adjust Weapon Fit: grip a weapon or a
    // marker with the other hand and move it; Quick Menu saves, B (Inventory) throws the changes away) and
    // kept in BepInEx/plugins/WeaponFit.txt. The mod's own defaults are WeaponFit.default.txt (same format),
    // used for anything WeaponFit.txt doesn't set; Reset Fit goes back to them. Offsets are in
    // the right hand's convention and mirrored for the left; bow points are for a bow in the left hand and
    // mirrored for one in the right.
    public static class WeaponFit
    {
        static string FilePath { get { return Path.Combine(Paths.PluginPath, "WeaponFit.txt"); } }

        static bool loaded;
        static readonly Dictionary<string, Vector3> vectors = new Dictionary<string, Vector3>();
        static readonly Dictionary<string, Quaternion> rotations = new Dictionary<string, Quaternion>();
        static readonly Dictionary<string, float> numbers = new Dictionary<string, float>();
        // The mod's defaults (WeaponFit.default.txt)
        static readonly Dictionary<string, Vector3> defaultVectors = new Dictionary<string, Vector3>();
        static readonly Dictionary<string, Quaternion> defaultRotations = new Dictionary<string, Quaternion>();
        static readonly Dictionary<string, float> defaultNumbers = new Dictionary<string, float>();
        // The player's values when adjusting started, put back if it's cancelled
        static Dictionary<string, Vector3> undoVectors;
        static Dictionary<string, Quaternion> undoRotations;
        static Dictionary<string, float> undoNumbers;
        static bool cancelHeld;

        static string DefaultsPath { get { return Path.Combine(Paths.PluginPath, "WeaponFit.default.txt"); } }

        static bool TryVector(string key, out Vector3 v) { return vectors.TryGetValue(key, out v) || defaultVectors.TryGetValue(key, out v); }
        static bool TryRotation(string key, out Quaternion q) { return rotations.TryGetValue(key, out q) || defaultRotations.TryGetValue(key, out q); }
        static bool TryNumber(string key, out float n) { return numbers.TryGetValue(key, out n) || defaultNumbers.TryGetValue(key, out n); }
        static bool HasVector(string key) { return vectors.ContainsKey(key) || defaultVectors.ContainsKey(key); }

        // In-headset adjusting (WeaponFitAdjuster): grip doesn't sheathe, use body slots, activate or climb
        public static bool Adjusting { get { return WeaponFitAdjuster.Instance != null; } }

        // The VR settings window closes while adjusting; Quick Menu ends adjusting and opens it again (WorldMenuDriver)
        public static void StartAdjust()
        {
            if (WeaponFitAdjuster.Instance != null)
                return;
            Load();
            undoVectors = new Dictionary<string, Vector3>(vectors);
            undoRotations = new Dictionary<string, Quaternion>(rotations);
            undoNumbers = new Dictionary<string, float>(numbers);
            new GameObject("WeaponFitAdjuster").AddComponent<WeaponFitAdjuster>();
            VRToast.Show("Grip a weapon, the arrow (twist to turn it) or a marker with the other hand and move it.\nTrigger with your fist on the string sets where you hold it.\nQuick Menu: save. B (Inventory): cancel.", 6f);
        }

        // Done: keeps and writes the changes
        public static void StopAdjust()
        {
            if (WeaponFitAdjuster.Instance == null)
                return;
            UnityEngine.Object.Destroy(WeaponFitAdjuster.Instance.gameObject);
            Save();
            undoVectors = null; undoRotations = null; undoNumbers = null;
            VRToast.Show("Fit saved", 1.5f);
        }

        // Cancelled: everything goes back to how it was when adjusting started (nothing is written)
        public static void CancelAdjust()
        {
            if (WeaponFitAdjuster.Instance == null)
                return;
            UnityEngine.Object.Destroy(WeaponFitAdjuster.Instance.gameObject);
            if (undoVectors != null)
            {
                Restore(vectors, undoVectors);
                Restore(rotations, undoRotations);
                Restore(numbers, undoNumbers);
            }
            undoVectors = null; undoRotations = null; undoNumbers = null;
            foreach (GameObject held in new[] { Var.weaponObject, Var.offHandWeaponObject })
            {
                HeldFit fit = held != null ? held.GetComponent<HeldFit>() : null;
                if (fit != null) fit.Apply();
            }
            if (BowDraw.Held != null)
                BowDraw.Held.ApplyFit();
            cancelHeld = true;
            VRToast.Show("Changes discarded", 1.5f);
        }

        static void Restore<T>(Dictionary<string, T> target, Dictionary<string, T> from)
        {
            target.Clear();
            foreach (var pair in from) target[pair.Key] = pair.Value;
        }

        // The Inventory button (B) cancels adjusting, so it doesn't open the inventory then, nor until it's let go
        public static bool BlocksInventory
        {
            get
            {
                if (cancelHeld && !VRControls.Get(VRAction.Inventory))
                    cancelHeld = false;
                return Adjusting || cancelHeld;
            }
        }

        // Back to the mod's defaults (WeaponFit.default.txt, else built in) for the weapons in the hands (and
        // the string hand's point when a bow is held)
        public static void Reset()
        {
            Load();
            var names = new List<string>();
            foreach (GameObject held in new[] { Var.weaponObject, Var.offHandWeaponObject })
            {
                HeldFit fit = held != null ? held.GetComponent<HeldFit>() : null;
                if (fit != null) names.Add(WeaponName(fit.template));
            }
            if (names.Count == 0)
            {
                VRToast.Show("Hold the weapon to reset", 1.5f);
                return;
            }
            bool bow = BowDraw.Held != null;
            Predicate<string> matches = key =>
            {
                foreach (string word in key.Split(' '))
                    if (names.Contains(word) || (bow && word == "string")) return true;
                return false;
            };
            foreach (string key in new List<string>(vectors.Keys))
                if (matches(key)) vectors.Remove(key);
            foreach (string key in new List<string>(rotations.Keys))
                if (matches(key)) rotations.Remove(key);
            foreach (string key in new List<string>(numbers.Keys))
                if (matches(key)) numbers.Remove(key);
            Save();
            if (BowDraw.Held != null)
                BowDraw.Held.ApplyFit();
            VRToast.Show("Reset " + string.Join(", ", names.ToArray()) + " to the defaults", 1.5f);
        }

        // Weapons and shields by their art name (Longsword, Kite_Shield)
        public static string WeaponName(int template)
        {
            return SpriteArt.ArtName(template);
        }

        public static Vector3 Mirror(Vector3 p) { return new Vector3(-p.x, p.y, p.z); }
        public static Quaternion Mirror(Quaternion q) { return new Quaternion(q.x, -q.y, -q.z, q.w); }

        // The frame offsets are in, relative to the hand's controller (the tracked transform weapons hang
        // from): the drawn hand's, else the controller's own
        static bool Frame(VRHand hand, out Vector3 position, out Quaternion rotation)
        {
            if (HandSkeleton.TryGetHandFrame(hand, out position, out rotation))
                return true;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        // Where a held weapon's grip goes, relative to its hand's controller. fallback: its place on the
        // controller until it's adjusted (right hand; mirrored for the left)
        public static void GetPose(VRHand hand, int template, Vector3 fallback, out Vector3 position, out Quaternion rotation)
        {
            Load();
            Vector3 fp;
            Quaternion fr;
            bool onHand = Frame(hand, out fp, out fr);
            string key = (onHand ? "hand " : "controller ") + WeaponName(template);
            Vector3 op;
            Quaternion or;
            if (!TryVector(key + " position", out op) || !TryRotation(key + " rotation", out or))
            {
                op = fallback;
                or = Quaternion.identity;
                if (onHand)
                {
                    // Not set yet: start where the controller placement puts it, so turning alignment on
                    // changes nothing until it's adjusted
                    Vector3 cp;
                    Quaternion cr;
                    if (!TryVector("controller " + WeaponName(template) + " position", out cp) ||
                        !TryRotation("controller " + WeaponName(template) + " rotation", out cr))
                    {
                        cp = fallback;
                        cr = Quaternion.identity;
                    }
                    if (hand == VRHand.Left) { cp = Mirror(cp); cr = Mirror(cr); }
                    ToOffset(hand, fp, fr, cp, cr, out op, out or);
                    vectors[key + " position"] = op;
                    rotations[key + " rotation"] = or;
                }
            }
            if (hand == VRHand.Left) { op = Mirror(op); or = Mirror(or); }
            position = fp + fr * op;
            rotation = fr * or;
        }

        // Stores a held weapon's grip pose (relative to its hand's controller) as its type's offset
        public static void SetPose(VRHand hand, int template, Vector3 position, Quaternion rotation)
        {
            Load();
            Vector3 fp;
            Quaternion fr;
            bool onHand = Frame(hand, out fp, out fr);
            string key = (onHand ? "hand " : "controller ") + WeaponName(template);
            Vector3 op;
            Quaternion or;
            ToOffset(hand, fp, fr, position, rotation, out op, out or);
            vectors[key + " position"] = op;
            rotations[key + " rotation"] = or;
        }

        static void ToOffset(VRHand hand, Vector3 fp, Quaternion fr, Vector3 position, Quaternion rotation, out Vector3 op, out Quaternion or)
        {
            Quaternion inverse = Quaternion.Inverse(fr);
            op = inverse * (position - fp);
            or = Normalised(inverse * rotation);
            if (hand == VRHand.Left) { op = Mirror(op); or = Mirror(or); }
        }

        // The point of the drawing hand that holds a bow's string, relative to its controller
        public static Vector3 NockPoint(VRHand hand)
        {
            Load();
            Vector3 fp;
            Quaternion fr;
            bool onHand = Frame(hand, out fp, out fr);
            string key = onHand ? "hand string point" : "controller string point";
            Vector3 offset;
            if (!TryVector(key, out offset))
            {
                // Not set: inside the fist the hand makes while drawing, else the controller's own point
                Vector3 fist;
                if (onHand && HandSkeleton.TryGetPoseCentre(hand, "fist", out fist))
                    return fist;
                Vector3 controllerPoint;
                if (!TryVector("controller string point", out controllerPoint))
                    controllerPoint = Vector3.zero;
                return hand == VRHand.Left ? Mirror(controllerPoint) : controllerPoint;
            }
            if (hand == VRHand.Left) offset = Mirror(offset);
            return fp + fr * offset;
        }

        public static void SetNockPoint(VRHand hand, Vector3 point)
        {
            Load();
            Vector3 fp;
            Quaternion fr;
            bool onHand = Frame(hand, out fp, out fr);
            Vector3 offset = Quaternion.Inverse(fr) * (point - fp);
            if (hand == VRHand.Left) offset = Mirror(offset);
            vectors[onHand ? "hand string point" : "controller string point"] = offset;
        }

        // A bow's point (rest, top, bottom) in its own frame, or the fallback when it hasn't been adjusted
        public static Vector3 BowPoint(int template, string name, Vector3 fallback, bool inRightHand)
        {
            Load();
            Vector3 p;
            if (!TryVector(BowKey(template, name), out p))
                return fallback;
            return inRightHand ? Mirror(p) : p;
        }

        public static void SetBowPoint(int template, string name, Vector3 point, bool inRightHand)
        {
            Load();
            vectors[BowKey(template, name)] = inRightHand ? Mirror(point) : point;
        }

        // A bow's arrow turn about its shaft in degrees (mirrored for a bow in the right hand)
        public static float ArrowRoll(int template, bool inRightHand)
        {
            Load();
            float roll;
            if (!TryNumber(BowKey(template, "arrow roll"), out roll))
                return 0f;
            return inRightHand ? -roll : roll;
        }

        public static void SetArrowRoll(int template, float degrees, bool inRightHand)
        {
            Load();
            numbers[BowKey(template, "arrow roll")] = inRightHand ? -degrees : degrees;
        }

        public static bool HasBowPoint(int template, string name)
        {
            Load();
            return HasVector(BowKey(template, name));
        }

        static string BowKey(int template, string name)
        {
            return WeaponName(template) + " " + name;
        }

        static Quaternion Normalised(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }

        // Lines of "key = numbers" (an "align" line from older versions is ignored)
        static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            ReadFile(DefaultsPath, defaultVectors, defaultRotations, defaultNumbers);
            ReadFile(FilePath, vectors, rotations, numbers);
            MigrateSharedGrips();
        }

        static void ReadFile(string path, Dictionary<string, Vector3> vectors, Dictionary<string, Quaternion> rotations, Dictionary<string, float> numbers)
        {
            try
            {
                if (!File.Exists(path))
                    return;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.StartsWith("#") || eq < 0)
                        continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key == "bow aim")   // older versions: the arrow always points from the string over the rest now
                        continue;
                    string[] parts = value.Split(',');
                    float[] n = new float[parts.Length];
                    bool ok = true;
                    for (int i = 0; i < parts.Length && ok; i++)
                        ok = float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]);
                    if (!ok)
                        continue;
                    if (n.Length == 1)
                        numbers[key] = n[0];
                    else if (n.Length == 3)
                        vectors[key] = new Vector3(n[0], n[1], n[2]);
                    else if (n.Length == 4)
                        rotations[key] = Normalised(new Quaternion(n[0], n[1], n[2], n[3]));
                }
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Couldn't read " + path + ": " + e.Message);
            }
        }

        // Older files had one grip for all melee weapons and one for all bows: give each type its own copy.
        // They also had an arrow pose, which the arrow rest does now.
        static void MigrateSharedGrips()
        {
            bool changed = false;
            foreach (string key in new List<string>(vectors.Keys))
                if (key.EndsWith(" arrow position") || key.EndsWith(" nock")) { vectors.Remove(key); changed = true; }
            foreach (string key in new List<string>(rotations.Keys))
                if (key.EndsWith(" arrow rotation")) { rotations.Remove(key); changed = true; }
            foreach (string frame in new[] { "hand", "controller" })
                foreach (string kind in new[] { "melee", "bow" })
                {
                    Vector3 position;
                    Quaternion rotation;
                    string old = frame + " " + kind;
                    if (!vectors.TryGetValue(old + " position", out position) || !rotations.TryGetValue(old + " rotation", out rotation))
                        continue;
                    foreach (Weapons weapon in DebugWeapons.All)
                    {
                        bool isBow = weapon == Weapons.Short_Bow || weapon == Weapons.Long_Bow;
                        if (isBow != (kind == "bow")) continue;
                        string key = frame + " " + weapon;
                        if (!vectors.ContainsKey(key + " position"))
                        {
                            vectors[key + " position"] = position;
                            rotations[key + " rotation"] = rotation;
                        }
                    }
                    vectors.Remove(old + " position");
                    rotations.Remove(old + " rotation");
                    changed = true;
                }
            if (changed)
                Save();
        }

        public static void Save()
        {
            Load();
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# DFUVR weapon fit, set in the headset (VR settings window > Adjust Weapon Fit).");
                sb.AppendLine("# <hand|controller> <Weapon> position/rotation: that weapon type's grip offset on the drawn hand, or on the controller when");
                sb.AppendLine("#   there's no hand model; right hand (mirrored for the left).");
                sb.AppendLine("# <hand|controller> string point: where the drawing hand holds the bow string (all bows).");
                sb.AppendLine("# <Bow> rest/nocking point/top/bottom: where the arrow touches the bow, where its back end sits on the string,");
                sb.AppendLine("#   and the string's ends, in the bow's frame, for a bow in the left hand.");
                sb.AppendLine("# <Bow> arrow roll: the arrow's turn about its shaft in degrees, for a bow in the left hand.");
                sb.AppendLine("# Metres. Delete a line (or press Reset Fit) to get its default back (WeaponFit.default.txt, else built in).");
                foreach (var pair in numbers)
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} = {1:0.##}", pair.Key, pair.Value));
                foreach (var pair in vectors)
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} = {1:0.#####}, {2:0.#####}, {3:0.#####}", pair.Key, pair.Value.x, pair.Value.y, pair.Value.z));
                foreach (var pair in rotations)
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} = {1:0.######}, {2:0.######}, {3:0.######}, {4:0.######}", pair.Key, pair.Value.x, pair.Value.y, pair.Value.z, pair.Value.w));
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Couldn't write " + FilePath + ": " + e.Message);
            }
        }
    }

    // On a held pixel weapon: keeps its grip where WeaponFit puts it in the hand (before BowDraw and the
    // flail chain read it in LateUpdate)
    public class HeldFit : MonoBehaviour
    {
        public VRHand hand;
        public int template;   // the weapon or shield type, whose own offset is used
        public Vector3 fallback;   // where it sits on the controller until adjusted (right hand)

        void Update()
        {
            Apply();
        }

        public void Apply()
        {
            Vector3 position;
            Quaternion rotation;
            WeaponFit.GetPose(hand, template, fallback, out position, out rotation);
            transform.localPosition = position;
            transform.localRotation = rotation;
        }
    }

    // Adjust mode: markers show the held weapons' grips, a held bow's arrow rest (green, slides up and down
    // the bow), nocking point (orange, slides up and down the string), string ends (yellow) and the drawing
    // hand's string point (cyan, shown only: the trigger with the fist on the string sets it); the arrow lies
    // on the string, over the rest, the way it will point when drawn. Gripping a marker with the hand that
    // doesn't own it drags it; gripping the arrow's shaft moves the nocking point and twisting turns the arrow; gripping a weapon or shield held in
    // the other hand moves it in that hand (that type only). Nothing is written until adjusting ends with Quick Menu (B cancels).
    public class WeaponFitAdjuster : MonoBehaviour
    {
        public static WeaponFitAdjuster Instance { get; private set; }

        const float MarkerReach = 0.05f;   // metres from the controller a marker can be gripped
        const float WeaponReach = 0.03f;   // slack around a weapon's bounds for gripping it
        const float ArrowReach = 0.04f;    // metres from the arrow's shaft it can be gripped
        const float MarkerSize = 0.015f;

        class Handle
        {
            public string key;
            public VRHand owner;
            public Color colour;
            public Func<Vector3> world;
            public Action<Vector3> moveTo;
        }

        class Drag
        {
            public Handle handle;
            public Vector3 handPoint;          // the marker, in the dragging hand's space
            public HeldFit weapon;
            public Vector3 weaponPosition;     // the weapon, in the dragging hand's space
            public Quaternion weaponRotation;
            public bool twist;                 // the arrow: twisting the hand turns it about its shaft
            public Quaternion startHand;
            public float startRoll;
        }

        readonly Drag[] drags = new Drag[2];
        readonly List<Handle> handles = new List<Handle>();
        readonly List<Transform> markers = new List<Transform>();
        Material markerMaterial;

        void Awake()
        {
            Instance = this;
            Shader shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            markerMaterial = new Material(shader);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            foreach (Transform marker in markers)
                if (marker != null) Destroy(marker.gameObject);
            if (markerMaterial != null) Destroy(markerMaterial);
        }

        static Transform HandTransform(VRHand hand)
        {
            GameObject go = hand == VRHand.Left ? Var.leftHand : Var.rightHand;
            return go != null ? go.transform : null;
        }

        static HeldFit[] HeldFits()
        {
            var fits = new List<HeldFit>();
            foreach (GameObject held in new[] { Var.weaponObject, Var.offHandWeaponObject })
            {
                HeldFit fit = held != null && held.activeInHierarchy ? held.GetComponent<HeldFit>() : null;
                if (fit != null) fits.Add(fit);
            }
            return fits.ToArray();
        }

        void CollectHandles(HeldFit[] fits)
        {
            handles.Clear();
            foreach (HeldFit fit in fits)
            {
                Transform t = fit.transform;
                handles.Add(new Handle { key = "grip " + fit.hand, owner = fit.hand, colour = Color.white, world = () => t.position, moveTo = null });
            }
            BowDraw bow = BowDraw.Held;
            if (bow == null || !bow.isActiveAndEnabled)
                return;
            Transform bt = bow.transform;
            foreach (string name in new[] { "rest", "nocking point", "top", "bottom" })
            {
                string n = name;
                handles.Add(new Handle
                {
                    key = n,
                    owner = bow.BowHand,
                    colour = n == "rest" ? Color.green : n == "nocking point" ? new Color(1f, 0.5f, 0f) : Color.yellow,
                    world = () => bt.TransformPoint(bow.GetPoint(n)),
                    moveTo = w => bow.SetPoint(n, bt.InverseTransformPoint(w)),
                });
            }
            // Where the drawing hand holds the string: shown only, set with the trigger at the string (BowDraw)
            VRHand drawHand = bow.DrawHand;
            Transform dt = HandTransform(drawHand);
            if (dt != null)
                handles.Add(new Handle
                {
                    key = "string point",
                    owner = drawHand,
                    colour = Color.cyan,
                    world = () => dt.TransformPoint(WeaponFit.NockPoint(drawHand)),
                    moveTo = null,
                });
        }

        void Update()
        {
            HeldFit[] fits = HeldFits();
            CollectHandles(fits);

            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                Transform ht = HandTransform(hand);
                if (ht == null) { drags[h] = null; continue; }
                Drag drag = drags[h];
                if (drag != null)
                {
                    if (!VRControls.Grip(hand) || (drag.weapon == null && drag.handle == null))
                    {
                        drags[h] = null;
                        VRControls.Haptic(hand, 0.03f, 0.3f);
                        continue;
                    }
                    if (drag.weapon != null)
                    {
                        Transform holder = drag.weapon.transform.parent;
                        if (holder == null) { drags[h] = null; continue; }
                        Vector3 position = holder.InverseTransformPoint(ht.TransformPoint(drag.weaponPosition));
                        Quaternion rotation = Quaternion.Inverse(holder.rotation) * ht.rotation * drag.weaponRotation;
                        WeaponFit.SetPose(drag.weapon.hand, drag.weapon.template, position, rotation);
                        drag.weapon.Apply();
                    }
                    else
                    {
                        drag.handle.moveTo(ht.TransformPoint(drag.handPoint));
                        BowDraw twisted = BowDraw.Held;
                        if (drag.twist && twisted != null)
                        {
                            Vector3 back, tip;
                            twisted.GetArrowLine(out back, out tip);
                            float turn = TwistAbout(ht.rotation * Quaternion.Inverse(drag.startHand), tip - back);
                            twisted.SetArrowRoll(drag.startRoll + turn);
                        }
                    }
                    continue;
                }
                if (!VRControls.GripDown(hand))
                    continue;

                // The nearest movable marker of the other hand's, else a weapon in the other hand
                Handle best = null;
                float bestDistance = MarkerReach;
                foreach (Handle handle in handles)
                {
                    if (handle.owner == hand || handle.moveTo == null) continue;
                    float d = Vector3.Distance(handle.world(), ht.position);
                    if (d < bestDistance) { bestDistance = d; best = handle; }
                }
                if (best != null)
                {
                    drags[h] = new Drag { handle = best, handPoint = ht.InverseTransformPoint(best.world()) };
                    VRControls.Haptic(hand, 0.03f, 0.5f);
                    continue;
                }
                // The arrow: gripping its shaft moves its back end up or down the string (like the orange marker),
                // and twisting the hand turns it about its shaft
                BowDraw bow = BowDraw.Held;
                Handle restHandle = handles.Find(x => x.key == "nocking point");
                if (bow != null && restHandle != null && bow.BowHand != hand && bow.Arrow != null && bow.Arrow.gameObject.activeInHierarchy)
                {
                    Vector3 back, tip;
                    bow.GetArrowLine(out back, out tip);
                    if (DistanceToSegment(ht.position, back, tip) < ArrowReach)
                    {
                        drags[h] = new Drag
                        {
                            handle = restHandle,
                            handPoint = ht.InverseTransformPoint(restHandle.world()),
                            twist = true,
                            startHand = ht.rotation,
                            startRoll = bow.ArrowRoll,
                        };
                        VRControls.Haptic(hand, 0.03f, 0.5f);
                        continue;
                    }
                }
                foreach (HeldFit fit in fits)
                {
                    if (fit.hand == hand || !Near(fit, ht.position)) continue;
                    drags[h] = new Drag
                    {
                        weapon = fit,
                        weaponPosition = ht.InverseTransformPoint(fit.transform.position),
                        weaponRotation = Quaternion.Inverse(ht.rotation) * fit.transform.rotation,
                    };
                    VRControls.Haptic(hand, 0.03f, 0.5f);
                    break;
                }
            }
        }

        // How far a turn twists about an axis, in degrees
        static float TwistAbout(Quaternion turn, Vector3 axis)
        {
            if (axis.sqrMagnitude < 1e-8f) return 0f;
            axis.Normalize();
            Vector3 across = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 turned = Vector3.ProjectOnPlane(turn * across, axis);
            return turned.sqrMagnitude > 1e-8f ? Vector3.SignedAngle(across, turned, axis) : 0f;
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        // Within the weapon's pieces (not the arrow lying on a bow)
        static bool Near(HeldFit fit, Vector3 point)
        {
            BowDraw bow = fit.GetComponent<BowDraw>();
            Transform arrow = bow != null ? bow.Arrow : null;
            foreach (Renderer renderer in fit.GetComponentsInChildren<Renderer>())
            {
                if (arrow != null && renderer.transform.IsChildOf(arrow)) continue;
                Bounds bounds = renderer.bounds;
                bounds.Expand(WeaponReach * 2f);
                if (bounds.Contains(point)) return true;
            }
            return false;
        }

        bool Dragging(int hand, Handle handle)
        {
            return drags[hand] != null && drags[hand].handle != null && drags[hand].handle.key == handle.key;
        }

        // After BowDraw has placed the string this frame
        void LateUpdate()
        {
            while (markers.Count < handles.Count)
            {
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "FitMarker";
                DestroyImmediate(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
                marker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marker.transform.SetParent(transform, false);
                markers.Add(marker.transform);
            }
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < markers.Count; i++)
            {
                bool shown = i < handles.Count;
                markers[i].gameObject.SetActive(shown);
                if (!shown) continue;
                Handle handle = handles[i];
                bool dragged = Dragging(0, handle) || Dragging(1, handle);
                markers[i].position = handle.world();
                markers[i].localScale = Vector3.one * (dragged ? MarkerSize * 1.6f : MarkerSize);
                block.SetColor("_Color", handle.colour);
                markers[i].GetComponent<Renderer>().SetPropertyBlock(block);
            }
        }
    }
}
