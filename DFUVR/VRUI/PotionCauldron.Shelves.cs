using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.MagicAndEffects;
using UnityEngine;

namespace DFUVR
{
    // The shelves round the back of the pot: a place for each kind of ingredient the player has any of, in two rows, with its
    // name chalked on the wood behind it, over it, and how many there are. A place stays while what stood there is in the pot. When
    // there are more kinds than fit they go round, like the altar's wheel of icons: swiped along by an open hand, or with a
    // thumbstick. Those the recipe that's chosen asks for shine.
    partial class PotionCauldron
    {
        const int Columns = 12;
        const float ColumnAngle = 7.33f, FirstAngle = -40.3f, ItemUp = 0.002f;
        // A place's plate for pressing, and its name on the boards at the back, as wide as a column: over the
        // highest things, as they're seen from the eyes
        const int PlaceWide = 44, PlaceHigh = 42, TagWide = 55, TagHigh = 29;
        const float TagSize = 0.95f, PressTravel = 0.008f;
        // (the upper shelf is seen from below)
        static readonly float[] NameUp = { 0.098f, 0.087f };

        class Jar
        {
            public PotionState.Kind kind;
            public Transform place, item;
            public Stone plate, tag;
            public MeshRenderer look;
            public MeshFilter count;
            public GameObject shine;
            public int counted = -1;
            public bool visible, needed, lit;
            // What's back on it comes up out of nothing
            public float there;
        }

        Transform shelves;
        readonly Dictionary<int, Jar> jars = new Dictionary<int, Jar>();
        readonly Dictionary<int, Mesh> countMeshes = new Dictionary<int, Mesh>();
        Material shineMaterial;
        Mesh haloMesh, tagMesh;
        readonly System.Diagnostics.Stopwatch making = new System.Diagnostics.Stopwatch();

        void MakeShelves()
        {
            shelves = Child("Shelves", room);
            AutomapHologram.MeshChild("Boards", shelves, Keep(CauldronModel.Shelves()), wood);
            AutomapHologram.MeshChild("Knobs", shelves, Keep(CauldronModel.Knobs()), brass);
            shineMaterial = Light("Shine", 2997, 0f);
            haloMesh = Keep(AltarModel.Halo());
            tagMesh = Keep(CauldronModel.Sheet(TagWide * Pixel, TagHigh * Pixel, x => TagBend(x) - 0.0002f));
        }

        Jar MakeJar(PotionState.Kind kind)
        {
            var j = new Jar { kind = kind };
            j.place = Child(kind.name, shelves);
            CauldronModel.Art art = kind.Art;

            // The plate that's pressed is as far out as the thing itself
            var plate = new Stone { w = PlaceWide, h = PlaceHigh, travel = PressTravel, there = true };
            plate.holder = Child("Plate", j.place);
            plate.holder.localPosition = new Vector3(0f, PlaceHigh * Pixel / 2f, -0.007f);
            plate.body = Child("Body", plate.holder);
            plate.press = () => SendIn(kind, 0f);
            plate.live = () => Room > 0;
            stones.Add(plate);
            j.plate = plate;
            j.item = AutomapHologram.MeshChild("Thing", plate.body, art.mesh, art.material).transform;
            j.look = j.item.GetComponent<MeshRenderer>();
            j.item.localPosition = new Vector3(0f, art.h * art.Scale / 2f + ItemUp - PlaceHigh * Pixel / 2f, 0.007f);
            j.item.localRotation = Quaternion.Euler(0f, 10f, 0f);
            j.item.localScale = Vector3.one * art.Scale;
            j.count = AutomapHologram.MeshChild("Count", plate.body, null, floatingLetters).GetComponent<MeshFilter>();
            j.count.transform.localPosition = new Vector3(0.026f, 0.012f - PlaceHigh * Pixel / 2f, -0.012f);
            j.shine = AutomapHologram.MeshChild("Shine", j.place, haloMesh, shineMaterial);
            j.shine.transform.localPosition = new Vector3(0f, 0.03f, 0.022f);
            j.shine.transform.localScale = Vector3.one * 0.062f;

            int seed = Seed(kind.name);
            var tag = new Stone { w = TagWide, h = TagHigh, travel = 0.002f, plain = true, dirty = true };
            tag.holder = Child(kind.name, j.place);
            tag.holder.localScale = Vector3.one * TagSize;
            tag.surface = TagBend;
            tag.body = Child("Body", tag.holder);
            // (it stays on the wood when that's pressed)
            tag.material = NewMaterial(kind.name, Shader.Find("Sprites/Default"), StoneBlock.OpaqueQueue + 3);
            AutomapHologram.MeshChild("Chalk", tag.holder, tagMesh, tag.material);
            tag.paint = () => PaintName(kind.name, seed, j.needed ? ChalkArt.Yellow : kind.Left <= 0 ? ChalkArt.Dim : ChalkArt.Chalk, j.needed);
            tag.key = () => Written((j.needed ? 1 : 0) + (kind.Left <= 0 ? 2 : 0));
            tag.press = plate.press;
            tag.live = () => kind.Left > 0 && Room > 0;
            stones.Add(tag);
            j.tag = tag;
            jars[kind.id] = j;
            return j;
        }

