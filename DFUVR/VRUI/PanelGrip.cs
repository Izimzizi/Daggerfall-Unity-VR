using UnityEngine;

namespace DFUVR
{
    // Carrying a menu by its edge (the game's panel, PanelGrab, and the VR settings window), with one hand or both:
    //   - taken by gripping with the drawn hand beside one of the menu's sides, at least its fingertips past the front,
    //     the palm facing the side (loosely), never from in front of the menu, so grip stays free for a pointing hand;
    //   - the menu slides into the palm (SnapTime) and is carried from there, at the angle to the hand it had. With
    //     both hands its middle stays between them, it follows the line from one to the other, and it tips as they
    //     both do;
    //   - the drawn hand stays at the angle it's held at and closes round the edge (HandGrasp: the fingers behind, the
    //     thumb along the front, or the other way round when it's held so), and keeps that pose until it lets go,
    //     whatever the fingers do. HandContact draws it where TryGetHand says;
    //   - the hands' trembling is taken out (Steady), without the menu trailing behind a hand that moves.
    // A hand that carries a menu doesn't point: no pokes and no laser.
    // The automap's console (AutomapConsole) is carried like this too, with "console" set: each hand takes its own short
    // side of it whichever part it reaches for, about where its thumb lies on the stick. It isn't turned to fit a hand that
    // can hold it naturally as it is; one that's turned further has it come round by the rest (SitsIn), so the hand is always
    // drawn as it's held. Both hands close round it anew as a second one comes to it or lets go.
    public class PanelGrip
    {
        public delegate bool BoxOf(out HandContact.SolidBox box);

        // The middle of the palm in the hand model's space (the right hand's; the left is its mirror): the fingers
        // along -Z, the thumb's side up, the palm facing +X
        static readonly Vector3 PalmMiddle = new Vector3(0.0035f, -0.01f, -0.061f);

        // The hand's length in that space, through the palm: from its heel to the open hand's fingertips
        static readonly Vector3 Heel = new Vector3(0.0035f, -0.01f, -0.02f), Fingertips = new Vector3(-0.027f, -0.018f, -0.155f);

        // Where a hand takes hold of a side (the player's metres): its palm's middle this far in front of the menu or
        // behind it; or, with the palm or the fingertips out beside the side, any of the hand's length just past the
        // front (BeforeFace) or behind (OffFace). That part is up to Outside out from the side, or Inside in past it (the
        // solid menu keeps the drawn hand out, so only a little), and PastEnd past the side's ends
        // BeforeFace is for a palm that squarely faces the side (Facing); one that doesn't may be lying across the menu's
        // front, so its fingers have to be past it (AcrossFace)
        const float OffFace = 0.025f, BeforeFace = 0.015f, AcrossFace = 0.003f;
        const float Outside = 0.06f, Inside = 0.015f, PastEnd = 0.03f;
        // How squarely the palm has to face the side (a cosine): with the hand over the menu's face, and beside it
        const float Facing = 0.5f, FacingBeside = 0.2f;
        // The palm's middle is never further out than this (a hand pointing at the side, its fingertips nearly there)
        const float FurthestPalm = 0.12f;
        // Seconds after grip goes down in which the hand can still come to a side
        const float ReachTime = 0.25f;
        // That part can be this far out when the palm is within Outside (fingers lean away from the palm's side), or the
        // real hand is (a tilted hand meets the menu with its fingers or wrist first, which keeps the drawn one out)
        const float FurthestOut = 0.13f;
        // Places along the hand that are checked
        const int HandParts = 14;
        // The hand takes hold at least this far from the side's ends (half its width), if there's room
        const float HalfHand = 0.045f;
        // Seconds for the menu and the hand to come together
        const float SnapTime = 0.12f;
        // Two hands this near each other don't turn the menu by the line between them; from twice this they do fully
        const float NearHands = 0.08f;

        enum Side { Left, Right, Bottom, Top }

        // One hand's hold on the menu
        class Hold
        {
            public bool on;
            public Side side;
            public float along;             // from the side's middle, the player's metres
            public Vector3 at;              // where the menu's edge is in the hand model's space
            public Quaternion handTurn;     // the hand model's rotation on the menu
            public Quaternion menuTurn;     // the menu's rotation in the tracked hand's space
            public float since;             // seconds since it was taken
        }

