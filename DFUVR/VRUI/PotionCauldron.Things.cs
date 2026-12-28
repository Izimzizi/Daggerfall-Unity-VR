using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using UnityEngine;

namespace DFUVR
{
    // What's taken off the shelves: held in a hand, falling into the pot or on its way there or back by itself, and lying on
    // the brew, out of which it can be taken again; and the bottle a good mix gives. DFU's window has an ingredient in its
    // pot from the splash until it's taken out.
    partial class PotionCauldron
    {
        class Loose
        {
            public enum State { Held, Falls, ToPot, ToShelf }
            public Transform t;
            public PotionState.Kind kind;
            public State state;
            public int hand;
            // Before it sets off by itself
            public float wait;
            // Falling: how fast; on its way: from where, how far along and how long that takes
            public Vector3 speed, from;
            public Quaternion fromTurn;
            public float fromSize, along, takes, falls;
            // It'll land in the pot
            public bool lands;
        }

        class Afloat
        {
            public DaggerfallUnityItem item;
            public PotionState.Kind kind;
            public Transform t;
            // Where it lies (the brew's space), how long it has, and how long it's been going under for good
            public Vector3 at;
            public Quaternion turn;
            public float size, since, gone;
            public int own;
        }

        readonly List<Loose> loose = new List<Loose>();
        readonly List<Afloat> floating = new List<Afloat>();
        int numbered;

        // How many more fit in the pot, those on their way counted
        int Room
        {
            get
            {
                int on = state.pot.Count;
                foreach (Loose l in loose) if (GoesIn(l)) on++;
                return PotionState.Most - on;
            }
        }

        // ---- Off the shelves and out of the pot ----

        Loose FromShelf(Jar j)
        {
            Loose l = NewLoose(j.kind);
            l.t.position = j.item.position;
            l.t.rotation = j.item.rotation;
            j.there = 0f;
            return l;
        }

        Loose NewLoose(PotionState.Kind kind)
        {
            var l = new Loose { kind = kind };
            l.t = AutomapHologram.MeshChild(kind.name, transform, kind.Art.mesh, kind.Art.material).transform;
            l.t.localScale = Vector3.one * kind.Art.Scale;
            kind.away++;
            loose.Add(l);
            return l;
        }

        // Out of the brew: DFU has it back among the ingredients, but it isn't on the shelf yet
        Loose FromPot(Afloat f)
        {
            if (f.gone > 0f) return null;
            state.TakeOut(f.item);
            f.kind.inPot--;
            f.kind.count++;
            f.kind.away++;
            floating.Remove(f);
            Splash(f.at, 0.5f);
            Sound(SoundClips.SplashSmallLow);
            f.t.SetParent(transform, true);
            var l = new Loose { kind = f.kind, t = f.t };
            loose.Add(l);
            return l;
        }

        // By itself (poked, or with the laser), after a moment
        void SendIn(PotionState.Kind kind, float wait)
        {
            if (kind.Left <= 0 || Room <= 0) return;
            if (bottle == Bottle.There || bottle == Bottle.Rising) TakeBottle();
            Loose l = NewLoose(kind);
            Vector3 at;
            Quaternion turned;
            float size;
            PlaceOf(kind, out at, out turned, out size);
            l.t.localPosition = at;
            l.t.localRotation = turned;
            l.t.localScale = Vector3.one * size;
            l.wait = wait;
            Go(l, Loose.State.ToPot, 0.55f);
        }

        void SendBack(Afloat f, float wait)
        {
            Loose l = FromPot(f);
            if (l == null) return;
            l.wait = wait;
            Go(l, Loose.State.ToShelf, 0.6f);
        }

        void Go(Loose l, Loose.State to, float takes)
        {
            l.t.SetParent(transform, true);
            l.state = to;
            l.from = l.t.localPosition;
            l.fromTurn = l.t.localRotation;
            l.fromSize = l.t.localScale.x;
            l.along = 0f;
            l.takes = takes;
        }

        // ---- Let go ----

        const float Falling = 5.5f, LandsWithin = 0.25f, FallsFor = 0.3f;

        // The brew's middle, in the space of what's in the air
        Vector3 BrewAt { get { return potAt + Vector3.down * CauldronModel.BrewDown; } }

