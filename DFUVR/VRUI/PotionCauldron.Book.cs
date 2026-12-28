using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.MagicAndEffects;
using UnityEngine;

namespace DFUVR
{
    // The book of recipes. It stands in a nook of its own at the left end of the shelves, its spine to the player. Either hand
    // takes it by that, and keeps it in its palm there: out of the nook its covers open, it lies on the open hand, and both
    // turn to the eyes once, a little in front of where the hand really is. The page at the free hand lists all of the recipes, those the player has everything for ticked. A
    // fingertip on a line chooses that one, and the other page shows what it asks for, a box by each ticked once it's in the
    // pot: a touch puts it in, or takes it out again, and one under them puts in all of it. When there are more recipes than a page has room for, the free hand
    // turns the leaf with a swipe. Let go it shuts and goes back to its nook. Poked, or with the laser, it comes out and
    // opens by itself.
    partial class PotionCauldron
    {
        // What the pages' stones are for (Stone.step), and how many recipes there's room for on one
        const int InBook = 1, ListMost = 7, ListFrom = 21, ListHigh = 10;
        const int LeafWide = CauldronModel.BookPageWide, LeafHigh = CauldronModel.BookPageHigh;
        // How far in from a page's edges it's darkened (Stained), where nothing is written; where its last line is
        const int Edge = 7, LeafRight = LeafWide - Edge, FootAt = LeafHigh - 17;

        enum Reading { Shelved, Held, Out, Returns }
        Reading reading;
        // Which hand has it (or would): the list is on the other one's page
        int bookBy;
        // How far it's open, how long it has been where it is now, and from where it came there
        float bookOpen, bookSince, bookOpenFrom, bookLeaves;
        Vector3 bookFrom;
        Quaternion bookFromTurn;
        Transform book, bookSpine;
        readonly Transform[] halves = new Transform[2];
        readonly Stone[] leaves = new Stone[2];
        readonly PixelCanvas[] bareLeaves = new PixelCanvas[2];
        // On each page, only there while it's the list: its recipes, and the one before and after it
        readonly Stone[,] listed = new Stone[2, ListMost];
        readonly Stone[] listBack = new Stone[2], listOn = new Stone[2];
        // On each, while it's the other one: what the chosen recipe asks for
        readonly Stone[,] asked = new Stone[2, PotionState.Most];
        readonly Stone[] addAll = new Stone[2];
        Stone bookPlate;
        Material leather, gilt;
        static readonly Color Leather = new Color(0.62f, 1.22f, 0.76f);

        int ListSide { get { return 1 - bookBy; } }
        // It can be read, and pressed
        bool Reads { get { return bookOpen > 0.97f && leafAt < 0f && !leafWaits; } }

        protected override bool Usable(Stone s) { return base.Usable(s) && (s.step != InBook || Reads); }

