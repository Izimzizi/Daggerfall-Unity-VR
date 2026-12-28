using UnityEngine;

namespace DFUVR
{
    // The ladle the brew is stirred with. By itself it leans on the pot's rim. In a hand it's a stick like any other: held
    // where it was taken, at the angle it had to the hand then, and turned, lifted out and waved about with it. Only the pot
    // holds it back: while its bowl is in it, the iron tips it in the hand. Poked, or with the laser, it stirs by itself.
    partial class PotionCauldron
    {
        // Its bowl down at the pot's side and its handle on the rim, behind the right ring
        static readonly Vector3 LeansWay = new Vector3(0.80f, 0f, 0.60f), DipAt = LeansWay * 0.066f + Vector3.down * 0.112f, LeansOn = LeansWay * 0.1215f + Vector3.up * 0.009f;
        // Stirring by itself: how deep, and for how long; and how much it has to be stirred (degrees)
        const float DipDepth = 0.045f, SelfStirTime = 1.5f, StirEnough = 540f, StirWide = 0.065f;
        // How wide its bowl and its handle are, the top of the rim, and the lowest its bowl goes
        const float BowlWide = 0.021f, HandleWide = 0.008f, Lip = 0.012f, Deepest = 0.155f;
        Vector3 ladleWasAt;
        Quaternion ladleWasTurned;
        float ladleEase = 1f, ladleHop, stirred, stirTick, selfStir = -1f;
        // How much was in the pot as it was last stirred
        int stirredWith;
        bool stirring;
        // In a hand: how far up its handle that is, how it's turned in it, how far the pot tips it there, and whether it does;
        // where its bowl was last (the pot's space), and whether that's in the pot
        float ladleGrip;
        Quaternion ladleTurn = Quaternion.identity;
        Quaternion ladleBend = Quaternion.identity;
        bool ladleTouches, ladleDips;
        Vector3 bowlWas;
        // Where it was in the brew, and the middle of what it goes round
        Vector2 stirAt, stirMiddle;

        void RestLadle(out Vector3 at, out Quaternion turned)
        {
            at = DipAt;
            turned = Quaternion.FromToRotation(Vector3.up, LeansOn - DipAt);
        }

        // From wherever it is now to where it's left, over the rim if it's out of the pot
        void MoveLadle()
        {
            if (ladle.parent != pot)
            {
                ladle.SetParent(pot, true);
                ladle.localScale = Vector3.one;
            }
            ladleWasAt = ladle.localPosition;
            ladleWasTurned = ladle.localRotation;
            ladleHop = ladleWasAt.y > 0f || new Vector2(ladleWasAt.x, ladleWasAt.z).magnitude > CauldronModel.Rim ? 0.16f : 0f;
            ladleEase = 0f;
            stirring = false;
        }

        // Its handle over the brew, as a line up its middle (the ladle's space)
        const float HandleFrom = 0.10f;
        Stone ladlePlate;
        static readonly Bounds LadleHandle = new Bounds(Vector3.up * (CauldronModel.LadleLength + HandleFrom) / 2f, Vector3.up * (CauldronModel.LadleLength - HandleFrom));

        // What's pressed on it as it leans there: what's to be seen of its handle, facing the eyes
        void PlaceLadlePlate(bool rests)
        {
            const float From = 0.135f;
            if (ladlePlate == null)
            {
                ladlePlate = new Stone { w = 14, h = Mathf.RoundToInt((CauldronModel.LadleLength - From) / Pixel), travel = PressTravel, press = StirIt, live = () => state.pot.Count > 0 };
                ladlePlate.holder = Child("Ladle Plate", pot);
                ladlePlate.body = Child("Body", ladlePlate.holder);
                stones.Add(ladlePlate);
            }
            ladlePlate.there = rests;
            if (!rests) return;
            Vector3 along = LeansOn - DipAt, at = DipAt + along.normalized * (CauldronModel.LadleLength + From) / 2f;
            Vector3 way = Vector3.ProjectOnPlane(at - pot.InverseTransformPoint(Var.VRCamera.transform.position), along).normalized;
            ladlePlate.holder.localPosition = at - way * HandleWide;
            ladlePlate.holder.localRotation = Quaternion.LookRotation(way, along);
        }

        void StirIt()
        {
            if (state.pot.Count == 0 || selfStir >= 0f || fists[0].what == Hold.Ladle || fists[1].what == Hold.Ladle) return;
            MoveLadle();
            selfStir = 0f;
        }