        void Drop(Loose l, Vector3 speed, bool use)
        {
            int hand = l.hand;
            l.t.SetParent(transform, true);
            l.t.localScale = Vector3.one * l.kind.Art.Scale;
            if (!use) { Go(l, Loose.State.ToShelf, 0.4f); return; }
            // Where it'll come down
            Vector3 at = l.t.localPosition, brew = BrewAt;
            float high = at.y - brew.y;
            l.lands = false;
            if (high > -0.1f)
            {
                float falls = (speed.y + Mathf.Sqrt(Mathf.Max(0f, speed.y * speed.y + 2f * Falling * Mathf.Max(0f, high)))) / Falling;
                Vector3 down = at + speed * falls, off = down - brew;
                off.y = 0f;
                // (one held in the pot already is over the brew)
                bool over = high < 0.03f && new Vector2(at.x - brew.x, at.z - brew.z).magnitude < CauldronModel.Rim;
                if (off.magnitude < LandsWithin && (high > 0.02f || over))
                {
                    if (Room <= 0) ButtonPressEffect.Refuse((VRHand)hand);
                    else
                    {
                        // Helped along into it
                        l.lands = true;
                        Vector3 to = brew + Vector3.ClampMagnitude(off, CauldronModel.Rim * 0.6f);
                        falls = Mathf.Max(falls, 0.03f);
                        speed.x = (to.x - at.x) / falls;
                        speed.z = (to.z - at.z) / falls;
                    }
                }
            }
            l.state = Loose.State.Falls;
            l.speed = speed;
            l.falls = 0f;
            if (l.lands && (bottle == Bottle.There || bottle == Bottle.Rising)) TakeBottle();
        }

        // On its way into the pot
        static bool GoesIn(Loose l) { return l.state == Loose.State.ToPot || l.state == Loose.State.Falls && l.lands; }

        // Nothing's in the air any more: it and a taken bottle hang from the root, which stays with the player while the
        // cauldron is away, so what's still on its way then would float before them. (DFU has the potion in the bag.)
        void ClearLoose()
        {
            foreach (Loose l in loose) if (l.t != null) Destroy(l.t.gameObject);
            loose.Clear();
            foreach (PotionState.Kind k in state.shelf) k.away = 0;
            if (bottle != Bottle.Taken) return;
            bottle = Bottle.None;
            bottleThing.SetParent(pot, false);
            bottleThing.gameObject.SetActive(false);
        }