        static readonly PanelGrip[] held = new PanelGrip[2];

        readonly Transform menu;
        readonly BoxOf boxOf;
        readonly Hold[] holds = { new Hold(), new Hold() };
        readonly Steady steady = new Steady();
        readonly float[] reaching = new float[2];       // seconds left to come to a side
        // From where the menu was when a hand took it or let go to where the hands have it now: how it was turned from
        // that, and how far off, in its own space
        Quaternion easeTurn = Quaternion.identity;
        Vector3 easeAt;
        float easing;

        // menu: what's moved; boxOf: its solid box as it is now (false while it isn't shown)
        public PanelGrip(Transform menu, BoxOf boxOf)
        {
            this.menu = menu;
            this.boxOf = boxOf;
        }

        // It's the automap's console: a hand has its own side of it, the thumb on the stick there
        public bool console;

        // It's being carried
        public bool Held { get { return holds[0].on || holds[1].on; } }

        // This hand is carrying a menu
        public static bool Holding(VRHand hand)
        {
            PanelGrip grip = held[(int)hand];
            return grip != null && grip.menu != null;
        }

        // What this hand is carrying is the automap's console
        public static bool HoldsConsole(VRHand hand) { return Holding(hand) && held[(int)hand].console; }

        // Once a frame while the menu is shown: takes it, carries it or lets it go. True when a hand has just taken it.
        public bool Update()
        {
            bool taken = false, changed = false;
            float reach = console ? ConsoleReachTime : ReachTime;
            for (int h = 0; h < 2; h++)
                if (holds[h].on && (HandSkeleton.Tracked((VRHand)h) == null || !VRControls.Grip((VRHand)h)))
                {
                    LetGo(h);
                    changed = true;
                    // The other hand closes round the console as it has it now
                    refit = console;
                }
            for (int h = 0; h < 2; h++)
            {
                if (VRControls.GripDown((VRHand)h)) reaching[h] = reach;
                else if (!VRControls.Grip((VRHand)h)) reaching[h] = 0f;
                if (reaching[h] <= 0f || Holding((VRHand)h)) continue;
                bool first = reaching[h] == reach;
                reaching[h] -= Time.unscaledDeltaTime;
                if (!Take((VRHand)h, first)) continue;
                reaching[h] = 0f;
                VRControls.Haptic((VRHand)h, 0.03f, 0.6f);
                taken = changed = true;
            }
            HandContact.SolidBox box;
            if (refit && Held && boxOf(out box))
            {
                CloseHands(box);
                changed = true;
            }
            refit = false;
            if (!Held) return false;
            foreach (Hold hold in holds) hold.since += Time.unscaledDeltaTime;
            easing += Time.unscaledDeltaTime;
            Carry(changed);
            LogHeld();
            return taken;
        }

        // The console: the hands on it have to close round it anew
        bool refit;

        public void Release()
        {
            LetGo(0);
            LetGo(1);
        }

        void LetGo(int h)
        {
            if (!holds[h].on) return;
            holds[h].on = false;
            if (held[h] == this) held[h] = null;
            HandSkeleton.RefreshPose((VRHand)h);
        }

        // Seconds this menu and the hands take to come together: longer when the console turns to a hand
        float settling = SnapTime;

        float Settled(float since) { return Mathf.SmoothStep(0f, 1f, since / settling); }

        #region Taking it