        // The back the names are written on is bent round the player
        static float TagBend(float x) { return -x * x * TagSize / (2f * (CauldronModel.ShelfAway + CauldronModel.ShelfBack)); }

        // A name on the shelves' own wood, its last line at the foot; one that's asked for is underlined
        static PixelCanvas PaintName(string name, int seed, Color32 colour, bool underlined)
        {
            const float Foot = TagHigh - 8f;
            var s = new ChalkSheet(new PixelCanvas(TagWide, TagHigh), seed);
            string[] lines = PixelCanvas.Wrap(name, TagWide - 9, 3);
            float size = 1f, wide = 0f;
            // (all of its lines are as large)
            foreach (string line in lines) size *= Mathf.Min(1f, (TagWide - 6f) / ChalkSheet.Width(line, size));
            for (int i = 0; i < lines.Length; i++) wide = Mathf.Max(wide, s.Write(TagWide / 2f, Foot - 8.6f * (lines.Length - 1 - i), lines[i], colour, size, TagWide - 4f, true));
            if (underlined) s.Line((TagWide - wide) / 2f, TagHigh - 2f, (TagWide + wide) / 2f, TagHigh - 2.6f, colour);
            return s.canvas;
        }

        Mesh CountMesh(int n)
        {
            Mesh m;
            if (n < 2) return null;
            if (countMeshes.TryGetValue(n, out m)) return m;
            var c = new PixelCanvas(18, 9);
            c.WriteCentred(9, 1, n.ToString(), PixelCanvas.Pale, PixelCanvas.Shadow);
            return countMeshes[n] = AltarModel.Letters(c, Pixel, LetterHeight);
        }

        // ---- Which are asked for ----

        // (the last one picked in the book; -1: none yet)
        int chosen = -1;
        int recipesShown;
        // How many of each the chosen recipe asks for
        readonly Dictionary<int, int> needs = new Dictionary<int, int>();
        int needsHash;

        PotionRecipe Chosen { get { return chosen >= 0 && chosen < state.recipes.Count ? state.recipes[chosen] : null; } }

        int Needed(int id)
        {
            int n;
            return needs.TryGetValue(id, out n) ? n : 0;
        }

        void Choose(int which)
        {
            chosen = which;
            needs.Clear();
            needsHash = 17;
            foreach (int id in PotionState.Needs(Chosen))
            {
                needs[id] = Needed(id) + 1;
                needsHash = needsHash * 31 + id;
            }
            ShowNeeded();
        }

        // The player has all that's asked for: in the pot, on the shelves or in their hands
        static bool Has(PotionState state, PotionRecipe recipe)
        {
            foreach (int id in PotionState.Needs(recipe))
            {
                PotionState.Kind k = state.KindOf(id);
                if (k.count + k.inPot <= 0) return false;
            }
            return true;
        }

        // The shelves go round to the first of what's asked for when none of it is in view
        void ShowNeeded()
        {
            if (!Goes) return;
            int first = -1;
            for (int i = 0; i < state.shelf.Count; i++)
            {
                if (Needed(state.shelf[i].id) <= 0 || state.shelf[i].Left <= 0) continue;
                float at = ColumnAt(i / 2);
                if (at > -0.4f && at < Columns - 0.6f) return;
                if (first < 0) first = i / 2;
            }
            if (first < 0) return;
            shelfSpeed = 0f;
            float to = first - (Columns - 1) / 2f, by = Mathf.Repeat(to - shelfAt + Round / 2f, Round) - Round / 2f;
            shelfTo = Mathf.Round(shelfAt + by);
        }

        // ---- Going round ----