        void MoveThings(float dt)
        {
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                Loose l = loose[i];
                if (l.wait > 0f) { l.wait -= dt; continue; }
                switch (l.state)
                {
                    case Loose.State.Held:
                        HoldInHand(l.t, l.hand, l.kind.Art.Size * 0.32f);
                        break;
                    case Loose.State.Falls:
                        l.falls += dt;
                        l.speed += Vector3.down * Falling * dt;
                        l.t.localPosition += l.speed * dt;
                        l.t.localRotation = Quaternion.AngleAxis(140f * dt, Vector3.Cross(Vector3.up, l.speed + Vector3.right * 0.01f)) * l.t.localRotation;
                        if (l.lands && l.t.localPosition.y <= BrewAt.y) Land(l);
                        else if (!l.lands && l.falls > FallsFor) Go(l, Loose.State.ToShelf, 0.55f);
                        break;
                    case Loose.State.ToPot:
                    {
                        l.along += dt / l.takes;
                        float t = Mathf.Clamp01(l.along);
                        Vector3 to = BrewAt, at = Vector3.Lerp(l.from, to, t);
                        // Up, and down into it
                        at.y = Mathf.Lerp(l.from.y, to.y, t * t) + Mathf.Sin(t * Mathf.PI) * 0.16f;
                        l.t.localPosition = at;
                        l.t.localRotation = Quaternion.Euler(t * t * 160f, 0f, t * 50f) * l.fromTurn;
                        l.t.localScale = Vector3.one * Mathf.Lerp(l.fromSize, l.kind.Art.Scale, t * 4f);
                        if (l.along >= 1f) Land(l);
                        break;
                    }
                    case Loose.State.ToShelf:
                    {
                        l.along += dt / l.takes;
                        float t = Ease(l.along), size;
                        Vector3 to;
                        Quaternion turned;
                        PlaceOf(l.kind, out to, out turned, out size);
                        Vector3 at = Vector3.Lerp(l.from, to, t);
                        at.y += Mathf.Sin(t * Mathf.PI) * 0.09f;
                        l.t.localPosition = at;
                        l.t.localRotation = Quaternion.Slerp(l.fromTurn, turned, t);
                        l.t.localScale = Vector3.one * Mathf.Lerp(l.fromSize, size, t);
                        if (l.along < 1f) break;
                        l.kind.away--;
                        Jar j;
                        if (jars.TryGetValue(l.kind.id, out j)) j.there = 1f;
                        Destroy(l.t.gameObject);
                        loose.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        // It falls into the brew: now it's in DFU's pot too
        void Land(Loose l)
        {
            loose.Remove(l);
            l.kind.away--;
            DaggerfallUnityItem item = state.PutIn(l.kind);
            if (item == null)
            {
                l.kind.away++;
                loose.Add(l);
                Go(l, Loose.State.ToShelf, 0.6f);
                return;
            }
            l.kind.count--;
            l.kind.inPot++;
            said = "";
            l.t.SetParent(brew, true);
            var f = new Afloat { item = item, kind = l.kind, t = l.t, at = l.t.localPosition, turn = l.t.localRotation, size = l.kind.Art.Scale, own = numbered++ };
            floating.Add(f);
            Splash(f.at, 1.2f);
            Sound(SoundClips.SplashSmall);
        }

        // ---- On the brew ----

        readonly Stone[] rafts = new Stone[PotionState.Most];

        // What's pressed over each thing on the brew
        void MakeRafts()
        {
            for (int i = 0; i < rafts.Length; i++)
            {
                int own = i;
                var s = new Stone { w = 36, h = 36, travel = PressTravel, round = true };
                s.holder = Child("Raft", brew);
                s.body = Child("Body", s.holder);
                s.press = () => { if (own < floating.Count) SendBack(floating[own], 0f); };
                stones.Add(s);
                rafts[i] = s;
            }
        }

        void FreeAfloat(Afloat f) { if (f.t != null) Destroy(f.t.gameObject); }

        void UpdateFloating(float dt)
        {
            // What DFU's pot has that isn't there (put in while it was shown on the tablet)
            foreach (DaggerfallUnityItem item in state.pot)
            {
                if (floating.Exists(f => ReferenceEquals(f.item, item))) continue;
                PotionState.Kind kind = state.KindOf(item);
                var f2 = new Afloat { item = item, kind = kind, size = kind.Art.Scale, own = numbered++, since = 1f, turn = Quaternion.identity };
                f2.t = AutomapHologram.MeshChild(kind.name, brew, kind.Art.mesh, kind.Art.material).transform;
                floating.Add(f2);
            }
            // And what's used up goes under
            int there = 0;
            for (int i = floating.Count - 1; i >= 0; i--)
            {
                Afloat f = floating[i];
                if (f.gone > 0f || !state.pot.Contains(f.item)) f.gone += dt;
                else there++;
                if (f.gone < 0.6f) continue;
                FreeAfloat(f);
                floating.RemoveAt(i);
            }
            // (those going under last, so a raft is what's on it)
            floating.Sort((a, b) => a.gone > 0f != b.gone > 0f ? (a.gone > 0f ? 1 : -1) : a.own.CompareTo(b.own));
            Vector3 eye = brew.InverseTransformPoint(Var.VRCamera.transform.position);
            for (int i = 0; i < floating.Count; i++)
            {
                Afloat f = floating[i];
                f.since += dt;
                // Round the middle, the more the wider, going round slowly with the brew
                float a = (i * 360f / Mathf.Max(1, there) + brewTurn * 0.35f + 200f) * Mathf.Deg2Rad, out1 = there <= 1 ? 0.03f : there <= 4 ? 0.055f : 0.074f, k = there > 5 ? 0.8f : 0.95f;
                float bob = Mathf.Sin(clock * 1.9f + f.own * 2.1f);
                CauldronModel.Art art = f.kind.Art;
                Vector3 at = new Vector3(Mathf.Sin(a) * out1, art.h * art.Scale * k * 0.22f + bob * 0.0025f, Mathf.Cos(a) * out1);
                // Leaning back towards the eyes
                Vector3 way = at - eye;
                way.y = 0f;
                Quaternion turn = Quaternion.LookRotation(way.sqrMagnitude > 1e-6f ? way : Vector3.forward) * Quaternion.Euler(34f + bob * 4f, 0f, (Own(f.own, 3f) - 0.5f) * 60f + Mathf.Sin(clock * 1.1f + f.own) * 5f);
                // (it goes under as it falls in, and comes up)
                float ease = 1f - Mathf.Exp(-dt * 6f), under = f.gone > 0f ? f.gone / 0.6f : Mathf.Clamp01(1f - f.since / 0.5f) * Mathf.Sin(Mathf.Clamp01(f.since / 0.5f) * Mathf.PI);
                if (i < rafts.Length) under += rafts[i].depth / PressTravel * 0.25f;
                f.at = Vector3.Lerp(f.at, at, ease);
                f.turn = Quaternion.Slerp(f.turn, turn, ease);
                f.t.localPosition = f.at + Vector3.down * under * 0.055f;
                f.t.localRotation = f.turn;
                f.t.localScale = Vector3.one * f.size * k * (f.gone > 0f ? 1f - 0.7f * Ease(f.gone / 0.6f) : 1f);
                bool lit = f.gone <= 0f && (i < rafts.Length && (laserStone == rafts[i] || rafts[i].finger >= 0) || reaches[0].afloat == f && reaches[0].what == Hold.Thing || reaches[1].afloat == f && reaches[1].what == Hold.Thing);
                f.t.GetComponent<MeshRenderer>().sharedMaterial = lit ? art.lit : art.material;
            }
            for (int i = 0; i < rafts.Length; i++)
            {
                bool on = i < floating.Count && floating[i].gone <= 0f && floating[i].since > 0.4f;
                rafts[i].there = on;
                if (!on) continue;
                // As its face is turned
                Vector3 at = floating[i].at;
                rafts[i].holder.localPosition = at + (eye - at).normalized * 0.006f;
                rafts[i].holder.localRotation = Quaternion.LookRotation(at - eye);
            }
        }

        // ---- Mixing ----

        // What came of the last one, for the slate
        string said = "";

        void Mix()
        {
            if (state.pot.Count == 0) return;
            string made;
            Color was = colour;
            PotionRecipe recipe = state.Mix(out made);
            brewSpeed = brewSpeed < 0f ? -420f : 420f;
            Splash(Vector3.zero, 2.4f);
            if (recipe == null)
            {
                said = "It came to nothing.";
                Smoke();
                Sound(SoundClips.SplashLarge);
                return;
            }
            // (DFU has the sound for it)
            said = "You made a " + made + ".";
            ShowName(recipe.DisplayName);
            Fill(recipe.TextureRecord);
            bottle = Bottle.Rising;
            bottleSince = 0f;
            colour = was;
        }

        // ---- The bottle ----

        enum Bottle { None, Rising, There, Held, Taken }
        const int BottleArchive = 205;
        const float BottleHigh = 0.115f;
        static readonly Vector3 BottleAt = new Vector3(0f, 0.105f, 0f);
        Bottle bottle;
        float bottleSince;
        int bottleHand;
        Transform bottleThing, bottleHalo;
        MeshFilter bottleMesh;
        CauldronModel.Art bottleArt;
        Stone bottlePlate;
        Material bottleHaloMaterial;
        Vector3 bottleFrom;
        Quaternion bottleFromTurn;

        void MakeBottle()
        {
            MakeRafts();
            bottleArt = CauldronModel.Picture(BottleArchive, 11);
            GameObject thing = AutomapHologram.MeshChild("Bottle", pot, bottleArt.mesh, bottleArt.lit);
            bottleThing = thing.transform;
            bottleMesh = thing.GetComponent<MeshFilter>();
            thing.SetActive(false);
            bottleHaloMaterial = Light("Bottle Halo", 2997, 0.1f);
            bottleHalo = AutomapHologram.MeshChild("Bottle Halo", pot, haloMesh, bottleHaloMaterial).transform;
            bottlePlate = new Stone { w = 44, h = 76, travel = PressTravel };
            bottlePlate.holder = Child("Bottle Plate", pot);
            bottlePlate.body = Child("Body", bottlePlate.holder);
            bottlePlate.press = TakeBottle;
            stones.Add(bottlePlate);
        }

        void Fill(int record)
        {
            bottleArt = CauldronModel.Picture(BottleArchive, record);
            bottleMesh.sharedMesh = bottleArt.mesh;
            bottleMesh.GetComponent<MeshRenderer>().sharedMaterial = bottleArt.lit;
        }

        float BottleScale { get { return BottleHigh / Mathf.Max(bottleArt.w, bottleArt.h); } }

        // Into the player's bag (where DFU has it since it was mixed)
        void TakeBottle()
        {
            if (bottle != Bottle.There && bottle != Bottle.Rising && bottle != Bottle.Held) return;
            for (int h = 0; h < 2; h++) if (fists[h].what == Hold.Bottle) fists[h].what = Hold.None;
            bottleThing.SetParent(transform, true);
            bottleFrom = bottleThing.localPosition;
            bottleFromTurn = bottleThing.localRotation;
            bottle = Bottle.Taken;
            bottleSince = 0f;
        }

        // By its side, like a flask: the thumb on the front of it, the fingers behind it and its neck up out of the hand
        const float BottlePitch = 30f;

        void HoldBottle()
        {
            Bounds b = bottleArt.mesh.bounds;
            float side = bottleHand == 1 ? 1f : -1f;
            Vector3 at;
            Quaternion turned;
            if (!Seated(bottleHand, (b.center + new Vector3(b.extents.x * side, -b.extents.y * 0.35f, 0f)) * BottleScale, out at, out turned))
            {
                HoldInHand(bottleThing, bottleHand, BottleHigh * 0.3f);
                return;
            }
            Fist f = fists[bottleHand];
            float e = Ease(f.since / IntoHand);
            bottleThing.localPosition = Vector3.Lerp(f.from, at, e);
            bottleThing.localRotation = Quaternion.Slerp(f.fromTurn, turned, e);
        }

        void UpdateBottle(float dt)
        {
            bottleSince += dt;
            bool on = bottle != Bottle.None, up = bottle == Bottle.Rising || bottle == Bottle.There;
            if (!on && bottleThing.parent != pot) bottleThing.SetParent(pot, false);
            if (bottleThing.gameObject.activeSelf != on) bottleThing.gameObject.SetActive(on);
            if (bottleHalo.gameObject.activeSelf != up) bottleHalo.gameObject.SetActive(up);
            bottlePlate.there = bottle == Bottle.There;
            if (!on) return;
            Vector3 eye = pot.InverseTransformPoint(Var.VRCamera.transform.position), way = BottleAt - eye;
            way.y = 0f;
            Quaternion facing = way.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(way) : Quaternion.identity;
            if (up)
            {
                if (bottleThing.parent != pot) bottleThing.SetParent(pot, false);
                float t = bottle == Bottle.There ? 1f : Ease((bottleSince - 0.25f) / 1.1f);
                if (bottle == Bottle.Rising && t >= 1f) { bottle = Bottle.There; bottleSince = 0f; }
                Vector3 at = Vector3.Lerp(new Vector3(0f, -0.09f, 0f), BottleAt, t) + Vector3.up * Mathf.Sin(clock * 1.7f) * 0.003f * t;
                bottleThing.localPosition = at + facing * Vector3.forward * bottlePlate.depth;
                bottleThing.localRotation = facing * Quaternion.Euler(0f, Mathf.Sin(clock * 0.9f) * 10f + (1f - t) * 360f, 0f);
                bottleThing.localScale = Vector3.one * BottleScale;
                SetLight(bottleHaloMaterial, Color.Lerp(bottleArt.colour, Golden, 0.35f), 0.5f * t);
                bottleHalo.localPosition = at + facing * Vector3.forward * 0.03f;
                FaceEyes(bottleHalo, 0.13f);
                bottlePlate.holder.localPosition = BottleAt + facing * Vector3.back * 0.008f;
                bottlePlate.holder.localRotation = facing;
            }
            else if (bottle == Bottle.Held) HoldBottle();
            else
            {
                // To the player's chest
                float t = Ease(bottleSince / 0.45f);
                Vector3 chest = transform.InverseTransformPoint(Var.VRCamera.transform.position) + Vector3.down * 0.32f;
                bottleThing.localPosition = Vector3.Lerp(bottleFrom, chest, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.05f;
                bottleThing.localRotation = bottleFromTurn;
                bottleThing.localScale = Vector3.one * BottleScale * Mathf.Lerp(1f, 0.25f, t);
                if (bottleSince >= 0.45f) bottle = Bottle.None;
            }
        }
    }
}