        // first: grip has just gone down (a hand near the menu that doesn't take it is logged)
        bool Take(VRHand h, bool first)
        {
            HandContact.SolidBox box;
            Transform tracked = HandSkeleton.Tracked(h), drawn = HandSkeleton.Drawn(h);
            if (tracked == null || drawn == null || !boxOf(out box)) return false;
            float scale = Var.worldScale;
            // The palm as it's drawn (the solid menu may be holding it back from the tracked one)
            Vector3 local;
            Quaternion turn;
            bool right, model = HandSkeleton.TryGetGlove(h, out local, out turn, out right);
            Vector3 wrist = local;
            if (model) local += turn * Palm(right);
            Vector3 facing = drawn.rotation * turn * (right ? Vector3.right : Vector3.left);
            if (console) return TakeConsole(h, first, box, tracked, drawn, local, turn, right, model, facing);

            Vector3 palm = box.Axes(drawn.TransformPoint(local) - box.corner) / scale;
            float width = box.width / scale, height = box.height / scale;
            float front = box.rim / scale, back = -box.depth / scale;
            // Fingers lying on the menu's front don't take it, unless the palm faces the side
            Vector3 tipsLocal = wrist + turn * Mirrored(Fingertips, right);
            Vector3 tips = box.Axes(drawn.TransformPoint(tipsLocal) - box.corner) / scale;
            bool onFront = model && tips.z > front && tips.x > 0f && tips.x < width && tips.y > 0f && tips.y < height;
            Hold hold = holds[(int)h];
            bool found = false;
            float best = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Side side = (Side)i;
                bool upright = side == Side.Left || side == Side.Right;
                float length = upright ? height : width, palmBeyond = Beyond(side, palm, width, height);
                // (without a hand model there's only where the controller is)
                float square = model ? -Vector3.Dot(facing, Outward(side, box)) : 1f;
                // The palm may be over the menu's edge, in front of it, with the fingers going past the side (angled away
                // from the menu)
                bool beside = palmBeyond > 0f || Past(tips, tipsLocal, tracked, box).z < front + AcrossFace && Beyond(side, tips, width, height) > 0f;
                if (square < (beside && !onFront ? FacingBeside : Facing) || palmBeyond > FurthestPalm) continue;
                float before = square > Facing ? BeforeFace : AcrossFace;
                // The palm's middle, then along the hand
                int parts = model && beside ? HandParts : -1;
                for (int k = -1; k <= parts; k++)
                {
                    Vector3 part = k < 0 ? local : wrist + turn * Mirrored(Vector3.Lerp(Heel, Fingertips, (float)k / parts), right);
                    Vector3 at = k < 0 ? palm : Past(box.Axes(drawn.TransformPoint(part) - box.corner) / scale, part, tracked, box);
                    if (at.z > front + (k < 0 && square > Facing ? OffFace : before) || at.z < back - OffFace) continue;
                    float beyond = Beyond(side, at, width, height), place = upright ? at.y : at.x;
                    float pastEnd = Mathf.Max(0f, -place, place - length);
                    if (beyond > FurthestOut || beyond < -Inside || pastEnd > PastEnd) continue;
                    if (Mathf.Min(beyond, palmBeyond) > Outside && Beyond(side, box.Axes(tracked.TransformPoint(part) - box.corner) / scale, width, height) > Outside) continue;
                    float score = Mathf.Abs(beyond) + Mathf.Max(0f, at.z - front, back - at.z) + pastEnd + (1f - square) * 0.05f;
                    if (score >= best) continue;
                    best = score;
                    found = true;
                    hold.side = side;
                    float room = Mathf.Max(0f, length * 0.5f - HalfHand);
                    hold.along = Mathf.Clamp((upright ? palm.y : palm.x) - length * 0.5f, -room, room);
                }
            }
            if (!found)
            {
                // Closing the hand takes the fingers off the front, which isn't coming to a side
                if (onFront) reaching[(int)h] = 0f;
                if (first) LogMiss(h, palm, tips, facing, box);
                return false;
            }

            hold.at = Vector3.zero;
            hold.handTurn = Quaternion.identity;
            if (model)
            {
                // At the angle the player holds it, as far as a hand can (HandGrasp), thumb on the nearer face
                Quaternion real = tracked.rotation * turn;
                Quaternion before = Square(hold.side, box, false, right), behind = Square(hold.side, box, true, right);
                Quaternion square = Quaternion.Angle(real, behind) < Quaternion.Angle(real, before) ? behind : before;
                Quaternion off = Quaternion.Inverse(square) * real;
                HandSkeleton.CloseRound(h, ref off, (box.rim + box.depth) / scale, out hold.at);
                hold.handTurn = Quaternion.Inverse(menu.rotation) * square * off;
            }
            hold.on = true;
            hold.since = 0f;
            held[(int)h] = this;
            HandSkeleton.RefreshPose(h);
            return true;
        }