        void MakeBook()
        {
            leather = NewMaterial("Leather", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            gilt = NewMaterial("Gilt", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leather.mainTexture = gilt.mainTexture = stoneMaterial.mainTexture;
            leather.color = Leather;
            gilt.color = new Color(1.75f, 1.22f, 0.48f);
            Material edges = Keep(new Material(letterMaterial) { name = "DFUVR Cauldron Book's Pages", color = new Color(0.86f, 0.79f, 0.61f) });
            book = Child("Book", shelves);
            for (int k = 0; k < 2; k++)
            {
                int own = k, side = k * 2 - 1;
                System.Func<float, float> rise = x => CauldronModel.BookPageZ(side * x + CauldronModel.BookWide / 2f);
                Transform half = halves[k] = Child("Half", book);
                AutomapHologram.MeshChild("Cover", half, Keep(CauldronModel.BookBoard(side)), leather).transform.localPosition = CauldronModel.BookBoardAt(side);
                AutomapHologram.MeshChild("Corners", half, Keep(CauldronModel.BookGold(side)), gilt);
                Vector3 middle = new Vector3(side * CauldronModel.BookWide / 2f, 0f, 0f);
                AutomapHologram.MeshChild("Pages", half, Keep(AltarModel.Pages(LeafWide, LeafHigh, Pixel, side, x => rise(x) + 0.0004f, CauldronModel.BookCover)), edges).transform.localPosition = middle;
                Stone page = leaves[k] = Make(side < 0 ? "Left Leaf" : "Right Leaf", half, LeafWide, LeafHigh, AltarModel.Page(LeafWide, LeafHigh, Pixel, side, rise, new Vector2(9f, 9f), 0.01f), () => PaintLeaf(own));
                page.holder.localPosition = middle;
                page.surface = rise;
                page.sheet = page.inked = true;
                page.dirty = true;
                page.step = InBook;
                page.parts = new List<Stone>();
                page.material.color = Color.white * 1.12f;
                // (it's written on as it's taken)
                page.key = () => reading == Reading.Shelved && page.painted != 0 ? page.keyShown : LeafKey(own);
                for (int i = 0; i < ListMost; i++)
                {
                    int line = i;
                    listed[k, i] = Line(page, "Recipe", () => ChooseListed(line), null);
                }
                for (int i = 0; i < PotionState.Most; i++)
                {
                    int line = i;
                    asked[k, i] = Line(page, "Ingredient", () => InOrOut(line), () => CanInOrOut(line));
                }
                addAll[k] = Line(page, "Add All", PutAllIn, CanPutAllIn);
                listBack[k] = Line(page, "Page Before", () => TurnLeaf(-1), () => listAt > 0);
                listOn[k] = Line(page, "Page After", () => TurnLeaf(1), () => listAt < ListPages - 1);
            }
            AutomapHologram.MeshChild("Stamp", halves[0], Keep(CauldronModel.BookStamp()), floatingLetters).transform.localPosition = CauldronModel.BookBoardAt(-1) + Vector3.forward * (CauldronModel.BookLeather + 0.0001f);
            bookSpine = Child("Spine", book);
            AutomapHologram.MeshChild("Leather", bookSpine, Keep(CauldronModel.BookSpine()), leather).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            AutomapHologram.MeshChild("Bands", bookSpine, Keep(CauldronModel.BookBands()), gilt);
            AutomapHologram.MeshChild("Title", bookSpine, Keep(CauldronModel.BookTitle()), floatingLetters).transform.localPosition = Vector3.forward * 0.0001f;
            MakeLeaf();

            // What's pressed on it as it stands there: its spine
            bookPlate = new Stone { w = Mathf.RoundToInt(CauldronModel.BookThick / Pixel), h = Mathf.RoundToInt(CauldronModel.BookTall / Pixel), travel = PressTravel, press = PokeBook };
            bookPlate.holder = Child("Book Plate", shelves);
            bookPlate.body = Child("Body", bookPlate.holder);
            stones.Add(bookPlate);
            Vector3 at;
            Quaternion turned;
            Nook(0f, out at, out turned);
            bookPlate.holder.localPosition = at + turned * Vector3.forward * (SpineShut + 0.0016f);
            bookPlate.holder.localRotation = turned * Quaternion.Euler(0f, 180f, 0f);
            ShelveBook();
        }

        void ShelveBook()
        {
            reading = Reading.Shelved;
            book.SetParent(shelves, false);
            book.localScale = Vector3.one;
            bookOpen = 0f;
            leafAt = -1f;
            leafWaits = false;
        }

        // ---- Where it is ----

        // How far behind its fold its spine is, shut and open; it leans on the nook's side, its spine a little out of it
        const float SpineShut = 0.0062f, SpineOpen = 0.0202f, BookLeans = 4f, SpineOut = 0.004f;

        // It comes out to a hand that reaches for it, for the fingers to get round it (0 to 1)
        const float ComesOut = 0.026f;
        float bookOffered;

        // In its nook, pushed so far in (the shelves' space)
        void Nook(float pushed, out Vector3 at, out Quaternion turned)
        {
            turned = Quaternion.Euler(0f, CauldronModel.NookAt + 180f, 0f) * Quaternion.Euler(0f, 0f, BookLeans);
            float lean = BookLeans * Mathf.Deg2Rad, high = CauldronModel.BookTall / 2f * Mathf.Cos(lean) + CauldronModel.BookThick / 2f * Mathf.Sin(lean) + 0.0004f;
            at = CauldronModel.Around(CauldronModel.NookAt, CauldronModel.NookNear + SpineShut - SpineOut + pushed, CauldronModel.NookFloor + high);
        }

        // Before the eyes, when it came out by itself, its list towards the main hand (the room's space)
        void ReadAt(out Vector3 at, out Quaternion turned)
        {
            at = new Vector3(bookBy == 0 ? -0.1f : 0.1f, -0.2f, 0.4f);
            turned = Quaternion.LookRotation(at) * Quaternion.Euler(0f, 0f, Mathf.Sin(clock * 0.9f) * 0.6f);
        }

        // Out by itself it goes back when nothing in it has been touched for so long, or soon after all that's asked for is in
        // the pot (seconds)
        const float ReadsFor = 25f, ReadyFor = 1.2f;

        // Out of its nook, by itself
        void PokeBook()
        {
            if (reading == Reading.Out) { ReturnBook(); return; }
            if (reading == Reading.Held) return;
            bookBy = VRControls.Dominant == VRHand.Right ? 0 : 1;
            OpenAtChosen();
            Leave(Reading.Out);
            bookLeaves = ReadsFor;
        }

        void ReturnBook() { if (reading != Reading.Shelved) Leave(Reading.Returns); }

        void Leave(Reading to)
        {
            if (book.parent != shelves)
            {
                book.SetParent(shelves, true);
                book.localScale = Vector3.one;
            }
            bookFrom = book.localPosition;
            bookFromTurn = book.localRotation;
            bookOpenFrom = bookOpen;
            bookSince = 0f;
            reading = to;
        }

        void OpenAtChosen()
        {
            if (reading != Reading.Shelved && reading != Reading.Returns) return;
            listAt = Mathf.Clamp(chosen / ListMost, 0, ListPages - 1);
        }

        // What a hand takes it by: its spine, as it stands there or with the book open before the eyes, and its covers' edges then
        const float BookReach = 0.03f;
        static readonly Bounds SpineBox = new Bounds(new Vector3(0f, 0f, SpineShut - 0.015f), new Vector3(CauldronModel.BookThick, CauldronModel.BookTall, 0.03f)),
            FootBox = new Bounds(new Vector3(0f, -0.045f, SpineOpen - 0.006f), new Vector3(0.05f, CauldronModel.BookTall - 0.09f, 0.012f));

        bool ReachesBook(Skin[] skin, Matrix4x4 hand, Vector3 pinch, ref float best)
        {
            if (reading == Reading.Held) return false;
            if (bookOpen < 0.5f) return Nearer(skin, hand, pinch, book, SpineBox, 0f, BookReach, ref best);
            bool any = Nearer(skin, hand, pinch, book, FootBox, 0f, BookReach, ref best);
            for (int side = -1; side <= 1; side += 2)
                any |= Nearer(skin, hand, pinch, book, new Bounds(new Vector3(side * (CauldronModel.BookWide + CauldronModel.BookOver / 2f), 0f, CauldronModel.BookCover), new Vector3(0.02f, CauldronModel.BookTall, 0.012f)), 0f, BookReach, ref best);
            return any;
        }

        // From its nook it turns in the hand and opens as that goes from the first of these to the second away from there. The
        // least that takes, and how long it takes to open and is on its way by itself (seconds)
        const float PullsFrom = 0.03f, PullsTo = 0.17f, PullTime = 0.12f, OpenTime = 0.32f, BookFlies = 0.6f;
        // How long it takes out of the air into the hand (seconds)
        const float IntoPalm = 0.25f;
        // How far it's out of its nook so, and where the hand took it there (the shelves' space); null: it was out already
        float bookPulled;
        Vector3? bookTaken;

        // Shut, the hand has it round its spine. Open, it lies on the open hand, its spine along the palm and the fingers and its
        // pages up out of that. How far its head leans from along the fingers to the thumb's side so (degrees), where on
        // its spine the hand can have it, from its middle, shut and open (its foot stays off the wrist); and what it lies on, the heel
        // of the hand and the fingertips: how steep that is to the hand's own axis (degrees), and where it's over the palm's
        // middle (the hand model's space, a right hand; metres)
        const float ShutLeans = 32f, OpenLeans = 18f, GripLow = -0.065f, GripHigh = 0.03f, LiesHigh = -0.03f, PalmSlope = 17.7f;
        static readonly Vector3 PalmAt = new Vector3(0.0045f, -0.002f, -0.068f);

        Vector3 shutAt, openAt;
        Quaternion shutTurned, openTurned;

        static Vector3 OfHand(Vector3 v, bool right) { return right ? v : new Vector3(-v.x, v.y, v.z); }

        static Quaternion InPalm(float leans, float slope, bool right)
        {
            float a = leans * Mathf.Deg2Rad, b = slope * Mathf.Deg2Rad;
            Vector3 up = new Vector3(-Mathf.Sin(b) * Mathf.Cos(a), Mathf.Sin(a), -Mathf.Cos(b) * Mathf.Cos(a)), front = new Vector3(Mathf.Cos(b), 0f, -Mathf.Sin(b));
            return Quaternion.LookRotation(-OfHand(front, right), OfHand(up, right));
        }

        // The hand closes round its spine there
        void GraspSpine(int h, float along)
        {
            bool right = h == 1;
            Quaternion hand = Quaternion.AngleAxis(90f - ShutLeans, Vector3.right);
            Vector3 palm;
            HandSkeleton.CloseRound((VRHand)h, ref hand, CauldronModel.BookThick, out palm);
            shutTurned = InPalm(ShutLeans, 0f, right);
            shutAt = palm - shutTurned * new Vector3(0f, Mathf.Clamp(along, GripLow, GripHigh), SpineShut);
            openTurned = InPalm(OpenLeans, PalmSlope, right);
            openAt = OfHand(PalmAt, right) - openTurned * new Vector3(0f, Mathf.Clamp(along, GripLow, LiesHigh), SpineOpen);
        }

        // How it is in the hand, so far open (from the hand's tracked transform). False without the hand model
        bool InHand(int h, float open, out Vector3 at, out Quaternion turned)
        {
            Vector3 position;
            Quaternion rotation;
            bool right, known = HandSkeleton.TryGetGlove((VRHand)h, out position, out rotation, out right);
            at = position + rotation * Vector3.Lerp(shutAt, openAt, open);
            turned = rotation * Quaternion.Slerp(shutTurned, openTurned, open);
            return known;
        }

        // As it opens it turns to the eyes, however the hand is held, as nobody can turn their wrist that far, and the drawn hand
        // is turned with it, about its palm (HandContact). It also comes nearer to them than the hand really is: that has its
        // controller in a fist, which would stand out through the pages where the other one has to touch them. Once it's open
        // and the hand has come to rest it stays as it is in that, and goes and turns with it (seconds; metres and degrees
        // a second)
        const float FacesRate = 11f, FacesFor = 2f, RestsFor = 0.2f, RestMoves = 0.12f, RestTurns = 45f;
        bool bookFaces;
        float bookRested, bookFacing;
        Vector3 handWas;
        Quaternion handWasTurned;
        // How far round and where the drawn hand is from the tracked one so (its space)
        Quaternion bookTurn = Quaternion.identity;
        Vector3 bookShift;

        // How much nearer (metres; a temporary Debug setting)
        static float bookNearer = 0.08f;
        internal static string BookNearerName { get { return Mathf.RoundToInt(bookNearer * 100f) + " cm"; } }

        internal static void StepBookNearer(int step)
        {
            bookNearer = Mathf.Clamp(Mathf.Round(bookNearer * 100f) + step, -10f, 20f) / 100f;
            if (instance != null && instance.reading == Reading.Held) instance.FaceEyes();
        }

        void FaceEyes()
        {
            bookFaces = true;
            bookRested = bookFacing = 0f;
        }

        // The middle of the palm, from the hand's tracked transform
        static bool PalmOf(int h, out Vector3 palm)
        {
            Vector3 position;
            Quaternion rotation;
            bool right, known = HandSkeleton.TryGetGlove((VRHand)h, out position, out rotation, out right);
            palm = known ? position + rotation * OfHand(PalmAt, right) : Vector3.zero;
            return known;
        }

        // turned: how it lies in the drawn hand now
        void TurnToEyes(Quaternion turned, float dt)
        {
            if (!bookFaces) return;
            Transform tracked = HandSkeleton.Tracked((VRHand)bookBy), eyes = Var.VRCamera.transform;
            Vector3 way = (book.position - eyes.position).normalized, up = transform.up, palm;
            // (looking straight down at it its head is away from the player)
            up += Vector3.ProjectOnPlane(eyes.forward + eyes.up, up).normalized * Mathf.InverseLerp(0.6f, 1f, Mathf.Abs(Vector3.Dot(way, up)));
            float by = 1f - Mathf.Exp(-dt * FacesRate);
            Quaternion now = Quaternion.Slerp(tracked.rotation * bookTurn * turned, Quaternion.LookRotation(way, up), by);
            bookTurn = Quaternion.Normalize(Quaternion.Inverse(tracked.rotation) * now * Quaternion.Inverse(turned));
            PalmOf(bookBy, out palm);
            bookShift = Vector3.Lerp(bookShift, tracked.InverseTransformDirection((eyes.position - tracked.TransformPoint(palm)).normalized) * bookNearer, by);

            // Until the hand has brought it to where it's read
            Vector3 hand = transform.InverseTransformPoint(tracked.position);
            Quaternion handTurned = Quaternion.Inverse(transform.rotation) * tracked.rotation;
            bool rests = bookSince >= OpenTime && (hand - handWas).magnitude < RestMoves * dt && Quaternion.Angle(handTurned, handWasTurned) < RestTurns * dt;
            handWas = hand;
            handWasTurned = handTurned;
            bookRested = rests ? bookRested + dt : 0f;
            bookFacing += dt;
            if (bookRested >= RestsFor || bookFacing >= OpenTime + FacesFor) bookFaces = false;
        }

        // How far round from the tracked hand this one is drawn, and where (both in its tracked transform), with what lies on it
        // facing the eyes (PanelStandIn)
        internal static bool TryTurn(VRHand hand, out Quaternion turn, out Vector3 at)
        {
            turn = Quaternion.identity;
            at = Vector3.zero;
            if (instance == null || instance.reading != Reading.Held || instance.bookBy != (int)hand || !HandOn(hand)) return false;
            Vector3 palm;
            turn = instance.bookTurn;
            if (!PalmOf((int)hand, out palm)) return false;
            at = palm - turn * palm + instance.bookShift;
            return true;
        }

        // The hand opens as its covers do
        bool OnPalm { get { return reading == Reading.Held && bookOpen > 0.25f; } }

        void TakeBook(int h)
        {
            Transform tracked = HandSkeleton.Tracked((VRHand)h);
            Vector3 pinch = book.InverseTransformPoint(tracked.TransformPoint(PinchLocal((VRHand)h)));
            bookBy = h;
            OpenAtChosen();
            bookTaken = reading == Reading.Shelved ? shelves.InverseTransformPoint(tracked.position) : (Vector3?)null;
            reading = Reading.Held;
            bookPulled = bookSince = 0f;
            bookOpenFrom = bookOpen;
            bookTurn = Quaternion.identity;
            bookShift = Vector3.zero;
            FaceEyes();
            PutInHand(book, h);
            GraspSpine(h, pinch.y);
        }

        void MoveBook(bool use, float dt)
        {
            Vector3 nook;
            Quaternion stands;
            bool offered = reading == Reading.Shelved && (reaches[0].what == Hold.Book && !points[0] || reaches[1].what == Hold.Book && !points[1]);
            bookOffered = Mathf.MoveTowards(bookOffered, offered ? 1f : 0f, dt / 0.16f);
            Nook(reading == Reading.Shelved ? bookPlate.depth - ComesOut * Ease(bookOffered) : 0f, out nook, out stands);
            // (in a hand it's how long it has been opening)
            if (reading != Reading.Held) bookSince += dt;
            switch (reading)
            {
                case Reading.Shelved:
                    bookOpen = 0f;
                    book.localPosition = nook;
                    book.localRotation = stands;
                    break;
                case Reading.Held:
                {
                    float pulled = bookTaken.HasValue ? Mathf.InverseLerp(PullsFrom, PullsTo, (shelves.InverseTransformPoint(HandSkeleton.Tracked((VRHand)bookBy).position) - bookTaken.Value).magnitude) : 1f;
                    bookPulled = Mathf.MoveTowards(bookPulled, Mathf.Max(bookPulled, pulled), dt / (bookTaken.HasValue ? PullTime : IntoPalm));
                    if (bookPulled >= 1f)
                    {
                        if (bookSince <= 0f && bookOpen < 0.5f) Sound(SoundClips.PageTurn);
                        bookSince += dt;
                    }
                    bookOpen = Mathf.Lerp(bookOpenFrom, 1f, Ease(bookSince / OpenTime));
                    Quaternion turned;
                    Vector3 at;
                    bool known = InHand(bookBy, bookOpen, out at, out turned);
                    // (without the hand model it's before the controller, which isn't turned with it)
                    if (!known)
                    {
                        turned = Quaternion.Euler(-40f, 0f, 0f);
                        at = PinchLocal((VRHand)bookBy) + bookShift;
                    }
                    // (straight out of its nook first)
                    float e = Ease(Mathf.InverseLerp(0.25f, 1f, bookPulled));
                    turned = Quaternion.Slerp(fists[bookBy].fromTurn, turned, e);
                    if (bookPulled >= 1f || !bookTaken.HasValue) TurnToEyes(turned, dt);
                    book.localPosition = Vector3.Lerp(fists[bookBy].from, at, e);
                    book.localRotation = known ? turned : bookTurn * turned;
                    break;
                }
                default:
                {
                    // Out of the nook and into it straight, in a bow
                    bool goes = reading == Reading.Returns;
                    float t = Mathf.Clamp01(bookSince / BookFlies), e = Ease(t);
                    Vector3 to = nook, before = nook + stands * Vector3.forward * 0.24f;
                    Quaternion turned = stands;
                    if (!goes) ReadAt(out to, out turned);
                    book.localPosition = Vector3.Lerp(Vector3.Lerp(bookFrom, before, e), Vector3.Lerp(before, to, e), e);
                    book.localRotation = Quaternion.Slerp(bookFromTurn, turned, goes ? Ease(t / 0.65f) : Ease((t - 0.3f) / 0.7f));
                    bookOpen = goes ? Mathf.Lerp(bookOpenFrom, 0f, Ease(t / 0.55f)) : Mathf.Lerp(bookOpenFrom, 1f, Ease((t - 0.45f) / 0.55f));
                    if (goes && t >= 1f) ShelveBook();
                    if (goes || t < 1f) break;
                    if (state.ready != null && state.ready == Chosen) bookLeaves = Mathf.Min(bookLeaves, ReadyFor);
                    // (not from under a finger)
                    foreach (Stone s in stones) if (s.step == InBook && (s.finger >= 0 || s == laserStone)) bookLeaves = Mathf.Max(bookLeaves, 1.5f);
                    bookLeaves -= dt;
                    if (bookLeaves <= 0f) ReturnBook();
                    break;
                }
            }
            for (int k = 0; k < 2; k++)
            {
                halves[k].localPosition = HalfAt(k, bookOpen);
                halves[k].localRotation = HalfTurn(k, bookOpen);
            }
            bookSpine.localPosition = Vector3.forward * Mathf.Lerp(SpineShut, SpineOpen, bookOpen);
            bool pointed = reading == Reading.Shelved && (laserStone == bookPlate || bookPlate.finger >= 0) || reading != Reading.Held && (reaches[0].what == Hold.Book || reaches[1].what == Hold.Book);
            leather.color = Leather * (pointed ? 1.6f : 1f);
            bookPlate.there = reading == Reading.Shelved || reading == Reading.Out;
            PlaceListed();
            MoveLeaf(dt);
            if (use) Swipes();
        }

        // Each half about the fold: shut they stand on their edges, the pages to each other
        static Quaternion HalfTurn(int k, float open) { return Quaternion.Euler(0f, (k * 2 - 1) * 90f * (1f - open), 0f); }
        static Vector3 HalfAt(int k, float open) { return Vector3.right * ((k * 2 - 1) * CauldronModel.BookGap * (1f - open)); }

        // ---- What's written in it ----

        // Which page of the list it's open at
        int listAt;
        int ListPages { get { return Mathf.Max(1, (state.recipes.Count + ListMost - 1) / ListMost); } }

        int LeafKey(int k)
        {
            unchecked
            {
                int hash = (state.recipesHash * 31 + chosen) * 31 + bookBy;
                if (k != ListSide) return Written((hash * 31 + Carried()) * 31 + state.potHash + 77);
                hash = hash * 31 + listAt;
                for (int i = 0; i < ListMost && listAt * ListMost + i < state.recipes.Count; i++) hash = hash * 2 + (Has(state, state.recipes[listAt * ListMost + i]) ? 1 : 0);
                return Written(hash);
            }
        }

        // Which of what's asked for the player has
        int Carried()
        {
            int bits = 0;
            foreach (int id in PotionState.Needs(Chosen))
            {
                PotionState.Kind k = state.KindOf(id);
                bits = bits * 2 + (k.count + k.inPot > 0 ? 1 : 0);
            }
            return bits;
        }

        PixelCanvas PaintLeaf(int k)
        {
            if (bareLeaves[k] == null) bareLeaves[k] = Stained(k);
            var c = new PixelCanvas(LeafWide, LeafHigh);
            c.Copy(bareLeaves[k]);
            if (k == ListSide) PaintList(c);
            else PaintChosen(c);
            return c;
        }

        // A page that has lain about where potions are made: parchment gone grey, darker round its edges, with what was spilled
        // on it
        static PixelCanvas Stained(int k)
        {
            int seed = 3 + k;
            var c = new PixelCanvas(LeafWide, LeafHigh);
            c.Parchment(new RectInt(0, 0, LeafWide, LeafHigh));
            // (the spills at its edges too, clear of the writing)
            float outer = k == 0 ? 2f : LeafWide - 3f, inner = LeafWide - 1f - outer;
            Vector3[] spills = { new Vector3(outer, 106f, 9f), new Vector3(inner, 8f, 7f), new Vector3(outer, 52f, 6f) };
            Color[] tints = { new Color(0.8f, 0.92f, 0.62f), new Color(0.93f, 0.74f, 0.62f), new Color(0.8f, 0.78f, 0.9f) };
            for (int y = 0; y < LeafHigh; y++)
                for (int x = 0; x < LeafWide; x++)
                {
                    Color p = c.Get(x, y);
                    float grey = p.grayscale, edge = Mathf.Min(Mathf.Min(x, LeafWide - 1 - x), Mathf.Min(y, LeafHigh - 1 - y));
                    p = Color.Lerp(p, new Color(grey * 1.02f, grey, grey * 0.86f), 0.42f) * Mathf.Lerp(0.72f, 1f, Mathf.Clamp01((edge + 3f * Mathf.PerlinNoise(x * 0.13f + seed, y * 0.13f)) / Edge));
                    for (int i = 0; i < spills.Length; i++)
                    {
                        float far = (new Vector2(x, y) - (Vector2)spills[i]).magnitude + 3f * Mathf.PerlinNoise(x * 0.2f + i * 9f, y * 0.2f + seed), wide = spills[i].z;
                        if (far < wide) p = Color.Lerp(p, p * tints[i], far > wide - 1.6f ? 0.9f : 0.4f);
                    }
                    p.a = 1f;
                    c.Set(x, y, p);
                }
            return c;
        }

        static readonly Color32 TickInk = new Color32(34, 92, 30, 255), Gilded = new Color32(255, 214, 96, 255), Lacking = new Color32(122, 92, 56, 255);

        static void Tick(PixelCanvas c, int x, int y)
        {
            int[] up = { 3, 4, 5, 4, 3, 2, 1 };
            for (int i = 0; i < up.Length; i++)
                for (int k = 0; k < 2; k++) c.Set(x + i, y + up[i] + k, TickInk);
        }

        static RectInt ListedAt(int i) { return new RectInt(2, ListFrom + ListHigh * i, LeafWide - 4, ListHigh); }

        void PaintList(PixelCanvas c)
        {
            int count = state.recipes.Count, from = listAt * ListMost;
            BookArt.Centred(c, LeafWide / 2, 7, count == 0 ? "No Recipes" : count == 1 ? "1 Recipe" : count + " Recipes", BookArt.Red);
            BookArt.Rule(c, 9, 17, LeafWide - 18, BookArt.Ink);
            for (int i = 0; i < ListMost && from + i < count; i++)
            {
                RectInt r = ListedAt(i);
                bool on = from + i == chosen, can = Has(state, state.recipes[from + i]);
                if (on)
                    for (int y = r.y; y < r.yMax; y++)
                        for (int x = Edge; x < LeafRight; x++) c.Set(x, y, Color32.Lerp(c.Get(x, y), Gilded, 0.42f));
                if (can) Tick(c, Edge, r.y + 1);
                c.Inscribe(Edge + 8, r.y + 2, PixelCanvas.Fit(state.recipes[from + i].DisplayName, LeafRight - Edge - 8), on ? BookArt.Red : can ? BookArt.Ink : Lacking);
            }
            if (ListPages < 2) return;
            // Which page of them, between an arrow to touch for the one before and after
            BookArt.Centred(c, LeafWide / 2, FootAt, listAt + 1 + " of " + ListPages, BookArt.Soft);
            if (listAt > 0) BookArt.InkArrow(c, Edge, FootAt - 1, true, BookArt.Red);
            if (listAt < ListPages - 1) BookArt.InkArrow(c, LeafRight - BookArt.InkArrowWide, FootAt - 1, false, BookArt.Red);
        }

        static readonly RectInt BackAt = new RectInt(2, FootAt - 4, 26, 15), OnAt = new RectInt(LeafWide - 28, FootAt - 4, 26, 15);

        void PaintChosen(PixelCanvas c)
        {
            PotionRecipe r = Chosen;
            if (r == null)
            {
                string[] hint = PixelCanvas.Wrap(state.recipes.Count == 0 ? "You carry none. Mix what you like." : "Touch a recipe to see what it asks for.", LeafWide - 20, 8);
                for (int i = 0; i < hint.Length; i++) c.Inscribe(10, 24 + BookArt.Line * i, hint[i], BookArt.Soft);
                return;
            }
            BookArt.Centred(c, LeafWide / 2, 7, PixelCanvas.Fit(r.DisplayName, LeafRight - Edge), BookArt.Red);
            BookArt.Rule(c, 9, 17, LeafWide - 18, BookArt.Ink);
            int[] ids = PotionState.Needs(r);
            bool more = false;
            int high = AskedHigh(ids.Length), box = Mathf.Min(16, high - 1), left = Edge + 3 + box, room = LeafRight - 10 - left;
            for (int i = 0; i < ids.Length; i++)
            {
                PotionState.Kind k = state.KindOf(ids[i]);
                bool here = k.inPot > Before(ids, i), has = here || k.count > 0;
                more |= has && !here;
                int y = ListFrom + high * i;
                CauldronModel.Small(c, Edge, y + (high - box) / 2, box, k.Art, !has, true);
                string[] lines = high >= 17 ? PixelCanvas.Wrap(k.name, room, 2) : new[] { k.name };
                for (int n = 0; n < lines.Length; n++) c.Inscribe(left, y + (high - 8 * lines.Length) / 2 + 8 * n + 1, PixelCanvas.Fit(lines[n], room), here ? TickInk : has ? BookArt.Ink : Lacking);
                // A box to touch, ticked once it's in the pot
                if (!has) continue;
                var tick = new RectInt(LeafRight - 9, y + (high - 9) / 2, 9, 9);
                for (int by = 1; by < 8; by++)
                    for (int bx = 1; bx < 8; bx++) c.Set(tick.x + bx, tick.y + by, Color32.Lerp(c.Get(tick.x + bx, tick.y + by), new Color32(255, 246, 214, 255), 0.45f));
                BookArt.Frame(c, tick, BookArt.Soft);
                if (here) Tick(c, tick.x + 2, tick.y - 1);
            }
            // All of it at once, under them, by the fold, where the other hand comes from
            bool all = AllIn();
            string say = all ? "All In" : "Add All", which = chosen + 1 + " of " + state.recipes.Count;
            int wide = PixelCanvas.Width(say) + (all ? 9 : 4), at = bookBy == 1 ? Edge : LeafRight - wide;
            if (all)
            {
                Tick(c, at, FootAt - 1);
                c.Inscribe(at + 9, FootAt, say, TickInk);
            }
            else
            {
                Color32 ink = more || AllHad() ? BookArt.Red : Lacking;
                c.Inscribe(at + 2, FootAt, say, ink);
                BookArt.Flourish(c, at, FootAt + 7, wide, ink);
            }
            c.Inscribe(bookBy == 1 ? LeafRight - PixelCanvas.Width(which) : Edge, FootAt, which, BookArt.Soft);
        }

        RectInt AddAllAt { get { return new RectInt(bookBy == 1 ? 3 : LeafWide - 47, FootAt - 3, 44, 16); } }

        // How high each of so many ingredients' lines is
        static int AskedHigh(int lines) { return Mathf.Min(19, 70 / Mathf.Max(1, lines)); }

        void PlaceListed()
        {
            int from = listAt * ListMost, count = state.recipes.Count, needed = PotionState.Needs(Chosen).Length, high = AskedHigh(needed);
            for (int k = 0; k < 2; k++)
            {
                bool list = k == ListSide;
                for (int i = 0; i < ListMost; i++) Put(listed[k, i], leaves[k], ListedAt(i), list && from + i < count);
                for (int i = 0; i < PotionState.Most; i++) Put(asked[k, i], leaves[k], new RectInt(2, ListFrom + high * i, LeafWide - 4, high), !list && i < needed);
                Put(addAll[k], leaves[k], AddAllAt, !list && needed > 0);
                Put(listBack[k], leaves[k], BackAt, list && listAt > 0);
                Put(listOn[k], leaves[k], OnAt, list && listAt < ListPages - 1);
            }
        }

        void ChooseListed(int line)
        {
            Choose(listAt * ListMost + line);
            bookLeaves = ReadsFor;
        }

        // ---- What it asks for ----

        // How many of that kind are on their way into the pot
        int Coming(int id)
        {
            int n = 0;
            foreach (Loose l in loose) if (l.kind.id == id && (l.state == Loose.State.ToPot || l.state == Loose.State.Falls && l.lands)) n++;
            return n;
        }

        // How many of the lines before it ask for the same
        static int Before(int[] ids, int line)
        {
            int n = 0;
            for (int i = 0; i < line; i++) if (ids[i] == ids[line]) n++;
            return n;
        }

        // (a line that isn't gives a little and knocks: the player hasn't got it)
        bool CanInOrOut(int line)
        {
            int[] ids = PotionState.Needs(Chosen);
            if (line >= ids.Length || selfStir >= 0f) return false;
            PotionState.Kind k = state.KindOf(ids[line]);
            int before = Before(ids, line);
            return k.inPot > before || k.inPot + Coming(k.id) <= before && k.Left > 0 && Room > 0;
        }

        void InOrOut(int line)
        {
            if (!CanInOrOut(line)) return;
            bookLeaves = ReadsFor;
            int[] ids = PotionState.Needs(Chosen);
            PotionState.Kind k = state.KindOf(ids[line]);
            if (k.inPot <= Before(ids, line)) { SendIn(k, 0f); return; }
            Afloat f = floating.FindLast(o => o.gone <= 0f && o.kind == k);
            if (f != null) SendBack(f, 0f);
        }

        // The pot holds just what it asks for
        bool AllIn()
        {
            foreach (KeyValuePair<int, int> n in needs) if (state.KindOf(n.Key).inPot != n.Value) return false;
            foreach (Afloat f in floating) if (f.gone <= 0f && Needed(f.kind.id) == 0) return false;
            return needs.Count > 0;
        }

        bool AllHad()
        {
            foreach (KeyValuePair<int, int> n in needs)
            {
                PotionState.Kind k = state.KindOf(n.Key);
                if (k.inPot + k.count < n.Value) return false;
            }
            return true;
        }

        // There's something of it the player has that isn't in yet, or something else is in as well
        bool CanPutAllIn()
        {
            if (Chosen == null || selfStir >= 0f) return false;
            bool some = false, lacks = false, other = false;
            foreach (KeyValuePair<int, int> n in needs)
            {
                PotionState.Kind k = state.KindOf(n.Key);
                int coming = Coming(k.id);
                some |= k.inPot + coming < n.Value && k.Left > 0;
                lacks |= k.inPot + coming + k.Left < n.Value;
                other |= k.inPot > n.Value;
            }
            foreach (Afloat f in floating) other |= f.gone <= 0f && Needed(f.kind.id) == 0;
            return some || other && !lacks;
        }

        // What it asks for goes in, one after the other, as much of it as the player has; what doesn't belong in it comes out
        // first
        void PutAllIn()
        {
            if (!CanPutAllIn()) return;
            bookLeaves = ReadsFor;
            var kept = new Dictionary<int, int>();
            float wait = 0f;
            foreach (Afloat f in new List<Afloat>(floating))
            {
                if (f.gone > 0f) continue;
                int n;
                kept.TryGetValue(f.kind.id, out n);
                if (n < Needed(f.kind.id)) { kept[f.kind.id] = n + 1; continue; }
                SendBack(f, wait);
                wait += 0.08f;
            }
            foreach (KeyValuePair<int, int> need in needs)
            {
                PotionState.Kind k = state.KindOf(need.Key);
                int n;
                kept.TryGetValue(need.Key, out n);
                n += Coming(k.id);
                for (int left = k.Left; n < need.Value && left > 0; n++, left--)
                {
                    SendIn(k, wait);
                    wait += 0.14f;
                }
            }
        }

        // ---- Turning the leaf ----

        const float LeafTime = 0.42f;
        AltarModel.Leaf leaf;
        Transform leafFront, leafBack;
        Material leafFrontMaterial, leafBackMaterial;
        // The list as it was, while the leaf goes over
        RenderTexture oldList;
        float leafAt = -1f;
        bool leafWaits;
        int leafWay;

        void MakeLeaf()
        {
            leaf = new AltarModel.Leaf(CauldronModel.BookWide, CauldronModel.BookHigh, CauldronModel.BookPageZ);
            Keep(leaf.front);
            Keep(leaf.back);
            leafFrontMaterial = NewMaterial("Leaf", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leafBackMaterial = NewMaterial("Leaf", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leafFrontMaterial.color = leafBackMaterial.color = Color.white * 1.12f;
            leafFront = AutomapHologram.MeshChild("Leaf", book, leaf.front, leafFrontMaterial).transform;
            leafBack = AutomapHologram.MeshChild("Leaf", book, leaf.back, leafBackMaterial).transform;
            leafFront.gameObject.SetActive(false);
            leafBack.gameObject.SetActive(false);
        }

        void TurnLeaf(int way)
        {
            if (!Reads || listAt + way < 0 || listAt + way >= ListPages) return;
            Stone list = leaves[ListSide];
            if (oldList == null) oldList = Keep(new RenderTexture(LeafWide * DFArt.SmoothScale, LeafHigh * DFArt.SmoothScale, 0, RenderTextureFormat.ARGB32) { name = "DFUVR Old Leaf", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 });
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(list.material.mainTexture, oldList);
            RenderTexture.active = before;
            oldList.GenerateMips();
            listAt += way;
            leafWay = way;
            leafWaits = true;
            list.dirty = true;
        }

        // The page under it that's still to be covered shows the old list, and the leaf's far side the new one
        void MoveLeaf(float dt)
        {
            Stone list = leaves[ListSide], other = leaves[bookBy];
            if (leafWaits && !list.dirty && list.keyShown == list.key())
            {
                leafWaits = false;
                leafAt = 0f;
                Texture now = list.material.mainTexture;
                bool covers = ListSide == 1 != leafWay > 0;
                // (its front is the right page's, its back the left one's)
                Texture lists = covers ? now : oldList;
                leafFrontMaterial.mainTexture = ListSide == 1 ? lists : other.material.mainTexture;
                leafBackMaterial.mainTexture = ListSide == 1 ? other.material.mainTexture : lists;
                if (covers) list.material.mainTexture = oldList;
                Sound(SoundClips.PageTurn);
            }
            bool turning = leafAt >= 0f;
            if (turning)
            {
                leafAt += dt / LeafTime;
                if (leafAt >= 1f || reading == Reading.Returns || reading == Reading.Shelved)
                {
                    leafAt = -1f;
                    turning = false;
                    list.material.mainTexture = list.large != null && DFArt.SmoothOn ? (Texture)list.large : list.small;
                }
                else leaf.Turn(leafWay > 0 ? Ease(leafAt) : 1f - Ease(leafAt));
            }
            if (leafFront.gameObject.activeSelf == turning) return;
            leafFront.gameObject.SetActive(turning);
            leafBack.gameObject.SetActive(turning);
        }

        // Where each open hand was over the pages lately (the book's space, and when)
        readonly List<Vector4>[] turnings = { new List<Vector4>(), new List<Vector4>() };
        const float TurnsFrom = 0.05f, TurnsWithin = 0.35f;

        // An open hand's swipe across the pages turns the leaf that way
        void Swipes()
        {
            for (int h = 0; h < 2; h++)
            {
                List<Vector4> was = turnings[h];
                Vector3 tip;
                if (ListPages < 2 || !Reads || reading == Reading.Held && h == bookBy || VRControls.Grip((VRHand)h) || fists[h].what != Hold.None || !HandSkeleton.TryGetFingertip((VRHand)h, out tip))
                {
                    was.Clear();
                    continue;
                }
                Vector3 at = book.InverseTransformPoint(Vector3.Lerp(PhysicalClimbing.PalmPoint((VRHand)h), tip, 0.6f));
                if (Mathf.Abs(at.x) > CauldronModel.BookWide + 0.05f || Mathf.Abs(at.y) > CauldronModel.BookHigh / 2f + 0.05f || at.z < -0.09f || at.z > 0.05f)
                {
                    was.Clear();
                    continue;
                }
                was.RemoveAll(w => clock - w.w > TurnsWithin || w.w > clock);
                int found = was.FindIndex(w => Mathf.Abs(at.x - w.x) > TurnsFrom && Mathf.Abs(at.x - w.x) > 1.6f * new Vector2(at.y - w.y, at.z - w.z).magnitude);
                if (found < 0) { was.Add(new Vector4(at.x, at.y, at.z, clock)); continue; }
                int way = at.x < was[found].x ? 1 : -1;
                was.Clear();
                if (listAt + way < 0 || listAt + way >= ListPages) continue;
                VRControls.Haptic((VRHand)h, 0.015f, 0.25f);
                TurnLeaf(way);
            }
        }
    }
}