        const float SwipeReach = 0.008f, SwipeLeave = 0.03f, RunsFor = 0.85f, FlickFor = 0.05f, FastestColumns = 60f;
        // The column at their left end now, how fast they go, and the one they're stopping at
        float shelfAt, shelfSpeed;
        float? shelfTo;
        int shelfTick;
        bool stickMoves;
        VRHand stickHand;
        // An open hand that turns them: which, with which part of it (the tracked hand's space), and where that was
        int swipes = -1;
        Vector3 swipesWith;
        float swipeWas;
        // Each hand on them, whatever it does there: they stand still under it, for it to take something. An open one that
        // came from outside turns them once it goes along them, not as it reaches in for something or settles on it: this far
        // sideways, and twice as much as any other way, in so little time
        const float SwipeStarts = 0.06f, SwipeWithin = 0.3f;
        readonly bool[] lay = { true, true };
        readonly List<Vector4>[] strokes = { new List<Vector4>(), new List<Vector4>() };
        readonly bool[] fresh = new bool[2];
        readonly Vector3[] strokesWith = new Vector3[2];

        int Count { get { return (state.shelf.Count + 1) / 2; } }
        bool Goes { get { return Count > Columns; } }
        // (a gap where they begin again)
        int Round { get { return Count + 1; } }

        // Where a column is among those in view now, from the left; outside 0 to Columns - 1 it's out of view
        float ColumnAt(int column)
        {
            if (!Goes) return column + (Columns - Count) / 2f;
            return Mathf.Repeat(column - shelfAt + 1.5f, Round) - 1.5f;
        }

        // Round the room's middle, 0 straight ahead (degrees)
        float AngleAt(Vector3 world, out float away, out float height)
        {
            Vector3 p = room.InverseTransformPoint(world);
            away = new Vector2(p.x, p.z).magnitude;
            height = p.y;
            return Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
        }

        // An open hand lies on them: the part of it that's furthest in (the tracked hand's space)
        bool LiesOn(VRHand hand, float reach, out Vector3 on)
        {
            on = Vector3.zero;
            Transform tracked = HandSkeleton.Tracked(hand);
            Vector3 tip;
            if (tracked == null || !HandSkeleton.TryGetFingertip(hand, out tip)) return false;
            Vector3 palm = PhysicalClimbing.PalmPoint(hand);
            float furthest = CauldronModel.ShelfAway - 0.04f - reach;
            bool any = false;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = Vector3.Lerp(palm, tip, i / 2f);
                float away, height, angle = AngleAt(p, out away, out height);
                if (away < furthest || away > CauldronModel.ShelfAway + 0.25f || Mathf.Abs(angle) > CauldronModel.ShelfReach + 3f || height < CauldronModel.ShelfBottom - reach || height > CauldronModel.ShelfTop + reach) continue;
                furthest = away;
                on = tracked.InverseTransformPoint(p);
                any = true;
            }
            return any;
        }

        // An open hand that came to them goes along them now
        bool Strokes(int h, Vector3 at)
        {
            float away, height, angle = AngleAt(at, out away, out height);
            var now = new Vector4(angle * Mathf.Deg2Rad * CauldronModel.ShelfAway, away, height, clock);
            List<Vector4> stroke = strokes[h];
            // (the clock begins again once an hour)
            stroke.RemoveAll(s => now.w - s.w > SwipeWithin || s.w > now.w);
            bool goes = stroke.Exists(s => Mathf.Abs(now.x - s.x) > SwipeStarts && Mathf.Abs(now.x - s.x) > 2f * new Vector2(now.y - s.y, now.z - s.z).magnitude);
            stroke.Add(now);
            return goes;
        }

        void Turn(float columns, float dt)
        {
            shelfAt += columns;
            shelfSpeed = Mathf.Lerp(shelfSpeed, Mathf.Clamp(columns / Mathf.Max(dt, 0.001f), -FastestColumns, FastestColumns), 1f - Mathf.Exp(-dt / FlickFor));
            shelfTo = null;
        }