        // The console is taken near its own side of it by each hand; by the first one anywhere near it, too (it comes to the
        // hand). It can't come to the second one, whose palm has to be at its side: a grip further out takes hold as the
        // hand gets there. The palm has to be towards it, less so close to it (a hand that points at its keys, or past it,
        // doesn't take it). The player's metres, seconds, and cosines
        const float SideReach = 0.12f, ConsoleReach = 0.08f, SecondReach = 0.055f, OverFace = 0.055f, Close = 0.045f;
        const float ConsoleReachTime = 1.2f, Towards = 0.05f, TowardsClose = -0.3f;

        bool TakeConsole(VRHand h, bool first, HandContact.SolidBox box, Transform tracked, Transform drawn, Vector3 local, Quaternion turn, bool right, bool model, Vector3 facing)
        {
            if (AutomapVR.HandOn(h))
            {
                // It has the globe
                reaching[(int)h] = 0f;
                return false;
            }
            float scale = Var.worldScale, own = h == VRHand.Right ? 1f : -1f;
            Vector3 half = new Vector3(box.width, box.height, box.depth) * 0.5f / scale;
            Vector3 centre = box.corner + box.right * box.width * 0.5f + box.up * box.height * 0.5f - box.normal * box.depth * 0.5f;
            Vector3 palm = box.Axes(drawn.TransformPoint(local) - centre) / scale;
            float toSide = (palm - new Vector3(half.x * own, Mathf.Clamp(palm.y, -half.y, half.y), 0f)).magnitude;
            float away = (palm - new Vector3(Mathf.Clamp(palm.x, -half.x, half.x), Mathf.Clamp(palm.y, -half.y, half.y), Mathf.Clamp(palm.z, -half.z, half.z))).magnitude;
            float towards = model ? Vector3.Dot(box.Axes(facing), (new Vector3(half.x * own * 0.4f, 0f, 0f) - palm).normalized) : 1f;
            bool second = Held, near = second ? toSide < SecondReach : toSide < SideReach || away < ConsoleReach;
            // (one over its face, with the index finger out or the other hand holding it, is after the keys)
            if (!near || (palm.z > OverFace && (second || !VRControls.IndexOnTrigger(h))) || towards < (toSide < Close ? TowardsClose : Towards))
            {
                if (first && away < 0.25f)
                    Plugin.LoggerInstance.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Console grip ({0}): not taken{4}: palm {1:0.0} cm from its side, {2:0.0} from the console; towards it {3:0.00}", h, toSide * 100f, away * 100f, towards, second ? " yet" : ""));
                return false;
            }
            Hold hold = holds[(int)h];
            hold.side = h == VRHand.Right ? Side.Right : Side.Left;
            hold.along = 0f;
            hold.at = Vector3.zero;
            hold.handTurn = Quaternion.identity;
            hold.on = true;
            held[(int)h] = this;
            string angles = Angles(h, box, false);
            CloseHands(box);
            HandSkeleton.RefreshPose(h);
            Plugin.LoggerInstance.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture, "Console grip ({0}): taken{1}, palm {2:0.0} cm from its side{3}; it turns {4:0} degrees",
                h, second ? " too" : "", toSide * 100f, angles, Quaternion.Angle(menu.rotation, stands)));
            return true;
        }

        // How the console will be turned (world) in the hands that hold it now
        Quaternion stands;

        // Closes the hands that hold the console round it, each at its own angle to it as it'll be turned: as it sits in one,
        // or between both midway and along the line from one to the other
        void CloseHands(HandContact.SolidBox box)
        {
            stands = SitsIn(holds[0].on ? VRHand.Left : VRHand.Right, box);
            if (holds[0].on && holds[1].on)
            {
                stands = Quaternion.Slerp(stands, SitsIn(VRHand.Right, box), 0.5f);
                stands = Between(stands * Vector3.right, PalmAt(VRHand.Right) - PalmAt(VRHand.Left)) * stands;
            }
            settling = SnapTime * (1f + Quaternion.Angle(menu.rotation, stands) / TurnShare);
            for (int h = 0; h < 2; h++)
            {
                if (!holds[h].on) continue;
                CloseOnConsole((VRHand)h, box);
                holds[h].since = 0f;
                HandContact.Retake((VRHand)h);
            }
            settledFor = 0f;
        }

        // Turning to a hand by this much (degrees) takes the console SnapTime longer
        const float TurnShare = 45f;

        // How the console is turned (world) for this hand to hold it naturally as that is now: as it is, or turned no further
        // than it has to be
        Quaternion SitsIn(VRHand h, HandContact.SolidBox box)
        {
            Vector3 local;
            Quaternion glove;
            bool right;
            if (!HandSkeleton.TryGetGlove(h, out local, out glove, out right)) return menu.rotation;
            Quaternion real = HandSkeleton.Tracked(h).rotation * glove, square = SquareTo(h, box, right);
            return real * Quaternion.Inverse(square * HandGrasp.Easy(Quaternion.Inverse(menu.rotation * square) * real, right));
        }

        // The hand model's rotation square to its side of the console, in the console's space
        Quaternion SquareTo(VRHand h, HandContact.SolidBox box, bool right) { return Quaternion.Inverse(menu.rotation) * Square(holds[(int)h].side, box, false, right); }

        static Vector3 PalmAt(VRHand h)
        {
            Transform tracked = HandSkeleton.Tracked(h);
            Vector3 local;
            Quaternion turn;
            bool right;
            if (HandSkeleton.TryGetGlove(h, out local, out turn, out right)) local += turn * Palm(right);
            return tracked.TransformPoint(local);
        }

        // Turns the line between the console's sides to that between the hands; not when they're too near each other
        static Quaternion Between(Vector3 own, Vector3 line)
        {
            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(own, line), line.magnitude / Var.worldScale / NearHands - 1f);
        }

        // The console slides this far less along a hand than would bring the stick to where its thumb has it most
        // comfortably, further out or nearer to it (the player's metres)
        const float ThumbOut = 0.008f, ThumbIn = 0.014f;

        void CloseOnConsole(VRHand h, HandContact.SolidBox box)
        {
            Vector3 local;
            Quaternion glove;
            bool right;
            if (!HandSkeleton.TryGetGlove(h, out local, out glove, out right)) return;
            Hold hold = holds[(int)h];
            Transform tracked = HandSkeleton.Tracked(h);
            Quaternion square = SquareTo(h, box, right), off = Quaternion.Inverse(stands * square) * tracked.rotation * glove;
            HandSkeleton.CloseRound(h, ref off, box.depth / Var.worldScale, out hold.at, true);
            hold.handTurn = square * off;
            // On its side where the hand is, as far as its thumb has the stick there
            float room = box.height * 0.5f / Var.worldScale - 0.03f;
            float here = Vector3.Dot(InHand(hold, h, tracked) - box.corner, box.up) / Var.worldScale - box.height * 0.5f / Var.worldScale;
            float best = ConsoleModel.StickUp - HandSkeleton.StickAlong(h, ConsoleModel.StickInset, ConsoleModel.StickPivot + ConsoleModel.StickTop);
            hold.along = Mathf.Clamp(Mathf.Clamp(here, best - ThumbOut, best + ThumbIn), -room, room);
        }

        // ---- For the log ----

        // How a hand is turned from square to its side of the console as that is now, and how far off it's drawn from that
        string Angles(VRHand h, HandContact.SolidBox box, bool drawn = true)
        {
            Vector3 local;
            Quaternion glove;
            bool right;
            if (!HandSkeleton.TryGetGlove(h, out local, out glove, out right)) return "";
            Quaternion real = HandSkeleton.Tracked(h).rotation * glove;
            Vector3 a = HandGrasp.Angles(Quaternion.Inverse(menu.rotation * SquareTo(h, box, right)) * real);
            string s = string.Format(System.Globalization.CultureInfo.InvariantCulture, "; {3} hand pitched {0:0}, turned {1:0}, rolled {2:0}", a.x, a.y, a.z, h);
            return drawn ? s + ", drawn " + Mathf.RoundToInt(Quaternion.Angle(menu.rotation * holds[(int)h].handTurn, real)) + " degrees off" : s;
        }

        // How it's held once that has settled
        float settledFor;

        void LogHeld()
        {
            if (!console) return;
            float before = settledFor;
            settledFor += Time.unscaledDeltaTime;
            HandContact.SolidBox box;
            if (before >= 1f || settledFor < 1f || !boxOf(out box)) return;
            Transform space = Var.VRParent.transform;
            Vector3 normal = space.InverseTransformDirection(menu.up);
            string s = "Console held: it leans " + Mathf.RoundToInt(Vector3.Angle(normal, Vector3.up)) + " degrees, faces "
                + Mathf.RoundToInt(Mathf.DeltaAngle(ConsolePose.Yaw(space.InverseTransformDirection(Var.VRCamera.transform.forward), space.InverseTransformDirection(Var.VRCamera.transform.up)),
                    ConsolePose.Heading(Quaternion.Inverse(space.rotation) * menu.rotation))) + " to the side";
            for (int h = 0; h < 2; h++) if (holds[h].on) s += Angles((VRHand)h, box);
            if (holds[0].on && holds[1].on)
                s += string.Format(System.Globalization.CultureInfo.InvariantCulture, "; hands {0:0.0} cm apart, its sides {1:0.0}",
                    (InHand(holds[1], VRHand.Right, HandSkeleton.Tracked(VRHand.Right)) - InHand(holds[0], VRHand.Left, HandSkeleton.Tracked(VRHand.Left))).magnitude / Var.worldScale * 100f,
                    (Point(holds[1], box) - Point(holds[0], box)).magnitude / Var.worldScale * 100f);
            Plugin.LoggerInstance.LogInfo(s);
        }

        // Lays a holding hand's thumb on its stick: where the stick's top is and which way that faces (world)
        public static void Thumb(VRHand hand, Vector3 top, Vector3 up)
        {
            Vector3 point, at, outward;
            Quaternion rotation;
            float settled;
            WorldMenu menu;
            if (!TryGetHand(hand, out point, out at, out rotation, out settled, out outward, out menu)) return;
            Quaternion back = Quaternion.Inverse(rotation);
            HandSkeleton.LayThumb(hand, at + back * (top - point) / Var.worldScale, back * up);
        }

        // A part of the drawn hand in front of the menu whose real one is past its front counts as just past it: one finger
        // on the menu's edge holds the whole drawn hand back, with the others beside it
        static Vector3 Past(Vector3 at, Vector3 part, Transform tracked, HandContact.SolidBox box)
        {
            float front = box.rim / Var.worldScale;
            if (at.z > front && box.Axes(tracked.TransformPoint(part) - box.corner).z < box.rim) at.z = front;
            return at;
        }

        // A grip near the menu that didn't take it: the palm and the fingertips in the menu's space (from its bottom left
        // corner on the face, the player's centimetres) and how squarely the palm faces its nearest side
        void LogMiss(VRHand h, Vector3 palm, Vector3 tips, Vector3 facing, HandContact.SolidBox box)
        {
            float width = box.width / Var.worldScale, height = box.height / Var.worldScale;
            Side side = Side.Left;
            for (int i = 1; i < 4; i++)
                if (Beyond((Side)i, palm, width, height) > Beyond(side, palm, width, height)) side = (Side)i;
            float beyond = Beyond(side, palm, width, height);
            if (beyond < -0.05f || beyond > 0.25f || Mathf.Abs(palm.z) > 0.25f) return;
            Plugin.LoggerInstance.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Panel grip ({0}): not taken, {1} side: palm {2:0.0} cm out, {3:0.0} in front; fingertips {4:0.0} out, {5:0.0} in front; facing it {6:0.00}",
                h, side, beyond * 100f, (palm.z - box.rim / Var.worldScale) * 100f, Beyond(side, tips, width, height) * 100f,
                (tips.z - box.rim / Var.worldScale) * 100f, -Vector3.Dot(facing, Outward(side, box))));
        }

        // How far out from a side a place on the menu is
        static float Beyond(Side side, Vector3 at, float width, float height)
        {
            return side == Side.Left ? -at.x : side == Side.Right ? at.x - width : side == Side.Bottom ? -at.y : at.y - height;
        }

        // The middle of the palm in the hand model's space
        public static Vector3 Palm(bool right) { return Mirrored(PalmMiddle, right); }

        static Vector3 Mirrored(Vector3 place, bool right) { return right ? place : new Vector3(-place.x, place.y, place.z); }

        static Vector3 Outward(Side side, HandContact.SolidBox box)
        {
            return side == Side.Left ? -box.right : side == Side.Right ? box.right : side == Side.Bottom ? -box.up : box.up;
        }

        // The hand model's rotation square to the side: the palm facing into the menu, the thumb on its front (or back)
        static Quaternion Square(Side side, HandContact.SolidBox box, bool behind, bool right)
        {
            Vector3 z = behind ? -box.normal : box.normal;
            Vector3 x = right ? -Outward(side, box) : Outward(side, box);
            return Quaternion.LookRotation(z, Vector3.Cross(z, x));
        }

        #endregion

        #region Carrying it

        // Where a hand has hold of the menu: on its side, midway between its front and back
        static Vector3 Point(Hold hold, HandContact.SolidBox box)
        {
            bool upright = hold.side == Side.Left || hold.side == Side.Right;
            float place = (upright ? box.height : box.width) * 0.5f + hold.along * Var.worldScale;
            float x = upright ? (hold.side == Side.Left ? 0f : box.width) : place;
            float y = upright ? place : (hold.side == Side.Bottom ? 0f : box.height);
            return box.corner + box.right * x + box.up * y + box.normal * (box.rim - box.depth) * 0.5f;
        }

        // Where the tracked hand has the place it holds the menu by
        static Vector3 InHand(Hold hold, VRHand h, Transform tracked)
        {
            Vector3 local;
            Quaternion turn;
            bool right;
            HandSkeleton.TryGetGlove(h, out local, out turn, out right);
            return tracked.TransformPoint(local + turn * hold.at);
        }

        // Two hands further apart than the console is wide are drawn this far out from its sides (the player's metres)
        const float MostSpread = 0.012f;
        float spread;

        // Puts the menu where the hands have it. changed: a hand has just taken it or let go.
        void Carry(bool changed)
        {
            HandContact.SolidBox box;
            if (!boxOf(out box)) return;
            Quaternion toMenu = Quaternion.Inverse(menu.rotation);
            // Between the hands that hold it: the place in the menu's space, where the hands have it, and the rotation;
            // with both, the line from one to the other too
            Vector3 own = Vector3.zero, at = Vector3.zero, ownLine = Vector3.zero, line = Vector3.zero;
            Quaternion rotation = menu.rotation;
            int count = 0;
            for (int h = 0; h < 2; h++)
            {
                Hold hold = holds[h];
                if (!hold.on) continue;
                Transform tracked = HandSkeleton.Tracked((VRHand)h);
                if (changed) hold.menuTurn = Quaternion.Inverse(tracked.rotation) * (console ? stands : menu.rotation);
                Vector3 ownPoint = toMenu * (Point(hold, box) - menu.position), point = InHand(hold, (VRHand)h, tracked);
                Quaternion byHand = tracked.rotation * hold.menuTurn;
                own += ownPoint;
                at += point;
                rotation = count == 0 ? byHand : Quaternion.Slerp(rotation, byHand, 0.5f);
                ownLine = ownPoint - ownLine;
                line = point - line;
                count++;
            }
            if (count == 2)
            {
                own /= 2f;
                at /= 2f;
                float apart = Mathf.Min(ownLine.magnitude, line.magnitude) / Var.worldScale;
                Quaternion swing = Quaternion.FromToRotation(rotation * ownLine, line);
                rotation = Quaternion.Slerp(Quaternion.identity, swing, apart / NearHands - 1f) * rotation;
            }
            float wide = count == 2 && console ? Mathf.Clamp((line.magnitude - ownLine.magnitude) * 0.5f / Var.worldScale, 0f, MostSpread) : 0f;
            spread = Mathf.MoveTowards(spread, wide, 0.08f * Time.unscaledDeltaTime);

            if (changed)
            {
                // From where it is now
                steady.Reset();
                Quaternion back = Quaternion.Inverse(rotation);
                easeTurn = back * menu.rotation;
                easeAt = back * (menu.position + menu.rotation * own - at);
                easing = 0f;
            }
            steady.Follow(Var.VRParent != null ? Var.VRParent.transform : null, ref at, ref rotation, Time.unscaledDeltaTime);
            float settled = Settled(easing);
            menu.rotation = rotation * Quaternion.Slerp(easeTurn, Quaternion.identity, settled);
            menu.position = at + rotation * easeAt * (1f - settled) - menu.rotation * own;
        }

        // How a hand carrying a menu is drawn: where on the menu it has hold (world) and where that is in the hand
        // model's space, the model's rotation (world), how far it has come there from where it was (0 to 1), which way
        // is out from the side it holds, and the menu (null for the game's panel)
        public static bool TryGetHand(VRHand hand, out Vector3 point, out Vector3 at, out Quaternion rotation, out float settled, out Vector3 outward, out WorldMenu menu)
        {
            point = at = outward = Vector3.zero;
            rotation = Quaternion.identity;
            settled = 0f;
            menu = null;
            HandContact.SolidBox box;
            PanelGrip grip = held[(int)hand];
            if (!Holding(hand) || !grip.boxOf(out box)) return false;
            Hold hold = grip.holds[(int)hand];
            point = Point(hold, box);
            at = hold.at;
            rotation = grip.menu.rotation * hold.handTurn;
            settled = grip.Settled(hold.since);
            outward = Outward(hold.side, box);
            point += outward * grip.spread * Var.worldScale;
            menu = grip.menu.GetComponent<WorldMenu>();
            return true;
        }

        #endregion

        #region Trembling

        // TEMPORARY: switched on the settings window's Debug page, to compare (not saved)
        public static bool Smoothing = true;
        public static string SmoothingName { get { return "Panel Smoothing: " + (Smoothing ? "On" : "Off"); } }
        public static void ToggleSmoothing() { Smoothing = !Smoothing; }

        // Takes a hand's trembling out of where it holds a menu, like the laser's (SPC.SmoothAim): a low pass on the
        // place and on the rotation (1-euro filters), each opening up as that one moves on purpose, so a menu held
        // still is still and one that's moved stays within a few millimetres of the hand. In the player's own space,
        // so walking and turning don't count as moving it.
        class Steady
        {
            const float Still = 0.9f;                      // Hz, held still
            const float PerMetre = 40f, PerDegree = 0.35f; // Hz more per metre and degree a second
            const float SpeedCutoff = 1.5f;                // Hz, for those speeds: trembling goes to and fro, so it averages out
            const float MaxLag = 0.006f, MaxTurnLag = 1f;  // never further behind than this (metres, degrees)

            bool started;
            Vector3 at, lastAt, velocity, spin;
            Quaternion turn, lastTurn;

            public void Reset() { started = false; }

            public void Follow(Transform space, ref Vector3 worldAt, ref Quaternion worldTurn, float dt)
            {
                Quaternion spaceTurn = space != null ? space.rotation : Quaternion.identity;
                Vector3 newAt = space != null ? space.InverseTransformPoint(worldAt) : worldAt;
                Quaternion newTurn = Quaternion.Inverse(spaceTurn) * worldTurn;
                if (!Smoothing || !started || dt <= 0f || dt > 0.25f)
                {
                    started = true;
                    at = newAt;
                    turn = newTurn;
                    velocity = spin = Vector3.zero;
                }
                else
                {
                    float speeds = SPC.Alpha(SpeedCutoff, dt);
                    velocity = Vector3.Lerp(velocity, (newAt - lastAt) / dt, speeds);
                    spin = Vector3.Lerp(spin, SPC.RotationVector(newTurn * Quaternion.Inverse(lastTurn)) / dt, speeds);
                    at = newAt + Vector3.ClampMagnitude(Vector3.Lerp(at, newAt, SPC.Alpha(Still + PerMetre * velocity.magnitude, dt)) - newAt, MaxLag);
                    turn = Quaternion.Slerp(turn, newTurn, SPC.Alpha(Still + PerDegree * spin.magnitude, dt));
                    float lag = Quaternion.Angle(turn, newTurn);
                    if (lag > MaxTurnLag) turn = Quaternion.Slerp(newTurn, turn, MaxTurnLag / lag);
                }
                lastAt = newAt;
                lastTurn = newTurn;
                worldAt = space != null ? space.TransformPoint(at) : at;
                worldTurn = spaceTurn * turn;
            }
        }

        #endregion
    }
}
