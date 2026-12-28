using System.Collections.Generic;
using DaggerfallWorkshop.Game.MagicAndEffects;
using UnityEngine;

namespace DFUVR
{
    // The slate at the pot's right, in a frame of the shelves' oak, hung by a rope from a nail in the post at that end of
    // the shelves, like a picture: what's in the pot, and what it'll make when that's a recipe the player carries. There's
    // nothing but chalk on it, and no buttons: a fingertip on a line takes that out of the pot, and a hand that wipes it
    // empties the pot. It hangs loose, so a hand that knocks against it sets it swinging (Push).
    partial class PotionCauldron
    {
        const int PageWide = 108, PageHigh = 112, RowsFrom = 22, UnderHeading = 18;

        // It, and its lines: each thing in the pot
        Hung slate;
        readonly Stone[] held = new Stone[PotionState.Most];

        void MakeSlate()
        {
            rope = NewMaterial("Rope", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            rope.mainTexture = Keep(CauldronModel.Hemp());
            rope.color = Color.white * 1.15f;
            slate = Hang("In The Pot", 1, PaintPot);
            // (while it's being wiped it isn't written on)
            slate.page.key = () => slate.wiping ? slate.page.keyShown : Written(state.potHash * 31 + (state.shelf.Count == 0 ? 5 : 0) + (state.ready != null ? state.ready.GetHashCode() * 7 : 0) + said.GetHashCode());
            for (int i = 0; i < PotionState.Most; i++)
            {
                int own = i;
                held[i] = Line(slate.page, "Line", () => TakeOut(own), () => !slate.wiping);
            }
        }

        static int Written(int what) { return 1 + what * 2; }

        // A part of a slate or a page that's touched by itself (Put places it): there's nothing of its own to see
        const float TouchTravel = 0.0014f;

        Stone Line(Stone page, string name, System.Action press, System.Func<bool> live)
        {
            var s = new Stone { travel = TouchTravel, press = press, live = live, step = page.step };
            s.holder = Child(name, page.body);
            s.body = Child("Body", s.holder);
            page.parts.Add(s);
            stones.Add(s);
            return s;
        }

        static void Put(Stone line, Stone page, RectInt r, bool there)
        {
            line.there = there;
            if (!there && line.w > 0) return;
            Vector3 at = On(page.w, page.h, r, 0f);
            at.z = page.surface(at.x) - 0.0002f;
            if (line.w == r.width && line.h == r.height && line.holder.localPosition == at) return;
            line.w = r.width;
            line.h = r.height;
            line.holder.localPosition = at;
            // (as a page of the book is bent there)
            line.surface = x => page.surface(at.x + x) - page.surface(at.x);
        }

        // ---- Hanging ----

        // How far under the nail a slate's top is, how far apart the rope's knots in it are, and how far its foot comes towards
        // the player, to face them more
        const float RopeHigh = 0.052f, KnotsApart = 0.152f, PageLeans = 12f;
        Material rope;

        Hung Hang(string name, int side, System.Action<ChalkSheet> write)
        {
            int seed = Seed(name);
            // (the slate is the same each time it's written on)
            PixelCanvas bare = null;
            var hung = new Hung { nail = Child(name + " Nail", shelves) };
            hung.nail.localPosition = CauldronModel.Around(side * CauldronModel.NailAt, CauldronModel.NailAway, CauldronModel.NailUp);
            hung.nail.localRotation = Quaternion.Euler(0f, side * CauldronModel.NailAt, 0f);
            AutomapHologram.MeshChild("Nail", hung.nail, Keep(CauldronModel.Nail()), brass);
            hung.swings = Child("Swings", hung.nail);
            hung.swings.localPosition = new Vector3(0f, 0.0015f, -0.001f);
            Stone page = Make(name, hung.swings, PageWide, PageHigh, CauldronModel.Slate(PageWide, PageHigh), () =>
            {
                if (bare == null)
                {
                    ChalkArt.Face(bare = new PixelCanvas(PageWide, PageHigh), seed);
                    hung.bare = Keep(new Texture2D(PageWide, PageHigh, TextureFormat.ARGB32, false) { name = "DFUVR Bare Slate", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
                    hung.bare.SetPixels32(bare.flat);
                    hung.bare.Apply(false, true);
                }
                var c = new PixelCanvas(PageWide, PageHigh);
                c.Copy(bare);
                write(new ChalkSheet(c, seed));
                return c;
            });
            hung.page = page;
            page.parts = new List<Stone>();
            page.dirty = true;
            page.material.color = Color.white * FloatingLight;
            const int Bar = CauldronModel.FrameBar, Wide = PageWide + 2 * Bar;
            Quaternion leans = Quaternion.Euler(PageLeans, 0f, 0f);
            float top = (PageHigh + Bar) / 2f * Pixel;
            page.holder.localRotation = leans;
            page.holder.localPosition = Vector3.down * RopeHigh - leans * Vector3.up * top;
            AutomapHologram.MeshChild("Frame", page.body, Keep(CauldronModel.Frame(PageWide, PageHigh)), wood);
            Vector3 knot = page.holder.localPosition + leans * new Vector3(0f, top, -CauldronModel.FrameFront - 0.0012f), half = Vector3.right * KnotsApart / 2f;
            AutomapHologram.MeshChild("Rope", hung.swings, Keep(CauldronModel.Rope(knot - half, knot + half)), rope);
            // Fingers stop at the frame too
            Solid(page, new RectInt(-Bar, -Bar, Wide, Bar), CauldronModel.FrameFront);
            Solid(page, new RectInt(-Bar, 0, Bar, PageHigh), CauldronModel.FrameFront);
            Solid(page, new RectInt(PageWide, 0, Bar, PageHigh), CauldronModel.FrameFront);
            Solid(page, new RectInt(-Bar, PageHigh, Wide, Bar), CauldronModel.FrameFront);
            return hung;
        }

        // Part of a page's frame, so far in front of its slate: nothing to press, but a finger stops at it
        void Solid(Stone page, RectInt r, float front)
        {
            var s = new Stone { w = r.width, h = r.height, there = true };
            s.holder = Child("Solid", page.body);
            s.holder.localPosition = On(page.w, page.h, r, -front);
            s.body = Child("Body", s.holder);
            stones.Add(s);
        }

        // How a slate swings: about its nail with its foot to and from the player, round about its rope, and askew. How fast it
        // does each (a second), how soon that's over, how far it goes at most (degrees), and how readily a hand turns it so; and
        // how far under its nail its weight is
        static readonly Vector3 SwingFast = new Vector3(6.6f, 4.6f, 5.4f), SwingEnds = new Vector3(1.3f, 1.1f, 2.6f), MostSwing = new Vector3(34f, 40f, 16f), SwingEasily = new Vector3(1f, 1.5f, 0.9f);
        const float SwingLong = 0.17f, FastestSwing = 420f;
        // It gives a little under a fingertip
        const float TouchGives = 1.4f;

        class Hung
        {
            public Transform nail, swings;
            public Stone page;
            // Its picture with nothing written on it
            public Texture2D bare;
            // Turned so far (degrees; x: its foot towards the player), and how fast it goes
            public Vector3 angle, speed;
            // Where its nail was, and how fast that went
            public Vector3 was, went;
            public bool known;
            public readonly Contact[] hands = { new Contact(), new Contact() };
            // It's being wiped: which parts of it a hand has been over and how far that has gone, and how long ago it left; and
            // once that's enough, how long ago that was
            public bool wiping;
            public readonly bool[] over = new bool[Squares * Squares];
            public float slid, left, cleaned = -1f;
        }

        // A hand on it
        class Contact
        {
            // It's on it, and pushes it that way (the slate's space); or it has gone through it
            public bool on, through;
            public Vector3 way;
            // How the hand was to it last, and where to its nail, which doesn't swing
            public Matrix4x4 last;
            public Vector3 spot;
            public bool known;
            // It's laid on its front, not knocked against it (an open hand, or a fist that goes along it); and what of the slate it
            // lay on then (the canvas's pixels)
            public bool lies, wipes;
            public Rect flat;
            public Vector2 at;
            public float tick;
            // It came fast, which knocks the slate away, and how long it has been on it. How far into its face it is otherwise
            // (metres of the game's world), which the drawn hand is held back by, and which way
            public bool knocks, along;
            public float since, rest;
            public Vector3 front;
        }

        void MoveSlate(float dt)
        {
            Swing(slate, dt);
            // Where its lines are now
            int inPot = state.pot.Count, high = High(inPot);
            for (int i = 0; i < PotionState.Most; i++) Put(held[i], slate.page, new RectInt(4, RowsFrom + high * i, PageWide - 8, high), i < inPot);
        }

        void Swing(Hung h, float dt)
        {
            if (dt <= 0f) return;
            Vector3 from = h.angle;
            // By its nail's going to and fro, as it comes out and as the pot is carried (the space it shares with the pot, so not
            // by the player's walking or turning)
            Vector3 now = transform.InverseTransformPoint(h.nail.position), goes = h.known ? (now - h.was) / dt : Vector3.zero, by = Vector3.zero;
            if (h.known) by = Quaternion.Inverse(h.nail.rotation) * transform.rotation * (goes - h.went) / dt;
            by = Vector3.ClampMagnitude(by, 6f) / SwingLong * Mathf.Rad2Deg;
            h.was = now;
            h.went = goes;
            h.known = true;
            // Nearly still while a finger is on it
            bool touched = h.page.finger >= 0;
            foreach (Stone s in h.page.parts) touched |= s.finger >= 0;
            var push = new Vector3(by.z, 0f, -by.x);
            for (int i = 0; i < 3; i++)
            {
                float rest = i == 0 && touched ? -TouchGives : 0f;
                h.speed[i] += (push[i] - SwingFast[i] * SwingFast[i] * (h.angle[i] - rest)) * dt;
                h.speed[i] *= Mathf.Exp(-dt * (touched ? 14f : 2f * SwingEnds[i]));
                h.angle[i] += h.speed[i] * dt;
            }
            bool pushed = false;
            for (int k = 0; k < 2; k++) pushed |= Push(h, k, dt);
            for (int i = 0; i < 3; i++)
            {
                // A hand takes it along, and it goes on as fast as that went, unless it's laid on it
                if (pushed) h.speed[i] = h.hands[0].lies || h.hands[1].lies ? 0f : Mathf.Clamp((h.angle[i] - from[i]) / dt * 0.85f, -FastestSwing, FastestSwing);
                if (Mathf.Abs(h.angle[i]) <= MostSwing[i]) continue;
                h.angle[i] = Mathf.Clamp(h.angle[i], -MostSwing[i], MostSwing[i]);
                h.speed[i] *= -0.2f;
            }
            h.swings.localRotation = Quaternion.Euler(h.angle.x, 0f, h.angle.z) * Quaternion.Euler(0f, h.angle.y, 0f);
            Wipe(h, dt);
        }

        // ---- Knocked by a hand ----

        // A hand is let through it when it has pushed this far past, or this far when it's laid on it: there's nothing there
        // for the real one to stop at. How fast an open one knocks it away rather than lying on it (metres a second), and for how
        // long (seconds). A fist only lies on it when it comes along it, this much faster than against it
        const float PushThrough = 0.075f, LiesThrough = 0.2f, KnockFast = 1.7f, KnockFor = 0.15f, FistAlong = 1.2f;

        // Turns it out of the way of a hand that isn't pointing, wherever on it that comes against: whether it does
        bool Push(Hung h, int hand, float dt)
        {
            Contact c = h.hands[hand];
            Vector3 position;
            Quaternion rotation;
            HandShape shape;
            Transform tracked = HandSkeleton.Tracked((VRHand)hand);
            bool was = c.on, lay = c.lies, wiped = c.wipes;
            c.on = c.wipes = false;
            c.rest = 0f;
            if (tracked == null || points[hand] || fists[hand].what == Hold.Book || grown < 1f || !HandSkeleton.TryGetShape((VRHand)hand, out position, out rotation, out shape))
            {
                c.known = c.lies = false;
                return false;
            }
            const float WideTo = (PageWide / 2f + CauldronModel.FrameBar) * Pixel, HighTo = (PageHigh / 2f + CauldronModel.FrameBar) * Pixel, Front = -0.003f, Back = CauldronModel.FrameBack;
            Matrix4x4 to = h.page.holder.worldToLocalMatrix * tracked.localToWorldMatrix * Matrix4x4.TRS(position, rotation, Vector3.one), before = c.known ? c.last : to;
            Vector3 middle = to.MultiplyPoint3x4(shape.centre), spot = h.nail.InverseTransformPoint(h.page.holder.TransformPoint(middle)), goes = c.known ? spot - c.spot : Vector3.zero;
            c.last = to;
            c.spot = spot;
            c.known = true;
            float near = shape.radius + 0.02f;
            if (Mathf.Abs(middle.x) > WideTo + near || Mathf.Abs(middle.y) > HighTo + near || middle.z < Front - near || middle.z > (c.lies ? LiesThrough : Back) + near)
            {
                c.through = c.lies = false;
                return false;
            }
            bool free = fists[hand].what == Hold.None, open = free && !VRControls.Grip((VRHand)hand), within = false;
            float deepest = 0f, weight = 0f;
            Vector3 at = Vector3.zero;
            Vector2 from = Vector2.one * float.MaxValue, until = -from, sum = Vector2.zero;
            int flat = 0;
            foreach (Vector3 p in shape.points)
            {
                Vector3 now = to.MultiplyPoint3x4(p);
                if (Mathf.Abs(now.x) > WideTo || Mathf.Abs(now.y) > HighTo) continue;
                if (free && now.z > Front - WipeNear)
                {
                    var on = new Vector2(now.x / Pixel + PageWide / 2f, PageHigh / 2f - now.y / Pixel);
                    from = Vector2.Min(from, on);
                    until = Vector2.Max(until, on);
                    sum += on;
                    flat++;
                }
                if (now.z < Front || now.z > Back) continue;
                if (!was && !within)
                {
                    // Which side of it it has come to: its front, its back, or an edge
                    Vector3 old = before.MultiplyPoint3x4(p);
                    if (old.z > Back) c.way = Vector3.back;
                    else if (old.z >= Front && Mathf.Abs(old.x) > WideTo) c.way = Vector3.left * Mathf.Sign(old.x);
                    else if (old.z >= Front && Mathf.Abs(old.y) > HighTo) c.way = Vector3.down * Mathf.Sign(old.y);
                    else c.way = Vector3.forward;
                }
                within = true;
            }
            // How far past that side its skin is, and where most of it
            if (was || within)
                foreach (Vector3 p in shape.points)
                {
                    Vector3 now = to.MultiplyPoint3x4(p);
                    if (Mathf.Abs(now.x) > WideTo || Mathf.Abs(now.y) > HighTo || c.way.z == 0f && (now.z < Front || now.z > Back)) continue;
                    float deep = c.way.z > 0f ? now.z - Front : c.way.z < 0f ? Back - now.z : c.way.x != 0f ? WideTo + now.x * Mathf.Sign(c.way.x) : HighTo + now.y * Mathf.Sign(c.way.y);
                    if (deep <= 0f) continue;
                    deepest = Mathf.Max(deepest, deep);
                    weight += deep;
                    at += now * deep;
                }
            c.lies = false;
            if (c.through || deepest > (lay ? LiesThrough : PushThrough))
            {
                c.through = within;
                return false;
            }
            // A palm that comes fast knocks it away, until that's over
            if (!was && !wiped)
            {
                c.knocks = Mathf.Abs(goes.z) > KnockFast * dt;
                c.along = new Vector2(goes.x, goes.y).magnitude > FistAlong * Mathf.Abs(goes.z);
                c.since = 0f;
            }
            c.since += dt;
            if (c.since > KnockFor) c.knocks = false;
            // (it goes on lying on it while the slate comes back to it)
            c.lies = free && (open || c.along) && !c.knocks && c.way.z > 0f && (within || deepest > 0f || lay && flat >= WipeSkin);
            if (c.lies && flat >= WipeSkin)
            {
                // Its palm or fingers lie on the face
                c.wipes = true;
                c.flat = Rect.MinMaxRect(Mathf.Max(0f, from.x), Mathf.Max(0f, from.y), Mathf.Min(PageWide, until.x), Mathf.Min(PageHigh, until.y));
                Vector2 middleOf = sum / flat;
                if (!wiped) c.at = middleOf;
                else Slide(h, c, (VRHand)hand, middleOf);
            }
            if (deepest <= 0f) return false;
            c.on = true;
            // About the nail, by as much as brings what's furthest in back out of it
            Transform page = h.page.holder;
            Vector3 arm = h.nail.InverseTransformPoint(page.TransformPoint(at / weight)) - h.swings.localPosition, way = h.nail.InverseTransformDirection(page.TransformDirection(c.way));
            Vector3 turns = Vector3.Cross(arm, way), easily = Vector3.Scale(turns, SwingEasily);
            // (it hardly turns aside from an open hand laid on it)
            if (c.lies) easily.y *= 0.3f;
            float all = Vector3.Dot(turns, easily);
            if (all < 1e-5f) return false;
            Vector3 turned = easily * (deepest / all * Mathf.Rad2Deg);
            if (!was) VRControls.Haptic((VRHand)hand, 0.02f, Mathf.Clamp(turned.magnitude / Mathf.Max(dt, 0.004f) * 0.003f, 0.15f, 0.8f));
            turned = Vector3.ClampMagnitude(turned, 30f);
            if (c.lies && turned.x * h.angle.x >= 0f)
            {
                // It gives way to that a little, and then holds: the drawn hand lies on its face
                float gives = turned.x == 0f ? 1f : Mathf.Clamp01((WipedSwing - Mathf.Abs(h.angle.x)) / Mathf.Abs(turned.x));
                turned *= gives;
                c.rest = deepest * (1f - gives) * page.lossyScale.x;
                c.front = -page.forward;
            }
            h.angle += turned;
            return true;
        }

        void RestOnSlate(VRHand hand, ref Vector3 front, ref float past)
        {
            Contact c = slate.hands[(int)hand];
            if (c.rest <= past) return;
            past = c.rest;
            front = c.front;
        }

        // ---- Wiped by a hand ----

        // How near its face skin wipes it and how much of that there has to be (points), how far the slate gives way to it
        // (degrees), how many squares across and down it's looked at in, how many of them a hand has to go over and how far (the
        // canvas's pixels): one pass across some of it does, and the rest goes by itself, so soon. How soon it's written on
        // again after that, and when that wasn't enough (seconds)
        const float WipeNear = 0.025f, WipedSwing = 7f, WipeEnough = 0.22f, WipeFar = 34f, WipesOff = 0.3f, WritesAfter = 0.55f, WriteAgain = 0.8f;
        const int Squares = 6, WipeSkin = 14;

        void Slide(Hung h, Contact c, VRHand hand, Vector2 at)
        {
            Vector2 went = at - c.at;
            float far = went.magnitude;
            if (far < 0.35f) return;
            // (it's drawn along a little)
            h.speed.z += Mathf.Clamp(went.x, -4f, 4f) * 1.4f;
            c.at = at;
            if (far > 60f || h.page.large == null || h.bare == null) return;
            h.left = 0f;
            if (h.cleaned >= 0f) return;
            h.wiping = true;
            Rect over = c.flat;
            over.xMin = Mathf.Min(over.xMin, over.xMin - went.x);
            over.xMax = Mathf.Max(over.xMax, over.xMax - went.x);
            over.yMin = Mathf.Min(over.yMin, over.yMin - went.y);
            over.yMax = Mathf.Max(over.yMax, over.yMax - went.y);
            ChalkSheet.Wipe(h.bare, h.page.large, PageWide, PageHigh, over, went, 1f - Mathf.Exp(-far * 0.07f));
            h.slid += far;
            c.tick += far;
            if (c.tick > 9f)
            {
                c.tick = 0f;
                VRControls.Haptic(hand, 0.01f, 0.14f);
            }
            int gone = 0;
            for (int i = 0; i < h.over.Length; i++)
            {
                h.over[i] |= over.Contains(new Vector2((i % Squares + 0.5f) / Squares * PageWide, (i / Squares + 0.5f) / Squares * PageHigh));
                if (h.over[i]) gone++;
            }
            if (h.slid < WipeFar || gone < WipeEnough * h.over.Length) return;
            h.cleaned = 0f;
            said = "";
            VRControls.Haptic(hand, 0.03f, 0.4f);
            EmptyIt();
        }

        void Wipe(Hung h, float dt)
        {
            if (!h.wiping) return;
            h.left += dt;
            if (h.cleaned < 0f)
            {
                if (h.left > WriteAgain) WriteAnew();
                return;
            }
            // What the hand hasn't been over goes too
            if (h.cleaned < WipesOff && h.page.large != null) ChalkSheet.Wipe(h.bare, h.page.large, PageWide, PageHigh, new Rect(-40f, -40f, PageWide + 80f, PageHigh + 80f), Vector2.zero, 1f - Mathf.Exp(-dt * 14f));
            h.cleaned += dt;
            // (not from under the hand)
            if (h.cleaned > WritesAfter && h.left > 0.2f) WriteAnew();
        }

        void WriteAnew()
        {
            slate.wiping = false;
            slate.page.dirty = true;
            slate.page.painted = 0;
            slate.left = slate.slid = 0f;
            slate.cleaned = -1f;
            System.Array.Clear(slate.over, 0, slate.over.Length);
        }

        // ---- What's written on it ----

        // (what it'll make keeps two lines at the bottom)
        int PotTo { get { return state.ready != null ? PageHigh - 27 : PageHigh - 6; } }

        // How high each of so many lines is
        int High(int lines) { return Mathf.Min(17, (PotTo - RowsFrom) / Mathf.Max(1, lines)); }

        void PaintPot(ChalkSheet s)
        {
            s.Write(PageWide / 2f, 9.5f, "Mixing Cauldron", ChalkArt.Yellow, 1f, PageWide - 16, true);
            s.Line(10f, UnderHeading, PageWide - 10f, UnderHeading - 0.5f, ChalkArt.Chalk);
            int to = PotTo, high = High(state.pot.Count), box = Mathf.Min(15, high), y = RowsFrom;
            foreach (DaggerfallWorkshop.Game.Items.DaggerfallUnityItem item in state.pot)
            {
                PotionState.Kind k = state.KindOf(item);
                CauldronModel.Small(s.canvas, 7, y + (high - box) / 2, box, k.Art, false);
                s.Row(26f, y + high / 2f, k.name, ChalkArt.Chalk, high, PageWide - 34);
                y += high;
            }
            if (state.ready != null)
            {
                s.Line(20f, to + 1.3f, PageWide - 20f, to + 1.7f, ChalkArt.Dim);
                s.Flow("Stir it: " + state.ready.DisplayName + ".", ChalkArt.Green, 9f, PageWide - 9f, to + 4f, PageHigh - 2f);
            }
            else if (state.pot.Count == 0)
                s.Flow(said.Length > 0 ? said : state.shelf.Count == 0 ? "Nothing. You carry no ingredients." : "Nothing yet. Put in what you like, and stir it.", said.Length > 0 ? ChalkArt.Yellow : ChalkArt.Chalk, 9f, PageWide - 9f, 25f, PageHigh - 6);
        }

        void TakeOut(int line)
        {
            Afloat f = line < state.pot.Count ? floating.Find(o => o.gone <= 0f && ReferenceEquals(o.item, state.pot[line])) : null;
            if (f != null) SendBack(f, 0f);
        }

        void EmptyIt()
        {
            float wait = 0f;
            foreach (Afloat f in new List<Afloat>(floating))
            {
                if (f.gone > 0f) continue;
                SendBack(f, wait);
                wait += 0.08f;
            }
        }
    }
}
