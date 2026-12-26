using UnityEngine;

namespace DFUVR
{
    // The altar's book floats before the player, and is carried by its sides like the other menus (PanelGrip), with one hand
    // or both, to wherever it's let go. What's over it comes along, a little after it: the orb and the cards keep upright
    // and turn as the book does, however that's tilted, and the light goes from the one to the other. The book is solid to the
    // hands (HandContact): the pages where they are, with the slips and seals on them, and its covers.
    partial class SpellAltar
    {
        // Where the book is and how it's turned in the rig; the altar's middle, which comes after it
        Transform carried;
        PanelGrip grip;
        Vector3 followed;
        float followedYaw;
        const float FollowTime = 0.06f;

        // How it floats: up and down so far (metres), and rocking (degrees); not while a hand or the laser is by it
        const float FloatHeight = 0.0025f, FloatRock = 0.5f, FloatNear = 0.24f;
        float floating;

        // Its box: half its covers' width and their height, how deep its middle is (the deepest its pages are) and its back
        const float CoverWide = PageWide + 9f * Pixel, CoverHigh = PageHigh + 12f * Pixel, Deepest = 0.008f, CoverBack = 0.0175f;

        static readonly Quaternion Leaning = Quaternion.Euler(BookTilt, 0f, 0f);

        void Show(bool on)
        {
            if (altar.gameObject.activeSelf != on) altar.gameObject.SetActive(on);
            if (carried.gameObject.activeSelf != on) carried.gameObject.SetActive(on);
        }

        // As the altar is put before the player
        void PlaceBook()
        {
            grip.Release();
            carried.localPosition = followed = altar.localPosition + altar.localRotation * BookAt;
            carried.localRotation = altar.localRotation * Leaning;
            followedYaw = altar.localEulerAngles.y;
            tails = null;
        }

        void CarryBook(bool use, float dt)
        {
            if (use) grip.Update();
            else grip.Release();

            // The altar over it: only as it's turned about the upright
            Quaternion stands = carried.localRotation * Quaternion.Inverse(Leaning);
            float yaw = 2f * Mathf.Atan2(stands.y, stands.w) * Mathf.Rad2Deg, share = 1f - Mathf.Exp(-dt / FollowTime);
            followed = Vector3.Lerp(followed, carried.localPosition, share);
            followedYaw = Mathf.LerpAngle(followedYaw, yaw, share);
            altar.localRotation = Quaternion.Euler(0f, followedYaw, 0f);
            altar.localPosition = followed - altar.localRotation * BookAt;

            bool still = Motion == 2 || grip.Held || laserStone != null && laserStone.front;
            for (int h = 0; h < 2 && !still; h++)
            {
                Transform hand = HandSkeleton.Tracked((VRHand)h);
                still = hand != null && (carried.InverseTransformPoint(hand.position)).magnitude < FloatNear;
            }
            floating = Mathf.MoveTowards(floating, still ? 0f : 1f, dt / (still ? 0.25f : 1.5f));
            float much = Ease(floating);

            float rise = Ease(grown / 0.55f);
            Quaternion upright = Quaternion.Inverse(carried.localRotation);
            book.localPosition = upright * (altar.localRotation * new Vector3(0f, -0.25f, -0.06f) * (1f - rise) + Vector3.up * FloatHeight * much * Mathf.Sin(clock * 0.95f));
            book.localRotation = Quaternion.Euler(FloatRock * much * Mathf.Sin(clock * 0.7f + 1f), 0f, FloatRock * much * Mathf.Sin(clock * 0.53f));
            book.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, rise);
            UpdateRibbon(dt);
        }

        // For the hands (world); false while the book isn't there to be touched
        internal static bool TryGetBox(out HandContact.SolidBox box)
        {
            box = default(HandContact.SolidBox);
            if (instance == null || instance.grown < 1f || !ReplacesPanel) return false;
            Transform t = instance.book;
            float scale = t.lossyScale.x;
            box.corner = t.TransformPoint(new Vector3(-CoverWide, -CoverHigh / 2f, Deepest));
            box.right = t.right;
            box.up = t.up;
            box.normal = -t.forward;
            box.width = 2f * CoverWide * scale;
            box.height = CoverHigh * scale;
            box.depth = (CoverBack - Deepest) * scale;
            box.rim = (Deepest - PageZ(PageWide)) * scale;
            box.highest = (Deepest + 0.0062f + SealRise) * scale;
            return true;
        }

        internal static Object SolidKey { get { return instance; } }

        // How far the book stands out of its box's face at a place on that (world metres), with the slips and seals on its
        // pages as they're pushed in now
        internal static float SurfaceAt(Vector3 world)
        {
            if (instance == null) return 0f;
            Vector3 p = instance.book.InverseTransformPoint(world);
            float height = Deepest - PageZ(Mathf.Min(Mathf.Abs(p.x), PageWide));
            Stone s = instance.OnPageAt(p.x, p.y);
            if (s != null) height += s.rise - s.depth;
            return Mathf.Max(0f, height) * instance.book.lossyScale.x;
        }

        // What's on the open pages, by places two pixels wide
        const int CellsWide = PageWidth, CellsHigh = PageHeight / 2;
        readonly Stone[] cells = new Stone[CellsWide * CellsHigh];
        int cellsOf = -1;

