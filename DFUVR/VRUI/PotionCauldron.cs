using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // DFU's potion maker as a cauldron (one of its looks, Panel3D.PotionMakerLook, a temporary Debug switch, and the default):
    // an iron pot of brew floating before the player over a small fire (PotionCauldron.Pot.cs), carried by its rings; what
    // they have of each ingredient on two shelves bent round behind it (PotionCauldron.Shelves.cs), swiped along with an open
    // hand when there's more than fits, and beside them the book of their recipes (PotionCauldron.Book.cs); at the right what's
    // in the pot, in chalk on a framed slate hung from the shelves' post (PotionCauldron.Pages.cs). There are no buttons:
    // everything is handled itself. An ingredient is taken by closing a hand on it (any part of it, the fingertips first) and
    // dropped or thrown into the pot, out of which it can be fished again; poked, or with the laser, it goes in or out by
    // itself (PotionCauldron.Things.cs). The ladle stirred round a few times
    // mixes it: a bottle comes up out of the brew, or a puff of grey smoke. DFU's window goes on underneath, not drawn
    // (HidesWindow), and does all of the real work (PotionState).
    //
    // Placed as the window opens, from where the eyes are then: `room` has them at its origin, z ahead, and comes along when
    // the pot is carried. It scales with the rig, being under VRParent.
    partial class PotionCauldron : FloatingStones
    {
        static PotionCauldron instance;

        const float RiseTime = 0.75f, SinkTime = 0.3f;
        // The rim's middle before the eyes
        static readonly Vector3 PotAt = new Vector3(0f, -0.36f, 0.47f);

        // ---- The window ----

        static bool failed;
        internal static void Retry() { failed = false; }

        internal static bool Available
        {
            get
            {
                return !failed && Panel3D.On && Var.isCalibrated && Var.VRCamera != null && Var.VRParent != null
                    && VRShaders.ConsoleStone != null && VRShaders.HologramBeam != null && VRShaders.Chalk != null;
            }
        }

        // The potion maker that's open and shown as the cauldron, on top or under a dialog of its own; null: none
        static DaggerfallPotionMakerWindow Open
        {
            get
            {
                if (Panel3D.PotionMakerLook != Panel3D.PotionMakerCauldron || !Available) return null;
                DaggerfallUI ui = VRUIInput.TrackedUI;
                if (ui == null || ui.UserInterfaceManager == null) return null;
                object window = ui.UserInterfaceManager.TopWindow;
                for (int i = 0; i < 8 && window != null; i++)
                {
                    if (window is DaggerfallPotionMakerWindow) return ((DaggerfallPotionMakerWindow)window).IsSetup ? (DaggerfallPotionMakerWindow)window : null;
                    DaggerfallPopupWindow popup = window as DaggerfallPopupWindow;
                    window = popup != null ? popup.PreviousWindow : null;
                }
                return null;
            }
        }

        // It's there in place of the game's panel: its window is on top
        internal static bool ReplacesPanel
        {
            get
            {
                DaggerfallPotionMakerWindow open = Open;
                return open != null && ReferenceEquals(VRUIInput.TrackedUI.UserInterfaceManager.TopWindow, open);
            }
        }

        // DFU doesn't draw this window: a dialog over it stands alone on the panel
        internal static bool HidesWindow(UserInterfaceWindow w) { return w is DaggerfallPotionMakerWindow && ReferenceEquals(w, Open); }

        // Once a frame (PanelStandIn)
        internal static void Ensure()
        {
            if (instance != null || Open == null) return;
            GameObject go = new GameObject("Potion Cauldron");
            go.transform.SetParent(Var.VRParent.transform, false);
            instance = go.AddComponent<PotionCauldron>();
        }

        // Back in front of the player
        internal static void Recenter()
        {
            if (instance != null && instance.shown) instance.Place();
        }

        // Something went wrong: the tablet for the rest of this session
        void Fail(string where, System.Exception e)
        {
            failed = true;
            Plugin.LoggerInstance.LogError("Cauldron, " + where + ": " + (e.InnerException ?? e));
            try { state.ShowLists(); }
            catch (System.Exception) { }
            Destroy(gameObject);
        }

        // ---- What it's made of ----

        readonly PotionState state = new PotionState();
        // The eyes, and what floats before them; the pot's own place under the same parent
        Transform room, pot;
        Material iron, wood, brass;
        bool shown;
        float grown, clock;

        void Awake()
        {
            try
            {
                UICamera.AddUI(gameObject);
                MakeMaterials();
                wood = NewMaterial("Wood", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
                wood.mainTexture = Keep(CauldronModel.Wood());
                brass = NewMaterial("Brass", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
                brass.mainTexture = stoneMaterial.mainTexture;
                brass.color = Brass;
                room = Child("Room", transform);
                pot = Child("Pot", transform);
                MakePot();
                MakeShelves();
                MakeSlate();
                MakeBook();
                MakeBottle();
                MakeName();
                Show(false);
            }
            catch (System.Exception e) { Fail("making it", e); }
        }

        void OnDestroy()
        {
            LetGoOfAll();
            foreach (Loose l in loose) if (l.t != null) Destroy(l.t.gameObject);
            FreeStones();
            foreach (Mesh m in countMeshes.Values) if (m != null) Destroy(m);
            if (instance == this) instance = null;
        }

        void Show(bool on)
        {
            if (room.gameObject.activeSelf != on) room.gameObject.SetActive(on);
            if (pot.gameObject.activeSelf != on) pot.gameObject.SetActive(on);
        }

        // Round the player as they stand and look now, nearer when a wall is where the shelves would be
        void Place()
        {
            Transform head = Var.VRCamera.transform;
            Vector3 eye = transform.InverseTransformPoint(head.position);
            float yaw = ConsolePose.Yaw(transform.InverseTransformDirection(head.forward), transform.InverseTransformDirection(head.up));
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            float reach = CauldronModel.ShelfAway + 0.08f;
            Vector3 edge = transform.TransformPoint(eye + turn * new Vector3(0f, CauldronModel.ShelfBottom, reach));
            Vector3 pulled = transform.InverseTransformPoint(PanelGrab.PullIn(transform, head.position, edge)) - eye;
            float back = Mathf.Clamp(reach - Vector3.Dot(pulled, turn * Vector3.forward), 0f, 0.18f);
            PlacePot(eye - turn * Vector3.forward * back, turn, yaw);
        }

        void Update()
        {
            try
            {
                VRUIInput.Poll();
                Step(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            }
            catch (System.Exception e) { Fail("update", e); }
        }

        void Step(float dt)
        {
            DaggerfallPotionMakerWindow open = Open;
            if (open == null) state.ShowLists();
            if (open == null && grown <= 0f)
            {
                shown = false;
                Show(false);
                return;
            }
            bool top = open != null && ReplacesPanel;
            if (open != null)
            {
                state.Read(open);
                if (!shown)
                {
                    Forget();
                    Place();
                    shown = true;
                }
                UpdateKinds(dt);
                PaintLost();
                foreach (Stone s in stones) s.dirty |= s.paint != null && s.key() != s.keyShown;
                // (a few a frame while the pot comes up, before the pages and shelves come out)
                Repaint(false);
                // Those not painted yet
                foreach (Stone s in stones) if (s.paint != null && !s.plain && s.body.gameObject.activeSelf != s.there) s.body.gameObject.SetActive(s.there);
            }
            if (!top)
            {
                pending = null;
                LetGoOfAll();
            }
            clock = (clock + dt) % 3600f;
            grown = Mathf.MoveTowards(grown, top ? 1f : 0f, dt / (top ? RiseTime : SinkTime));
            Show(grown > 0f);
            if (grown <= 0f) return;

            bool use = top && grown >= 1f;
            ReadHands();
            // (a fist that comes by doesn't poke: it knocks the slate about)
            for (int h = 0; h < 2; h++) points[h] &= HandSkeleton.ShapeOf((VRHand)h, "point") == null || HandSkeleton.ShowsPointing((VRHand)h);
            CarryPot(use, dt);
            UpdateHands(use, dt);
            MoveShelves(use, dt);
            MoveBook(use, dt);
            MoveSlate(dt);
            MoveThings(dt);
            UpdateFloating(dt);
            UpdateBottle(dt);
            UpdateName(dt);
            UpdateLadle(use, dt);
            foreach (Stone s in stones)
                if (s.holder.gameObject.activeInHierarchy) UpdatePress(s, use && Usable(s), dt);
                else s.finger = -1;
            RunPending();
            UpdatePot(dt);
            for (int h = 0; h < 2; h++) triggerWas[h] = VRControls.TriggerHeld((VRHand)h);
        }

        // As a window opens: nothing is left of the last time
        void Forget()
        {
            foreach (Loose l in loose) if (l.t != null) Destroy(l.t.gameObject);
            loose.Clear();
            foreach (Afloat f in floating) FreeAfloat(f);
            floating.Clear();
            foreach (PotionState.Kind k in state.shelf) k.away = 0;
            bottle = Bottle.None;
            ForgetName();
            said = "";
            shelfTo = null;
            shelfAt = shelfSpeed = 0f;
            Choose(-1);
            ShelveBook();
            WriteAnew();
        }

        static void Sound(SoundClips clip)
        {
            if (DaggerfallUI.Instance != null) DaggerfallUI.Instance.PlayOneShot(clip);
        }

        // ---- Pointing ----

        // What the laser is on, for VRUIInput while it's in the panel's place (world)
        internal static bool PointAt(Transform aim, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            NoLaser();
            return instance != null && instance.grown >= 1f && instance.Meet(aim, out point, out normal);
        }

        // What holds this hand back (PanelStandIn): something its fingertip is on, or the pot's iron side
        internal static bool TryRest(VRHand hand, bool pointing, out Vector3 front, out float past)
        {
            front = Vector3.zero;
            past = 0f;
            if (instance == null || instance.grown < 1f || !ReplacesPanel) return false;
            if (pointing) instance.Rest(hand, ref front, ref past);
            else instance.RestOnSlate(hand, ref front, ref past);
            instance.RestOnPot(hand, ref front, ref past);
            return past > 0f;
        }

        // ---- Hands ----

        enum Hold { None, Ring, Ladle, Thing, Bottle, Shelf, Book }

        class Fist
        {
            public Hold what;
            public int ring;
            public Loose thing;
            // Taken by the trigger alone, and kept by it
            public bool pinched;
            // How long it has held it, and where that was from the hand as it took it
            public float since;
            public Vector3 from;
            public Quaternion fromTurn;
            // Where the hand was lately, for throwing (the shared parent's space)
            public readonly Vector3[] trail = new Vector3[6];
            public readonly float[] times = new float[6];
        }

        readonly Fist[] fists = { new Fist(), new Fist() };
        readonly bool[] triggerWas = new bool[2];

        internal static bool HandOn(VRHand hand) { return instance != null && instance.grown >= 1f && instance.fists[(int)hand].what != Hold.None; }

        // Which pose a hand that has hold of something is drawn in
        internal static string PoseOf(VRHand hand)
        {
            Hold what = instance != null ? instance.fists[(int)hand].what : Hold.None;
            return what == Hold.Ring ? "fist" : what == Hold.Shelf || what == Hold.Book && instance.OnPalm ? "open" : what == Hold.Book || what == Hold.Bottle ? "hold" : "grab";
        }

        // Where a hand holds something: the fingertips' middle as they close on it (the hand model's space, a right hand)
        static readonly Vector3 PinchAt = new Vector3(0.028f, 0.02f, -0.085f);

        // From the hand's tracked transform
        static Vector3 PinchLocal(VRHand hand)
        {
            Vector3 position;
            Quaternion rotation;
            bool right;
            if (!HandSkeleton.TryGetGlove(hand, out position, out rotation, out right)) return Vector3.zero;
            return position + rotation * new Vector3(right ? PinchAt.x : -PinchAt.x, PinchAt.y, PinchAt.z);
        }

        // Any part of a hand takes hold of things, the fingertips first: all of its skin, open as it comes to something and
        // closed as it shuts on it
        struct Skin
        {
            // The hand model's space
            public Vector3 at;
            // As if it were this much further away: the palm, its heel and the back of the hand
            public float behind;
        }
        const float SkinEvery = 0.011f, HeelAt = -0.03f, FingersFrom = -0.085f;
        readonly Skin[][] skins = new Skin[2][];
        // Without the hand model it's round the controller's own place
        static readonly Skin[] bare = System.Array.ConvertAll(new[] { Vector3.zero, Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back }, v => new Skin { at = v * 0.025f });

        Skin[] SkinOf(VRHand hand, bool right)
        {
            if (skins[(int)hand] != null) return skins[(int)hand];
            var all = new List<Skin>();
            foreach (string pose in new[] { "open", "grab" })
            {
                HandShape shape = HandSkeleton.ShapeOf(hand, pose);
                if (shape == null) return bare;
                foreach (Vector3 p in shape.points)
                {
                    if (p.z > HeelAt || all.Exists(o => (o.at - p).sqrMagnitude < SkinEvery * SkinEvery)) continue;
                    // The open hand's inside goes from the palm (+x) back to the fingertips
                    float inside = Mathf.Lerp(0.0035f, -0.027f, (-0.061f - p.z) / 0.094f) - 0.01f;
                    all.Add(new Skin { at = p, behind = Mathf.Max(0f, p.z - FingersFrom) * 0.25f + Mathf.Max(0f, inside - (right ? p.x : -p.x)) * 0.5f });
                }
            }
            return skins[(int)hand] = all.ToArray();
        }

        // How far a hand is from something, its own box rounded by `round` (the player's metres), when that's within reach
        // and less than `best`: where the fingers close counts for a little of it, so of two it touches it takes that one
        bool Nearer(Skin[] skin, Matrix4x4 hand, Vector3 pinch, Transform thing, Bounds box, float round, float reach, ref float best)
        {
            float unit = thing.lossyScale.x / transform.lossyScale.x;
            if (unit <= 0f) return false;
            Vector3 fingers = thing.InverseTransformPoint(pinch);
            float close = Mathf.Sqrt(box.SqrDistance(fingers)) * unit;
            // (nowhere near: no part of the hand is further than this from where its fingers close)
            if (close > reach + round + 0.13f) return false;
            Matrix4x4 to = thing.worldToLocalMatrix * hand;
            float nearest = float.MaxValue;
            foreach (Skin s in skin) nearest = Mathf.Min(nearest, Mathf.Sqrt(box.SqrDistance(to.MultiplyPoint3x4(s.at))) * unit + s.behind);
            nearest = Mathf.Max(0f, nearest - round);
            if (nearest > reach) return false;
            nearest += 0.2f * close;
            if (nearest >= best) return false;
            best = nearest;
            return true;
        }

        // What a hand closing now would take, and how near its skin has to be to it
        const float ThingReach = 0.025f, LadleReach = 0.03f, RingReach = 0.03f, BottleReach = 0.03f;
        class Reach
        {
            public Hold what;
            public int ring;
            public Jar jar;
            public Afloat afloat;
            public Loose thing;
        }
        readonly Reach[] reaches = { new Reach(), new Reach() };

        // A trigger alone pinches what the fingers are at, too (MenuLaser leaves it to them)
        internal static bool Reaches(VRHand hand) { return instance != null && instance.grown >= 1f && instance.reaches[(int)hand].what != Hold.None; }

        void FindReach(int h)
        {
            Reach r = reaches[h];
            r.what = Hold.None;
            r.jar = null;
            r.afloat = null;
            r.thing = null;
            VRHand which = (VRHand)h;
            Transform tracked = HandSkeleton.Tracked(which);
            if (tracked == null) return;
            Vector3 position;
            Quaternion rotation;
            bool right;
            Skin[] skin = HandSkeleton.TryGetGlove(which, out position, out rotation, out right) ? SkinOf(which, right) : bare;
            Matrix4x4 hand = tracked.localToWorldMatrix * Matrix4x4.TRS(position, rotation, Vector3.one);
            Vector3 pinch = tracked.TransformPoint(PinchLocal(which));
            float best = float.MaxValue;
            foreach (Jar j in jars.Values)
            {
                if (!j.visible || j.kind.Left <= 0 || !Nearer(skin, hand, pinch, j.item, j.kind.Art.mesh.bounds, 0f, ThingReach, ref best)) continue;
                r.what = Hold.Thing;
                r.jar = j;
            }
            foreach (Afloat f in floating)
            {
                if (f.gone > 0f || !Nearer(skin, hand, pinch, f.t, f.kind.Art.mesh.bounds, 0f, ThingReach, ref best)) continue;
                r.what = Hold.Thing;
                r.jar = null;
                r.afloat = f;
            }
            // (out of the other hand, or the air)
            foreach (Loose l in loose)
            {
                if (l.state == Loose.State.Held && l.hand == h || l.wait > 0f || !Nearer(skin, hand, pinch, l.t, l.kind.Art.mesh.bounds, 0f, ThingReach, ref best)) continue;
                r.what = Hold.Thing;
                r.jar = null;
                r.afloat = null;
                r.thing = l;
            }
            if ((bottle == Bottle.There || bottle == Bottle.Rising) && Nearer(skin, hand, pinch, bottleThing, bottleArt.mesh.bounds, 0f, BottleReach, ref best)) r.what = Hold.Bottle;
            if (fists[1 - h].what != Hold.Ladle && Nearer(skin, hand, pinch, ladle, LadleHandle, 0.009f, LadleReach, ref best)) r.what = Hold.Ladle;
            for (int s = -1; s <= 1; s += 2)
            {
                if (fists[1 - h].what == Hold.Ring && fists[1 - h].ring == s || !Nearer(skin, hand, pinch, pot, RingBox(s), 0.006f, RingReach, ref best)) continue;
                r.what = Hold.Ring;
                r.ring = s;
            }
            if (ReachesBook(skin, hand, pinch, ref best)) r.what = Hold.Book;
        }

        // How long after it closes a hand still takes hold of what it comes to, and how long ago each did
        const float ClosingTime = 0.25f;
        readonly float[] closing = { 1f, 1f };

        void UpdateHands(bool use, float dt)
        {
            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                Fist f = fists[h];
                if (!use)
                {
                    reaches[h].what = Hold.None;
                    closing[h] = 1f;
                    continue;
                }
                bool grip = VRControls.Grip(hand), trigger = VRControls.TriggerHeld(hand);
                f.since += dt;
                if (f.what != Hold.None && f.what != Hold.Shelf)
                {
                    reaches[h].what = Hold.None;
                    closing[h] = 1f;
                    Track(h);
                    if (grip) f.pinched = false;
                    if (!grip && !(f.pinched && trigger)) LetGo(h, true);
                    continue;
                }
                FindReach(h);
                // Closing: the grip, the trigger too once the grip is held (a pointing hand that closes), or the trigger
                // alone while it isn't the laser's
                if (VRControls.GripDown(hand) || trigger && !triggerWas[h] && (grip || !MenuLaser.Out(hand))) closing[h] = 0f;
                else closing[h] += grip || trigger ? dt : 1f;
                // (one that points by now is on its way to poke something)
                if (closing[h] > ClosingTime || closing[h] > 0f && !VRControls.IndexOnTrigger(hand)) continue;
                if (reaches[h].what == Hold.None || PanelGrip.Holding(hand)) continue;
                f.pinched = !grip;
                Take(h, reaches[h]);
                reaches[h].what = Hold.None;
            }
        }

        void Take(int h, Reach r)
        {
            VRHand hand = (VRHand)h;
            Fist f = fists[h];
            Transform tracked = HandSkeleton.Tracked(hand);
            f.what = r.what;
            f.since = 0f;
            f.ring = r.ring;
            f.thing = null;
            for (int i = 0; i < f.trail.Length; i++) f.times[i] = -1f;
            Track(h);
            switch (r.what)
            {
                case Hold.Thing:
                    Loose l = r.thing ?? (r.jar != null ? FromShelf(r.jar) : FromPot(r.afloat));
                    if (l == null) { f.what = Hold.None; return; }
                    // (out of the other hand)
                    if (l.state == Loose.State.Held && l.hand != h) { fists[l.hand].what = Hold.None; fists[l.hand].thing = null; }
                    f.thing = l;
                    l.state = Loose.State.Held;
                    l.hand = h;
                    PutInHand(l.t, h);
                    break;
                case Hold.Bottle:
                    bottle = Bottle.Held;
                    bottleHand = h;
                    PutInHand(bottleThing, h);
                    CloseHand(h, bottleArt.mesh.bounds.size.z * BottleScale, BottlePitch);
                    break;
                case Hold.Book:
                    TakeBook(h);
                    break;
                case Hold.Ring:
                    Rehold();
                    break;
                case Hold.Ladle:
                    TakeLadle(h);
                    break;
            }
            VRControls.Haptic(hand, 0.02f, 0.45f);
        }

        // It goes with the drawn hand, and into its fingers over a moment (HoldInHand)
        const float IntoHand = 0.1f;
        void PutInHand(Transform t, int h)
        {
            Transform holder = HandContact.Holder((VRHand)h) ?? HandSkeleton.Tracked((VRHand)h);
            t.SetParent(holder, true);
            fists[h].from = t.localPosition;
            fists[h].fromTurn = t.localRotation;
        }

        // Pinched at its edge nearest the fingers, turned as it was when it was taken
        void HoldInHand(Transform t, int h, float edge)
        {
            Fist f = fists[h];
            Vector3 pinch = PinchLocal((VRHand)h), off = Vector3.ClampMagnitude(f.from - pinch, edge);
            t.localPosition = Vector3.Lerp(f.from, pinch + off, Ease(f.since / IntoHand));
            t.localRotation = f.fromTurn;
        }

        // How something flat sits in a hand that has closed round its edge: where that is in the hand model, and how it's turned
        // there (its face to -z)
        readonly Vector3[] edges = new Vector3[2];
        readonly Quaternion[] sits = { Quaternion.identity, Quaternion.identity };

        // Closes it round one this thick, turned up so far from square to its side (degrees)
        void CloseHand(int h, float thickness, float pitch)
        {
            Quaternion hand = Quaternion.AngleAxis(pitch, Vector3.right);
            HandSkeleton.CloseRound((VRHand)h, ref hand, thickness, out edges[h]);
            sits[h] = Quaternion.Inverse(Quaternion.Euler(0f, 180f, 0f) * hand);
            HandSkeleton.RefreshPose((VRHand)h);
        }

        // Where it is then, from the hand's tracked transform; edge: the middle of the side it's held by (its own space, in the
        // player's metres). False without the hand model
        bool Seated(int h, Vector3 edge, out Vector3 at, out Quaternion turned)
        {
            Vector3 position;
            Quaternion rotation;
            bool right;
            bool known = HandSkeleton.TryGetGlove((VRHand)h, out position, out rotation, out right);
            turned = rotation * sits[h];
            at = position + rotation * edges[h] - turned * edge;
            return known;
        }

        void Track(int h)
        {
            Fist f = fists[h];
            for (int i = f.trail.Length - 1; i > 0; i--)
            {
                f.trail[i] = f.trail[i - 1];
                f.times[i] = f.times[i - 1];
            }
            Transform tracked = HandSkeleton.Tracked((VRHand)h);
            f.trail[0] = transform.InverseTransformPoint(tracked != null ? tracked.TransformPoint(PinchLocal((VRHand)h)) : transform.position);
            f.times[0] = clock;
        }

        Vector3 Thrown(int h)
        {
            Fist f = fists[h];
            for (int i = f.trail.Length - 1; i > 0; i--)
            {
                float t = f.times[0] - f.times[i];
                if (f.times[i] < 0f || t < 0.02f || t > 0.2f) continue;
                return Vector3.ClampMagnitude((f.trail[0] - f.trail[i]) / t, 3f);
            }
            return Vector3.zero;
        }

        void LetGo(int h, bool use)
        {
            Fist f = fists[h];
            Hold what = f.what;
            f.what = Hold.None;
            switch (what)
            {
                case Hold.Thing:
                    if (f.thing != null) Drop(f.thing, use ? Thrown(h) : Vector3.zero, use);
                    f.thing = null;
                    break;
                case Hold.Bottle:
                    TakeBottle();
                    break;
                case Hold.Book:
                    ReturnBook();
                    break;
                case Hold.Ladle:
                    MoveLadle();
                    break;
                case Hold.Ring:
                    Rehold();
                    break;
            }
        }

        void LetGoOfAll()
        {
            for (int h = 0; h < 2; h++) if (fists[h].what != Hold.None) LetGo(h, false);
        }
    }
}