        void Swipe(bool use, float dt)
        {
            if (!use || !Goes)
            {
                if (swipes >= 0 && fists[swipes].what == Hold.Shelf) fists[swipes].what = Hold.None;
                swipes = -1;
                lay[0] = lay[1] = true;
                return;
            }
            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                Vector3 on;
                bool open = !VRControls.Grip(hand) && !PanelGrip.Holding(hand) && (fists[h].what == Hold.None || fists[h].what == Hold.Shelf);
                bool lies = LiesOn(hand, swipes == h ? SwipeLeave : SwipeReach, out on);
                float away, height;
                if (!lies || !open) fresh[h] = false;
                if (swipes == h)
                {
                    if (lies && open)
                    {
                        float angle = AngleAt(HandSkeleton.Tracked(hand).TransformPoint(swipesWith), out away, out height), by = Mathf.DeltaAngle(swipeWas, angle);
                        swipeWas = angle;
                        Turn(-by / ColumnAngle, dt);
                    }
                    else
                    {
                        swipes = -1;
                        if (fists[h].what == Hold.Shelf) fists[h].what = Hold.None;
                    }
                }
                else if (lies && open)
                {
                    if (!lay[h])
                    {
                        fresh[h] = true;
                        strokes[h].Clear();
                        strokesWith[h] = on;
                    }
                    Vector3 at = HandSkeleton.Tracked(hand).TransformPoint(strokesWith[h]);
                    if (fresh[h] && Strokes(h, at))
                    {
                        // Of two, the one that came last
                        if (swipes >= 0 && fists[swipes].what == Hold.Shelf) fists[swipes].what = Hold.None;
                        swipes = h;
                        swipesWith = strokesWith[h];
                        swipeWas = AngleAt(at, out away, out height);
                        shelfTo = null;
                        shelfSpeed = 0f;
                        fists[h].what = Hold.Shelf;
                        VRControls.Haptic(hand, 0.015f, 0.2f);
                    }
                }
                lay[h] = lies;
            }
            // The sticks, of a hand that does nothing else here
            Vector2 left = Idle(0) ? VRControls.Stick(VRHand.Left) : Vector2.zero, right = Idle(1) ? VRControls.Stick(VRHand.Right) : Vector2.zero;
            VRHand pushing = Mathf.Abs(left.x) > Mathf.Abs(right.x) ? VRHand.Left : VRHand.Right;
            float push = pushing == VRHand.Left ? left.x : right.x;
            if (swipes < 0 && Mathf.Abs(push) > 0.35f)
            {
                stickHand = pushing;
                shelfSpeed = Mathf.MoveTowards(shelfSpeed, Mathf.Sign(push) * Mathf.Lerp(3f, 13f, Mathf.InverseLerp(0.35f, 1f, Mathf.Abs(push))), dt * 60f);
                shelfTo = null;
                shelfAt += shelfSpeed * dt;
                stickMoves = true;
            }
            else if (stickMoves)
            {
                stickMoves = false;
                if (swipes < 0) shelfTo = shelfSpeed > 0f ? Mathf.Ceil(shelfAt) : Mathf.Floor(shelfAt);
                shelfSpeed = 0f;
            }
        }

        bool Idle(int h) { return fists[h].what == Hold.None && reaches[h].what == Hold.None && !lay[h] && !VRControls.Grip((VRHand)h); }

        void RunOn(float dt)
        {
            if (!shelfTo.HasValue)
            {
                if (Mathf.Abs(shelfSpeed) > 2f)
                {
                    shelfAt += shelfSpeed * dt;
                    shelfSpeed *= Mathf.Exp(-dt / RunsFor);
                    return;
                }
                shelfTo = Mathf.Round(shelfAt + shelfSpeed * 0.3f);
            }
            shelfAt = Mathf.SmoothDamp(shelfAt, shelfTo.Value, ref shelfSpeed, 0.16f, Mathf.Infinity, dt);
        }

        // ---- What stands on them ----


        // The state of DFU's window is new: which places there are
        void UpdateKinds(float dt)
        {
            if (state.recipesHash != recipesShown)
            {
                recipesShown = state.recipesHash;
                Choose(-1);
            }
            making.Reset();
            making.Start();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < state.shelf.Count; i++)
                {
                    // (those in view first, a few a frame)
                    float at = ColumnAt(i / 2);
                    if (pass == 0 && (at < -0.6f || at > Columns - 0.4f) || jars.ContainsKey(state.shelf[i].id)) continue;
                    MakeJar(state.shelf[i]);
                    if (making.Elapsed.TotalMilliseconds > (pass == 0 ? 5f : 2f)) return;
                }
        }

        void MoveShelves(bool use, float dt)
        {
            Swipe(use, dt);
            if (swipes < 0 && !stickMoves && Goes)
            {
                if (lay[0] || lay[1]) shelfSpeed = 0f;
                else RunOn(dt);
            }
            int tick = Mathf.RoundToInt(shelfAt);
            if (tick != shelfTick && use && (swipes >= 0 || stickMoves)) VRControls.Haptic(swipes >= 0 ? (VRHand)swipes : stickHand, 0.006f, 0.25f);
            shelfTick = tick;

            // They come out from behind the pot
            float e = Ease((grown - 0.3f) / 0.6f);
            shelves.localScale = Vector3.one * Mathf.Max(0.001f, e);
            shelves.localPosition = PotAt * (1f - e);

            SetLight(shineMaterial, Golden, (0.42f + 0.13f * Mathf.Sin(clock * 2.6f)) * e);
            foreach (Jar j in jars.Values) j.visible = false;
            for (int i = 0; i < state.shelf.Count; i++)
            {
                Jar j;
                if (!jars.TryGetValue(state.shelf[i].id, out j)) continue;
                float at = ColumnAt(i / 2), size = Mathf.Clamp01(Mathf.Min(at + 0.75f, Columns - 0.25f - at) / 0.6f);
                if (size <= 0f) continue;
                j.visible = true;
                float angle = FirstAngle + ColumnAngle * at;
                j.place.localPosition = CauldronModel.Around(angle, CauldronModel.ShelfAway, CauldronModel.ShelfAt[i % 2]);
                j.place.localRotation = Quaternion.Euler(0f, angle, 0f);
                size = Mathf.Max(0.02f, Ease(size));
                j.place.localScale = Vector3.one * size;
                // (its name stays on the wood as it grows)
                j.tag.holder.localPosition = new Vector3(0f, NameUp[i % 2], (CauldronModel.ShelfBack - 0.0003f) / size);
                PotionState.Kind k = j.kind;
                j.needed = Needed(k.id) > 0;
                // (what's in the pot already isn't asked for any more)
                bool wants = Needed(k.id) > k.inPot && k.Left > 0;
                j.there = Mathf.MoveTowards(j.there, k.Left > 0 ? 1f : 0f, k.Left > 0 ? dt / 0.15f : 1f);
                bool standing = j.there > 0f;
                if (j.plate.there != standing) { j.plate.there = standing; j.plate.body.gameObject.SetActive(standing); }
                if (standing) j.item.localScale = Vector3.one * k.Art.Scale * Mathf.Lerp(0.6f, 1f, j.there);
                if (j.shine.activeSelf != wants) j.shine.SetActive(wants);
                bool lit = wants || laserStone == j.plate || laserStone == j.tag || j.plate.finger >= 0 || Reached(j);
                if (lit != j.lit) { j.lit = lit; j.look.sharedMaterial = lit ? k.Art.lit : k.Art.material; }
                if (j.counted != k.Left)
                {
                    j.counted = k.Left;
                    j.count.sharedMesh = CountMesh(k.Left);
                }
            }
            foreach (Jar j in jars.Values) if (j.place.gameObject.activeSelf != j.visible) j.place.gameObject.SetActive(j.visible);
        }

        // A hand closing now would take it
        bool Reached(Jar j) { return reaches[0].what == Hold.Thing && reaches[0].jar == j || reaches[1].what == Hold.Thing && reaches[1].jar == j; }

        // Where a kind stands, in the space the pot is in (`transform`'s), how it's turned there and how large it is; one
        // that's out of view: at the end it's past
        void PlaceOf(PotionState.Kind kind, out Vector3 at, out Quaternion turned, out float size)
        {
            CauldronModel.Art art = kind.Art;
            int i = Mathf.Max(0, state.shelf.IndexOf(kind));
            float column = ColumnAt(i / 2);
            if (Goes && column > (Columns + Round) / 2f - 1.5f) column = -1f;
            bool seen = column > -0.6f && column < Columns - 0.4f;
            float angle = FirstAngle + ColumnAngle * Mathf.Clamp(column, -0.6f, Columns - 0.4f);
            Vector3 there = CauldronModel.Around(angle, CauldronModel.ShelfAway, CauldronModel.ShelfAt[i % 2] + art.h * art.Scale / 2f + ItemUp);
            at = transform.InverseTransformPoint(room.TransformPoint(there));
            turned = room.localRotation * Quaternion.Euler(0f, angle + 10f, 0f);
            size = art.Scale * (seen ? 1f : 0.1f);
        }
    }
}