        Stone OnPageAt(float x, float y)
        {
            if (frontAngle != 0f) return null;
            if (cellsOf != frontShown)
            {
                cellsOf = frontShown;
                System.Array.Clear(cells, 0, cells.Length);
                foreach (Stone s in stones)
                {
                    if (!s.front || s.on == null || s.step != frontShown) continue;
                    Vector3 at = s.on.holder.localPosition + s.holder.localPosition;
                    int left = CellX(at.x - s.w * Pixel / 2f), right = CellX(at.x + (s.w / 2f + 1.5f) * Pixel), low = CellY(at.y - s.h * Pixel / 2f), high = CellY(at.y + (s.h / 2f + 1.5f) * Pixel);
                    for (int j = Mathf.Max(0, low); j < Mathf.Min(CellsHigh, high); j++)
                        for (int i = Mathf.Max(0, left); i < Mathf.Min(CellsWide, right); i++)
                        {
                            Vector2 off = new Vector2((i + 0.5f) * 2f * Pixel - PageWide - at.x, (j + 0.5f) * 2f * Pixel - PageHigh / 2f - at.y);
                            if (!s.round || off.magnitude < s.w * Pixel / 2f) cells[i + j * CellsWide] = s;
                        }
                }
            }
            int cx = CellX(x), cy = CellY(y);
            return cx < 0 || cy < 0 || cx >= CellsWide || cy >= CellsHigh ? null : cells[cx + cy * CellsWide];
        }

        static int CellX(float x) { return Mathf.FloorToInt((x + PageWide) / (2f * Pixel)); }
        static int CellY(float y) { return Mathf.FloorToInt((y + PageHigh / 2f) / (2f * Pixel)); }

        // ---- Pointing fingers ----

        // Each hand's, once a step: whether it points, and its fingertip as something facing that way meets it
        readonly bool[] points = new bool[2], tipKnown = new bool[2], tipThere = new bool[2], rawKnown = new bool[2];
        readonly Vector3[] tipFacing = new Vector3[2], tips = new Vector3[2], rawTips = new Vector3[2];

        void ReadHands()
        {
            for (int h = 0; h < 2; h++)
            {
                rawKnown[h] = HandSkeleton.TryGetFingertip((VRHand)h, out rawTips[h]);
                points[h] = VRUIInput.Pointing((VRHand)h) || rawKnown[h] && AutoPoints((VRHand)h, rawTips[h]);
                tipKnown[h] = false;
            }
        }

        // A pointing hand's fingertip is this near a place (metres of the rig)
        bool NearTip(int h, Vector3 place, float reach)
        {
            return points[h] && rawKnown[h] && (rawTips[h] - place).sqrMagnitude < reach * reach * Var.worldScale * Var.worldScale;
        }

        bool TryGetTip(int h, Vector3 facing, out Vector3 tip)
        {
            tip = tips[h];
            if (!points[h]) return false;
            if (!tipKnown[h] || (tipFacing[h] - facing).sqrMagnitude > 1e-6f)
            {
                tipThere[h] = HandSkeleton.TryGetPokePoint((VRHand)h, facing, out tips[h]);
                tipKnown[h] = true;
                tipFacing[h] = facing;
                tip = tips[h];
            }
            return tipThere[h];
        }

        // ---- The ribbon ----

        // Its loose end hangs out of the fold, over the lower edge: two pieces that swing as the book is moved
        const float TailLength = 0.026f;
        static readonly Vector3 TailFrom = new Vector3(0.001f, -PageHigh / 2f - 6.6f * Pixel, 0.0065f);
        readonly Transform[] tail = new Transform[2];
        Vector3[] tails, tailsWere;
        float tailStep;

        // As long as it is, from where it hangs
        void Hang(int i, Vector3 from, Vector3 along, float length)
        {
            Vector3 top = i == 0 ? from : tails[0], way = tails[i] - top;
            float up = Vector3.Dot(way, along);
            if (up < 0.15f * length) way += along * (0.15f * length - up);
            tails[i] = top + way.normalized * length;
        }

        void UpdateRibbon(float dt)
        {
            Vector3 from = transform.InverseTransformPoint(book.TransformPoint(TailFrom));
            float length = TailLength * book.localScale.x;
            // (never up over the pages: straight on from the fold when the book is upside down)
            Vector3 along = transform.InverseTransformDirection(-book.up);
            if (tails == null)
            {
                tails = new[] { from + along * length, from + along * length * 2f };
                tailsWere = (Vector3[])tails.Clone();
            }
            // (in steps of its own, so it swings the same at any frame rate)
            const float Step = 1f / 120f;
            tailStep = Mathf.Min(tailStep + dt, 6f * Step);
            for (; tailStep >= Step; tailStep -= Step)
                for (int i = 0; i < 2; i++)
                {
                    Vector3 was = tails[i];
                    tails[i] += Vector3.ClampMagnitude(tails[i] - tailsWere[i], 0.03f) * 0.965f + Vector3.down * 5f * Step * Step;
                    tailsWere[i] = was;
                    Hang(i, from, along, length);
                }
            for (int i = 0; i < 2; i++)
            {
                Hang(i, from, along, length);
                Vector3 top = i == 0 ? from : tails[0], y = (top - tails[i]).normalized;
                tail[i].position = transform.TransformPoint((top + tails[i]) / 2f);
                tail[i].rotation = transform.rotation * Quaternion.LookRotation(Vector3.Cross(transform.InverseTransformDirection(book.right), y), y);
                tail[i].localScale = book.localScale;
            }
        }
    }
}