        void TakeLadle(int h)
        {
            selfStir = -1f;
            PutInHand(ladle, h);
            Vector3 at, way;
            FistAt((VRHand)h, out at, out way);
            ladleGrip = Mathf.Clamp(ladle.InverseTransformPoint(ladle.parent.TransformPoint(at)).y, HandleFrom, CauldronModel.LadleLength - 0.01f);
            // It keeps the angle it had, as far as a fist can hold a stick askew; past that it's turned by just the rest
            Vector3 up = fists[h].fromTurn * Vector3.up;
            if (Vector3.Dot(way, up) < 0f) way = -way;
            ladleTurn = way == Vector3.zero ? fists[h].fromTurn : Quaternion.FromToRotation(up, Vector3.RotateTowards(way, up, MostAskew * Mathf.Deg2Rad, 0f)) * fists[h].fromTurn;
            bowlWas = pot.InverseTransformPoint(ladle.position);
            ladleDips = bowlWas.y < Lip;
            ladleTouches = false;
            ladleBend = Quaternion.identity;
            ladleEase = 1f;
            stirring = false;
        }

        // The hollow of a hand that holds something (its "grab" pose; the hand model's space, a right hand): the middle of it
        // and which way it goes through, towards the thumb
        static readonly Vector3 HollowAt = new Vector3(0.010f, -0.008f, -0.070f), HollowWay = new Vector3(-0.05f, 0.989f, -0.14f);
        const float MostAskew = 18f;

