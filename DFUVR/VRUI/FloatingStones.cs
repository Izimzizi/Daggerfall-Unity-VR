using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DFUVR
{
    // What the windows that stand before the player as things instead of on a tablet have in common (the spell maker's
    // SpellAltar, the potion maker's PotionCauldron): Stones, each with a picture and its writing painted on a PixelCanvas, on
    // a card of parchment floating in the air, on a slip or a wax seal on one, or on something else, pressed
    // by a pointing fingertip or the laser. PanelStandIn is where the rest of the mod asks for whichever is there.
    abstract class FloatingStones : MonoBehaviour
    {
        // A pixel of their pictures, and how far writing stands out
        protected const float Pixel = 0.0016f, LetterHeight = 0.0014f;
        // The shader lights what's upright less than what lies flat
        protected const float FloatingLight = 1.22f;
        // How far a card, a slip and a seal stand out, and go in
        protected const float FloatTravel = 0.006f, CardDepth = 0.0022f, SlipRise = 0.0018f, SlipTravel = 0.0016f, SealRise = 0.0042f, SealTravel = 0.0032f;
        protected const int SealWidth = 40;
        protected static readonly Color Gilt = new Color(2.25f, 1.55f, 0.42f), Brass = new Color(1.95f, 1.35f, 0.5f);
        protected static readonly Color GoldWax = new Color(1.85f, 1.12f, 0.2f), BlueWax = new Color(0.5f, 0.75f, 1.25f), RedWax = new Color(1.5f, 0.24f, 0.14f), GreenWax = new Color(0.55f, 1.05f, 0.42f);

        // Shown now, and can be pointed at and pressed now
        protected virtual bool Here(Stone s) { return true; }
        protected virtual bool Usable(Stone s) { return s.there && s.holder.gameObject.activeInHierarchy; }
        // A hand with its fingertip there points without its grip held
        protected virtual bool PointsBy(VRHand hand, Vector3 tip) { return false; }

        // ---- Stones ----

        protected class Stone
        {
            public Transform holder, body;
            public int w, h;
            // How far its face is behind the holder's plane, so far from its middle (one that isn't flat)
            public System.Func<float, float> surface = x => 0f;
            public float travel;
            // Paints it; null while it isn't there
            public System.Func<PixelCanvas> paint;
            // What pressing it does, and whether that opens something, which waits until the press has shown
            public System.Action press;
            public bool later;
            // Held, it goes on being pressed, the next time then
            public bool repeats;
            public float again;
            // It can be pressed now, and it's the chosen one
            public System.Func<bool> live, chosen;
            // It's held against its stop, though it can't be chosen (UpdatePress)
            public bool stopped;
            // This touch has pressed it: until it's let go it stays in, and doesn't refuse, though that may have been the last
            // thing it could do
            public bool taken;
            // The parts of it that are pressed by themselves, such as a line that's written on it: a finger over one of those
            // isn't on it
            public List<Stone> parts;
            // Fingers don't stop at it (the wheel's icons: UpdateWheel has their finger)
            public bool airy;
            // Where it floats (the altar's; those on its book or on another stone: null)
            public Vector3? home;
            // Which way it's turned there (null: to the eyes), how large it is, and how long it waits to come out (EmergeTimes)
            public Quaternion? facing;
            public float size = 1f, wait = -1f;
            // The step it's for, the stone it's on and how far it stands out of that, and whether it's a page or on one
            public int step;
            public Stone on;
            public float rise;
            public bool front;
            // Changes with what it shows (null: painted to see)
            public System.Func<int> key;
            // Changes with what it's a choice of
            public System.Func<int> anew;
            public int anewShown;
            // How much it sways in the air (1: an effect)
            public float swing;
            // It's round, it keeps its own picture (only its writing is painted), and all of it is in its picture
            public bool round, plain, inked;

            // A page of the book, or what's written on in chalk, both written on anew often: its picture, and that enlarged
            // (PaintPage, PaintChalk)
            public bool sheet;
            public Texture2D small;
            public RenderTexture large;

            public Material material;
            public MeshFilter letters;
            public Texture2D picture;
            public int painted, keyShown;
            public bool there, dirty, wanted;
            // How far it's out of the orb; below 0 it's waiting for those before it
            public float emerged;

            public float depth;
            public bool down, byLaser;
            public int finger = -1;
            public readonly float[] lastDepth = { 1f, 1f };
        }

        protected readonly List<Stone> stones = new List<Stone>();
        readonly List<Object> made = new List<Object>();
        protected Material stoneMaterial, letterMaterial, floatingLetters;

        // What a press does once it has shown, for one that opens something
        protected System.Action pending;
        protected float pendingAt;

        protected void RunPending()
        {
            if (pending == null || Time.unscaledTime < pendingAt) return;
            System.Action press = pending;
            pending = null;
            press();
        }

        // Goes when this does
        protected T Keep<T>(T thing) where T : Object { made.Add(thing); return thing; }

        protected static Transform Child(string name, Transform parent)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        protected Material NewMaterial(string name, Shader shader, int queue) { return Keep(new Material(shader) { name = "DFUVR Altar " + name, renderQueue = queue }); }

        protected void MakeMaterials()
        {
            stoneMaterial = NewMaterial("Stone", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            stoneMaterial.mainTexture = DFArt.Smooth(DFArt.StoneSlab(StoneBlock.TextureWidth, StoneBlock.TextureHeight, StoneBlock.FaceStoneBrightness));
            letterMaterial = NewMaterial("Writing", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            letterMaterial.mainTexture = Texture2D.whiteTexture;
            floatingLetters = Keep(new Material(letterMaterial) { name = "DFUVR Altar Floating Writing", color = Color.white * 1.3f });
        }

        protected void FreeStones()
        {
            foreach (Object o in made) if (o != null) Destroy(o);
            foreach (Stone s in stones)
            {
                if (s.picture != null) Destroy(s.picture);
                if (s.letters != null && s.letters.sharedMesh != null) Destroy(s.letters.sharedMesh);
            }
            laserStone = null;
        }

        protected static float Ease(float t) { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)); }

        protected Stone Make(string name, Transform parent, int w, int h, Mesh mesh, System.Func<PixelCanvas> paint)
        {
            var s = new Stone { w = w, h = h, paint = paint };
            s.holder = Child(name, parent);
            s.material = NewMaterial(name, VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            s.body = AutomapHologram.MeshChild("Stone", s.holder, Keep(mesh), s.material).transform;
            s.letters = AutomapHologram.MeshChild("Writing", s.body, null, letterMaterial).GetComponent<MeshFilter>();
            stones.Add(s);
            return s;
        }

        // Where a rect on a stone's picture is in the stone's space
        protected static Vector3 On(int w, int h, RectInt r, float z) { return new Vector3((r.x + r.width / 2f - w / 2f) * Pixel, (h / 2f - r.y - r.height / 2f) * Pixel, z); }

        // A name's own number, the same each time: what's torn off its card
        protected static int Seed(string name)
        {
            int h = 7;
            foreach (char c in name) h = (h * 31 + c) % 997;
            return h;
        }

        // A card bends towards the player at its ends
        protected static System.Func<float, float> Curl(int w, int seed)
        {
            float half = w * Pixel / 2f, much = 0.0026f + 0.0016f * (seed % 7) / 7f;
            return x => -much * Mathf.Pow(Mathf.Abs(x) / half, 2.4f);
        }

        protected Stone Card(Transform parent, string name, int w, int h, System.Func<PixelCanvas> paint)
        {
            int seed = Seed(name);
            System.Func<float, float> curl = Curl(w, seed);
            Stone s = Make(name, parent, w, h, AltarModel.Sheet(w, h, Pixel, CardDepth, BookArt.Depths(w, h, seed), curl), paint);
            s.surface = curl;
            s.inked = true;
            return s;
        }

        // Something on a page or a card
        protected Stone On(Stone on, string name, RectInt r, float rise, Mesh mesh, System.Func<PixelCanvas> paint, System.Action press, bool later, float travel)
        {
            Stone s = Make(name, on.body, r.width, r.height, mesh, paint);
            Vector3 at = On(on.w, on.h, r, 0f);
            s.holder.localPosition = new Vector3(at.x, at.y, on.surface(at.x) - rise);
            s.rise = rise;
            s.travel = travel;
            s.press = press;
            s.later = later;
            s.step = on.step;
            s.on = on;
            s.front = on.front;
            return s;
        }

        readonly Dictionary<string, Mesh> slipMeshes = new Dictionary<string, Mesh>();

        // A slip of parchment lying on it, bent as it is
        protected Stone Slip(Stone on, string name, RectInt r, System.Action<PixelCanvas, RectInt> paint, System.Action press, bool later)
        {
            float middle = On(on.w, on.h, r, 0f).x;
            System.Func<float, float> under = on.surface, bent = x => under(middle + x) - under(middle);
            // (those of one size over each other on a page share it: all pages are bent alike)
            string alike = on.front ? (on.holder.localPosition.x < 0f ? "left " : "right ") + r.x + " " + r.width + " " + r.height : null;
            Mesh sheet;
            if (alike == null || !slipMeshes.TryGetValue(alike, out sheet)) sheet = AltarModel.Sheet(r.width, r.height, Pixel, SlipRise + 0.001f, null, bent);
            if (alike != null) slipMeshes[alike] = sheet;
            Stone s = On(on, name, r, press != null ? SlipRise : SlipRise * 0.6f, sheet, () =>
            {
                var c = new PixelCanvas(r.width, r.height);
                paint(c, new RectInt(0, 0, r.width, r.height));
                return c;
            }, press, later, SlipTravel);
            s.surface = bent;
            s.inked = true;
            return s;
        }

        // A seal with a word pressed into it
        protected Stone Seal(Stone page, string name, int x, int y, System.Func<string> word, Color wax, System.Action press, bool later, int width = SealWidth)
        {
            var r = new RectInt(x - width / 2, y - width / 2, width, width);
            Stone s = On(page, name, r, SealRise, AltarModel.Seal(width / 2f * Pixel, Seed(name)), () =>
            {
                string[] lines = word().Split('|');
                var c = new PixelCanvas(width, 7 * lines.Length);
                for (int i = 0; i < lines.Length; i++) c.WriteCentred(width / 2, 1 + 7 * i, lines[i], PixelCanvas.Pale, PixelCanvas.Shadow);
                return c;
            }, press, later, SealTravel);
            float at = On(page.w, page.h, r, 0f).x, slope = (page.surface(at + 0.01f) - page.surface(at - 0.01f)) / 0.02f;
            s.holder.localRotation = Quaternion.LookRotation(new Vector3(-slope, 0f, 1f), Vector3.up);
            s.material.mainTexture = stoneMaterial.mainTexture;
            s.material.color = wax;
            s.round = s.plain = true;
            s.key = () => word().GetHashCode() | 1;
            return s;
        }

        // A fingertip (world) is over one of its parts
        static bool OverPart(Stone part, Vector3 tip)
        {
            if (!part.there) return false;
            Vector3 at = part.holder.InverseTransformPoint(tip);
            return Mathf.Abs(at.x) < part.w / 2f * Pixel && Mathf.Abs(at.y) < part.h / 2f * Pixel;
        }

        // ---- Painting ----

        // Those of the step that's on, at once or a few a frame: what's changed is out of date for a frame or two rather
        // than all of it late
        const float PaintTime = 3f;
        readonly System.Diagnostics.Stopwatch painting = new System.Diagnostics.Stopwatch();

        protected void Repaint(bool all)
        {
            painting.Reset();
            painting.Start();
            foreach (Stone s in stones)
            {
                if (!s.dirty || !Here(s)) continue;
                // (the icons' stones have no picture of their own)
                if (s.paint == null) { s.dirty = false; continue; }
                s.dirty = false;
                Paint(s);
                if (!all && painting.Elapsed.TotalMilliseconds > PaintTime) return;
            }
        }

        void Paint(Stone s)
        {
            if (s.key != null)
            {
                int key = s.key();
                if (s.there && key == s.keyShown && s.painted != 0) return;
                s.keyShown = key;
            }
            PixelCanvas c = s.paint();
            s.there = c != null;
            if (c == null) return;
            int hash = 17;
            unchecked { foreach (Color32 p in c.original) hash = hash * 31 + (p.r | p.g << 8 | p.b << 16); }
            if (c.chalk != null) hash ^= c.chalk.Hash;
            if (hash == s.painted) return;
            // (a choice that's another one now comes out of the orb anew)
            if (s.anew != null)
            {
                int now = s.anew();
                if (now != s.anewShown) s.emerged = 0f;
                if (now != s.anewShown) s.wanted = false;
                s.anewShown = now;
            }
            s.painted = hash;
            if (c.chalk != null)
            {
                PaintChalk(s, c);
                return;
            }
            if (!s.inked && s.letters.sharedMesh != null) Destroy(s.letters.sharedMesh);
            if (!s.inked) s.letters.sharedMesh = AltarModel.Letters(c, Pixel, LetterHeight);
            if (s.plain) return;
            if (s.front && s.on == null || s.sheet)
            {
                PaintPage(s, c);
                return;
            }
            if (s.picture != null) Destroy(s.picture);
            s.picture = DFArt.SmoothOn ? DFArt.SmoothCopy(c.flat, c.width, c.height, "DFUVR Stone Picture", TextureWrapMode.Clamp) : null;
            if (s.picture == null)
            {
                s.picture = new Texture2D(c.width, c.height, TextureFormat.ARGB32, false) { name = "DFUVR Stone Picture", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                s.picture.SetPixels32(c.flat);
                s.picture.Apply(false, true);
            }
            s.material.mainTexture = s.picture;
        }

        // A page's picture as DFArt.SmoothCopy makes one, but on the graphics card: a page is large, and written anew while
        // the laser goes from one choice to the next, or as something falls into the pot
        void PaintPage(Stone s, PixelCanvas c)
        {
            SetSmall(s, c);
            s.material.mainTexture = s.small;
            if (!DFArt.SmoothOn) return;
            MakeLarge(s, c, DFArt.SmoothScale);
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(s.small, s.large);
            RenderTexture.active = before;
            s.large.GenerateMips();
            s.material.mainTexture = s.large;
        }

        // What's written in chalk on its picture, or on what's behind it when it's plain
        void PaintChalk(Stone s, PixelCanvas c)
        {
            if (!s.plain) SetSmall(s, c);
            MakeLarge(s, c, ChalkSheet.Scale);
            c.chalk.Paint(s.small, s.large);
            s.material.mainTexture = s.large;
        }

        void SetSmall(Stone s, PixelCanvas c)
        {
            if (s.small == null) s.small = Keep(new Texture2D(c.width, c.height, TextureFormat.ARGB32, false) { name = "DFUVR Page", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
            s.small.SetPixels32(c.flat);
            s.small.Apply(false, false);
        }

        void MakeLarge(Stone s, PixelCanvas c, int times)
        {
            if (s.large != null) return;
            s.large = Keep(new RenderTexture(c.width * times, c.height * times, 0, RenderTextureFormat.ARGB32)
            {
                name = "DFUVR Page (large)", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
            });
        }

        // The graphics card can lose those
        protected void PaintLost()
        {
            foreach (Stone s in stones)
            {
                if (s.large == null || s.large.IsCreated()) continue;
                s.dirty = true;
                s.painted = 0;
            }
        }

        // ---- Pointing fingers ----

        // Each hand's, once a step: whether it points, and its fingertip as something facing that way meets it
        protected readonly bool[] points = new bool[2], tipKnown = new bool[2], tipThere = new bool[2], rawKnown = new bool[2];
        protected readonly Vector3[] tipFacing = new Vector3[2], tips = new Vector3[2], rawTips = new Vector3[2];

        protected void ReadHands()
        {
            for (int h = 0; h < 2; h++)
            {
                rawKnown[h] = HandSkeleton.TryGetFingertip((VRHand)h, out rawTips[h]);
                points[h] = VRUIInput.Pointing((VRHand)h) || rawKnown[h] && PointsBy((VRHand)h, rawTips[h]);
                tipKnown[h] = false;
            }
        }

        // A pointing hand's fingertip is this near a place (metres of the rig)
        protected bool NearTip(int h, Vector3 place, float reach)
        {
            return points[h] && rawKnown[h] && (rawTips[h] - place).sqrMagnitude < reach * reach * Var.worldScale * Var.worldScale;
        }

        protected bool TryGetTip(int h, Vector3 facing, out Vector3 tip)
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

        // ---- Pointing and pressing ----

        // The stone the active hand's laser is on
        protected static Stone laserStone;
        internal static void NoLaser() { laserStone = null; }

        // What a laser meets first, which it's on now (world)
        protected bool Meet(Transform aim, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            laserStone = null;
            if (WorldMenu.Hovering) return false;
            float nearest = 5f;
            foreach (Stone s in stones)
            {
                if (!Usable(s)) continue;
                // (in the stone's own size, so how far along the laser it is compares with the others)
                Vector3 o = s.holder.InverseTransformPoint(aim.position), d = s.holder.InverseTransformVector(aim.forward);
                if (d.z < 0.05f * d.magnitude) continue;
                float t = (s.depth - o.z) / d.z;
                Vector3 p = o + d * t;
                // (closer and closer to where it meets one that's bent)
                for (int i = 0; i < 4; i++)
                {
                    t = (s.depth + s.surface(Mathf.Clamp(p.x, -s.w * Pixel / 2f, s.w * Pixel / 2f)) - o.z) / d.z;
                    p = o + d * t;
                }
                float slack = s.press != null ? 0.001f : 0f;
                if (t <= 0f || t >= nearest || Mathf.Abs(p.x) > s.w * Pixel / 2f + slack || Mathf.Abs(p.y) > s.h * Pixel / 2f + slack) continue;
                if (s.round && new Vector2(p.x, p.y).magnitude > s.w * Pixel / 2f) continue;
                nearest = t;
                laserStone = s;
                point = s.holder.TransformPoint(p);
                normal = -s.holder.TransformDirection(new Vector3(s.surface(p.x - 0.002f) - s.surface(p.x + 0.002f), 0f, 0.004f).normalized);
            }
            return laserStone != null;
        }

        // A finger is let through something it has pushed against so far
        protected const float LetThrough = HandContact.PanelMaxBehind;

        // The share of its way in at which one is pressed
        const float Clicks = 0.65f;

        // How far one that can't be chosen now gives, as a share of the way one that can goes in
        protected const float Give = 0.35f;

        // The console's keys go the same way (AutomapConsole.PressKey). A card that can't be chosen now stops a finger too
        // (TryRest): it gives a little, stiffly, up against its stop, with a knock, and comes back. One that's only read
        // stops it where it is.
        protected void UpdatePress(Stone s, bool use, float dt)
        {
            bool was = s.down, live = use && s.press != null && (s.live == null || s.live()), refuses = use && !live && !s.taken && !s.front && s.press != null;
            if (!live && s.front) use = false;
            float pushed = 0f, pressedAt = s.travel * Clicks, reach = (s.w + s.h) / 2f * Pixel + 0.05f;
            VRHand by = VRUIInput.ActiveHand;
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                bool near = use && NearTip(h, s.holder.position, reach);
                if (near) MenuLaser.AtFinger((VRHand)h);
                if (!use || s.finger != h && !near || !TryGetTip(h, -s.holder.forward, out tip))
                {
                    s.lastDepth[h] = 1f;
                    if (s.finger == h) s.finger = -1;
                    continue;
                }
                bool part = false;
                if (s.parts != null) foreach (Stone p in s.parts) part |= OverPart(p, tip);
                tip = s.holder.InverseTransformPoint(tip);
                tip.z -= s.surface(Mathf.Clamp(tip.x, -s.w * Pixel / 2f, s.w * Pixel / 2f));
                float room = s.finger == h ? 0.008f : 0.001f;
                bool over = !part && Mathf.Abs(tip.x) < s.w * Pixel / 2f + room && Mathf.Abs(tip.y) < s.h * Pixel / 2f + room;
                if (s.finger == h) { if (!over || tip.z < 0f || tip.z > LetThrough) s.finger = -1; }
                else if (s.finger < 0 && over && s.lastDepth[h] < 0f && tip.z >= 0f)
                {
                    s.finger = h;
                    if (s.press == null) VRControls.Haptic((VRHand)h, 0.01f, 0.2f);
                }
                s.lastDepth[h] = tip.z;
                if (s.finger != h) continue;
                MenuLaser.AtFinger((VRHand)h);
                pushed = Mathf.Min(tip.z, s.travel);
                by = (VRHand)h;
            }
            bool laser = use && laserStone == s && s.finger < 0;
            if (s.press == null) return;
            if (laser && MenuLaser.PressDown(VRUIInput.ActiveHand)) s.byLaser = true;
            if (!laser || !MenuLaser.PressHeld(VRUIInput.ActiveHand)) s.byLaser = false;
            float most = refuses ? s.travel * Give : s.travel;
            if (s.finger >= 0) s.depth = refuses ? Mathf.Min(pushed * 0.5f, most) : pushed;
            else s.depth = Mathf.MoveTowards(s.depth, s.byLaser ? most : 0f, dt * Mathf.Max(0.08f, s.travel * 8f));
            s.body.localPosition = Vector3.forward * s.depth;
            bool stopped = refuses && (s.finger >= 0 ? s.stopped || s.depth >= most * 0.95f : s.byLaser);
            if (stopped && !s.stopped) ButtonPressEffect.Refuse(by);
            s.stopped = stopped;

            s.down = (live || s.taken) && (s.finger >= 0 ? s.depth >= pressedAt || was && s.depth > s.travel * (Clicks - 0.45f) : s.byLaser);
            if (!s.down) s.taken = false;
            if (s.down && was && live && s.repeats && Time.unscaledTime >= s.again)
            {
                s.again = Time.unscaledTime + 0.08f;
                VRControls.Haptic(by, 0.01f, 0.25f);
                s.press();
            }
            if (!s.down || was || pending != null) return;
            s.taken = true;
            s.again = Time.unscaledTime + 0.45f;
            VRControls.Haptic(by, 0.02f, 0.5f);
            // (DFU's own handlers make the click)
            if (!s.later) s.press();
            else
            {
                pending = s.press;
                pendingAt = Time.unscaledTime + 0.12f;
            }
        }

        // Where a pointing finger of this hand is stopped by what floats here: which way that faces, and how far past it the
        // real fingertip is (world metres). The drawn hand is held back so far.
        protected void Rest(VRHand hand, ref Vector3 front, ref float past)
        {
            Vector3 tip;
            foreach (Stone s in stones)
            {
                if (s.finger != (int)hand || s.front || !HandSkeleton.TryGetPokePoint(hand, -s.holder.forward, out tip)) continue;
                Vector3 at = s.holder.InverseTransformPoint(tip);
                float depth = (at.z - s.surface(Mathf.Clamp(at.x, -s.w * Pixel / 2f, s.w * Pixel / 2f)) - s.depth) * s.holder.lossyScale.z;
                if (depth <= past) continue;
                past = depth;
                front = -s.holder.forward;
            }
        }
    }
}