        // From the hand's tracked transform
        static void FistAt(VRHand hand, out Vector3 at, out Vector3 way)
        {
            Vector3 position;
            Quaternion rotation;
            bool right;
            way = Vector3.zero;
            if (HandSkeleton.TryGetGlove(hand, out position, out rotation, out right))
            {
                float x = right ? 1f : -1f;
                at = position + rotation * new Vector3(HollowAt.x * x, HollowAt.y, HollowAt.z);
                way = rotation * new Vector3(HollowWay.x * x, HollowWay.y, HollowWay.z);
                return;
            }
            Transform tracked = HandSkeleton.Tracked(hand);
            at = tracked != null ? tracked.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand)) : Vector3.zero;
        }

        void HoldLadle(int h, float dt)
        {
            Fist f = fists[h];
            Transform hand = ladle.parent;
            // Where on it the hand is comes into the fist over a moment, and stays there
            Vector3 taken = f.from + f.fromTurn * Vector3.up * (ladleGrip * ladle.localScale.y), at, through;
            FistAt((VRHand)h, out at, out through);
            float e = Ease(f.since / IntoHand);
            Vector3 grip = pot.InverseTransformPoint(hand.TransformPoint(Vector3.Lerp(taken, at, e)));
            Quaternion own = Quaternion.Inverse(pot.rotation) * hand.rotation * Quaternion.Slerp(f.fromTurn, ladleTurn, e);
            Vector3 way = own * Vector3.down;
            Quaternion bend = Quaternion.FromToRotation(way, AgainstPot(grip, way));
            ladleBend = Quaternion.Slerp(ladleBend, bend, 1f - Mathf.Exp(-dt * 30f));
            float off = Quaternion.Angle(Quaternion.identity, bend);
            if (off > 2f && !ladleTouches) VRControls.Haptic((VRHand)h, 0.012f, 0.3f);
            ladleTouches = off > (ladleTouches ? 0.5f : 2f);
            Quaternion turned = ladleBend * own;
            bowlWas = grip + turned * Vector3.down * ladleGrip;
            ladle.rotation = pot.rotation * turned;
            ladle.position = pot.TransformPoint(bowlWas);
        }

        // Which way the ladle goes on from the hand to its bowl, when it would go so (both in the pot's space): in the pot it
        // stays within its iron until it's lifted over the rim, and its handle on this side of that; outside, out of it
        Vector3 AgainstPot(Vector3 grip, Vector3 way)
        {
            Vector3 bowl = grip + way * ladleGrip;
            if (!ladleDips)
            {
                float side = CauldronModel.SideAt(Mathf.Min(bowl.y, 0f)) + BowlWide, from = Flat(bowl).magnitude;
                if (bowl.y >= Lip || bowl.y < -CauldronModel.Bottom || from >= side) return way;
                if (bowlWas.y < Lip || from > CauldronModel.Rim)
                {
                    Vector2 to = Flat(bowlWas).normalized * side;
                    return (new Vector3(to.x, bowl.y, to.y) - grip).normalized;
                }
                ladleDips = true;
            }
            for (int i = 0; i < 3; i++)
            {
                if (bowl.y >= Lip && bowlWas.y >= Lip) break;
                Vector2 to = Vector2.ClampMagnitude(Flat(bowl), (bowl.y > -0.02f ? CauldronModel.Rim : CauldronModel.SideAt(bowl.y) - 0.01f) - BowlWide);
                way = (new Vector3(to.x, Mathf.Max(bowl.y, -Deepest), to.y) - grip).normalized;
                bowl = grip + way * ladleGrip;
            }
            if (grip.y > Lip && bowl.y < Lip)
            {
                Vector3 over = Vector3.Lerp(grip, bowl, (grip.y - Lip) / (grip.y - bowl.y));
                Vector2 to = Vector2.ClampMagnitude(Flat(over), CauldronModel.Rim - HandleWide);
                if (to != Flat(over)) way = (new Vector3(to.x, Lip, to.y) - grip).normalized;
            }
            ladleDips = (grip + way * ladleGrip).y < Lip;
            return way;
        }

        static Vector2 Flat(Vector3 v) { return new Vector2(v.x, v.z); }

        void UpdateLadle(bool use, float dt)
        {
            int by = fists[0].what == Hold.Ladle ? 0 : fists[1].what == Hold.Ladle ? 1 : -1;
            // It lights up as a hand is at it, like the ingredients
            PlaceLadlePlate(by < 0 && selfStir < 0f && ladleEase >= 1f);
            bool pointed = by < 0 && ladlePlate.there && (laserStone == ladlePlate || ladlePlate.finger >= 0);
            ladleWood.color = Color.white * (pointed || by < 0 && (reaches[0].what == Hold.Ladle || reaches[1].what == Hold.Ladle) ? 1.6f : 1f);
            if (by >= 0) HoldLadle(by, dt);
            else
            {
                Vector3 at;
                Quaternion turned;
                RestLadle(out at, out turned);
                if (selfStir >= 0f)
                {
                    // Round by itself, poked
                    selfStir += dt / SelfStirTime;
                    float a = Mathf.PI / 2f + Ease(selfStir) * Mathf.PI * 2f * 1.75f, wide = Mathf.Lerp(0.045f, 0.075f, Mathf.Sin(Mathf.Clamp01(selfStir) * Mathf.PI));
                    at = new Vector3(Mathf.Sin(a) * wide, -DipDepth, Mathf.Cos(a) * wide);
                    turned = Quaternion.FromToRotation(Vector3.up, new Vector3(Mathf.Sin(a) * 0.11f, 0.15f, Mathf.Cos(a) * 0.11f) - at);
                    if (selfStir >= 1f)
                    {
                        selfStir = -1f;
                        MoveLadle();
                        if (use) Mix();
                    }
                }
                ladleEase = Mathf.MoveTowards(ladleEase, 1f, dt / (ladleHop > 0f ? 0.6f : 0.35f));
                float e = Ease(ladleEase);
                ladle.localPosition = Vector3.Lerp(ladleWasAt, at, e) + Vector3.up * (ladleHop * Mathf.Sin(e * Mathf.PI));
                ladle.localRotation = Quaternion.Slerp(ladleWasTurned, turned, e);
                // (it tips on the rim under a finger)
                if (ladlePlate.there && ladlePlate.depth > 0f) ladle.localRotation = Quaternion.AngleAxis(ladlePlate.depth / PressTravel * 5f, Vector3.Cross(Vector3.up, ladlePlate.holder.localRotation * Vector3.forward)) * ladle.localRotation;
                bowlWas = ladle.localPosition;
            }

            // How far its bowl has gone in the brew, as if round the pot at StirWide (degrees), and which way round
            bool dips = (by >= 0 || selfStir >= 0f) && bowlWas.y < 0.01f - CauldronModel.BrewDown && Flat(bowlWas).magnitude < CauldronModel.Rim;
            Vector2 now = Flat(bowlWas), gone = now - stirAt, from = now - stirMiddle;
            float moved = dips && stirring ? Mathf.Sign(from.y * gone.x - from.x * gone.y) * gone.magnitude / StirWide * Mathf.Rad2Deg : 0f;
            stirAt = now;
            stirMiddle = dips && stirring ? Vector2.Lerp(stirMiddle, now, 1f - Mathf.Exp(-dt * 1.5f)) : Vector2.zero;
            stirring = dips;
            if (dt > 0f && dips) brewSpeed = Mathf.Lerp(brewSpeed, Mathf.Clamp(moved / dt * 0.7f, -420f, 420f), 1f - Mathf.Exp(-dt * 5f));
            if (by < 0) { stirred = 0f; return; }
            if (Mathf.Abs(moved) > 40f * dt) stirred += Mathf.Abs(moved);
            else stirred = Mathf.MoveTowards(stirred, 0f, dt * 120f);
            stirTick += Mathf.Abs(moved);
            if (stirTick > 45f)
            {
                stirTick = 0f;
                VRControls.Haptic((VRHand)by, 0.012f, state.pot.Count > 0 ? 0.15f + 0.35f * Mathf.Clamp01(stirred / StirEnough) : 0.12f);
            }
            // Only what's stirred once all of it is in counts: turns over an empty pot, or before the next ingredient has
            // landed, would mix the first ones alone, and what's mixed is used up
            if (state.pot.Count != stirredWith || loose.Exists(GoesIn)) stirred = 0f;
            stirredWith = state.pot.Count;
            if (state.pot.Count == 0 || stirred < StirEnough || !use) return;
            stirred = 0f;
            VRControls.Haptic((VRHand)by, 0.05f, 0.7f);
            Mix();
        }
    }
}
