using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // DFU's spell maker as an altar (one of its looks, Panel3D.SpellMakerLook, a temporary Debug switch, and the default): a
    // spellbook floating open before the player's chest (SpellAltar.Book.cs), light rising from it to an orb, the spell as it
    // stands: in its element's colour, larger with each effect. The effects go round the orb on a ring, the targets float in
    // an arc to its left and the elements to its right, a thread of light from the orb to the chosen ones, all of them torn
    // cards of parchment. The book has the name, the icon, the costs, Buy, New and Exit. All of these are Stones here, pressed
    // with the laser or a pointing fingertip, and press DFU's own buttons (SpellMakerState); its window goes on underneath,
    // not drawn (HidesWindow). A dialog of the window's comes up on the game's panel, and the altar sinks away until it's
    // gone. While an effect is chosen or its numbers are set (SpellEffects' steps, DFU's windows for them on top) it stays:
    // other cards come out of the orb, and a page of the book turns (SpellAltar.Effects.cs). The spell's icon is chosen the
    // same way (SpellAltar.Icons.cs), and its name is written in the book (SpellAltar.Name.cs).
    //
    // Placed as the window opens, from where the eyes are then: the altar's own space has them at its origin, z ahead. The book
    // can be carried from there by its sides, and the rest comes with it (SpellAltar.Carry.cs). It scales with the rig, being
    // under VRParent.
    partial class SpellAltar : FloatingStones
    {
        static SpellAltar instance;

        // A pixel of the headings floating over its columns
        const float HeadingPixel = 0.0019f;

        // How wide the light is where it comes from
        const float BowlRadius = 0.034f;

        // The orb, its radius with 0 to 3 effects, and the ring round it
        static readonly Vector3 OrbAt = new Vector3(0f, -0.135f, 0.57f);
        static readonly float[] orbSizes = { 0.026f, 0.046f, 0.054f, 0.062f };
        const float OrbitRadius = 0.135f, OrbitTilt = 65f;

        // The stones round it: on cylinders about the eyes, the effects' nearer (its ring passes behind them), the others in
        // rows
        const float Around = 0.56f, EffectsAround = 0.5f, RowGap = 0.037f;
        const int TargetWidth = 96, ElementWidth = 57, CardHeight = 20, EffectWidth = 114, EffectHeight = 37;
        const float RiseTime = 0.75f, SinkTime = 0.3f;

        static readonly Color[] elementColours =
        {
            new Color(1f, 0.52f, 0.13f), new Color(0.42f, 0.72f, 1f), new Color(0.42f, 0.86f, 0.22f), new Color(1f, 0.93f, 0.42f), new Color(0.76f, 0.42f, 1f),
        };
        static readonly Color noElement = new Color(0.62f, 0.66f, 0.74f);

        // ---- The window ----

        static bool failed;
        internal static void Retry() { failed = false; }

        internal static bool Available
        {
            get
            {
                return !failed && Panel3D.On && Var.isCalibrated && Var.VRCamera != null && Var.VRParent != null
                    && VRShaders.ConsoleStone != null && VRShaders.HologramBeam != null;
            }
        }

        // The spell maker that's open and shown as the altar, on top or under a dialog of its own; null: none
        static DaggerfallSpellMakerWindow Open
        {
            get
            {
                if (Panel3D.SpellMakerLook != Panel3D.SpellMakerAltar || !Available) return null;
                DaggerfallUI ui = VRUIInput.TrackedUI;
                if (ui == null || ui.UserInterfaceManager == null) return null;
                object window = ui.UserInterfaceManager.TopWindow;
                for (int i = 0; i < 8 && window != null; i++)
                {
                    if (window is DaggerfallSpellMakerWindow) return (DaggerfallSpellMakerWindow)window;
                    DaggerfallPopupWindow popup = window as DaggerfallPopupWindow;
                    window = popup != null ? popup.PreviousWindow : null;
                }
                return null;
            }
        }

        // This window is the open spell maker, or one of its steps
        static bool IsPart(object w, DaggerfallSpellMakerWindow open)
        {
            if (open == null || w == null) return false;
            if (ReferenceEquals(w, open)) return true;
            DaggerfallSpellMakerWindow maker;
            return SpellEffects.StepOf(w, out maker) != SpellEffects.Step.None && maker == open;
        }

        // The altar is there in place of the game's panel: its window, or a step of it, is on top
        internal static bool ReplacesPanel
        {
            get
            {
                DaggerfallSpellMakerWindow open = Open;
                return open != null && IsPart(VRUIInput.TrackedUI.UserInterfaceManager.TopWindow, open);
            }
        }

        // DFU doesn't draw this window: a dialog over it stands alone on the panel
        internal static bool HidesWindow(UserInterfaceWindow w)
        {
            return (w is DaggerfallSpellMakerWindow || SpellEffects.StepOf(w) != SpellEffects.Step.None) && IsPart(w, Open);
        }

        // Once a frame (PanelGrab)
        internal static void Ensure()
        {
            if (instance != null || Open == null) return;
            GameObject go = new GameObject("Spell Altar");
            go.transform.SetParent(Var.VRParent.transform, false);
            instance = go.AddComponent<SpellAltar>();
        }

        // The altar is shown for this window (SpellName)
        internal static bool Shows(object window) { return window != null && ReferenceEquals(Open, window); }

        // Back in front of the player
        internal static void Recenter()
        {
            if (instance != null && instance.shown) instance.Place();
        }

        // Something went wrong: the tablet for the rest of this session
        void Fail(string where, System.Exception e)
        {
            failed = true;
            Plugin.LoggerInstance.LogError("Spell altar, " + where + ": " + e);
            Destroy(gameObject);
        }

        // ---- Its stones ----

        readonly SpellMakerState state = new SpellMakerState();
        DaggerfallSpellMakerWindow window;
        int stateShown;

        // source: where the light comes from, along its -z
        Transform altar, book, source, orb, halo, orbit, light;
        readonly Transform[] threads = new Transform[2];
        Material bowlMaterial, orbMaterial, haloMaterial, orbitMaterial, lightMaterial, threadMaterial, iconMaterial;
        GameObject icon;
        ConsoleModel.Light cone;
        readonly Texture2D[] orbPictures = new Texture2D[SpellMakerState.Kinds + 1];

        bool shown;
        float grown, orbSize, spin;
        Color glow = noElement;

        // Those the light falls on, and how much
        readonly List<KeyValuePair<Material, float>> warmed = new List<KeyValuePair<Material, float>>();
        void Warm(Material m, float share) { warmed.Add(new KeyValuePair<Material, float>(m, share)); }

        void Awake()
        {
            UICamera.AddUI(gameObject);
            MakeMaterials();
            bowlMaterial = NewMaterial("Bowl Light", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            bowlMaterial.mainTexture = stoneMaterial.mainTexture;
            bowlMaterial.SetFloat("_Bright", 1f);
            orbMaterial = NewMaterial("Orb", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            haloMaterial = NewMaterial("Halo", VRShaders.HologramBeam, 2997);
            haloMaterial.SetFloat("_Streaks", 0.12f);
            orbitMaterial = NewMaterial("Orbit", VRShaders.HologramBeam, 2998);
            orbitMaterial.SetFloat("_Streaks", 0.35f);
            lightMaterial = NewMaterial("Light", VRShaders.HologramBeam, 2999);
            threadMaterial = NewMaterial("Thread", VRShaders.HologramBeam, 2999);
            threadMaterial.SetFloat("_Streaks", 0f);

            altar = Child("Altar", transform);
            carried = Child("Book", transform);
            book = Child("Floating", carried);
            grip = new PanelGrip(carried, TryGetBox);
            MakeBook();
            MakeColumns();
            MakeSteps();
            MakeOrb();
            MakeSparks();
            Show(false);
        }

        void Click(string tag)
        {
            Button b = SpellMakerState.Named(window, tag);
            if (b != null) b.TriggerMouseClick();
        }

        // The spell's icon, on its key
        void MakeIcon(Transform on, Vector3 at, Quaternion turn)
        {
            iconMaterial = VRShaders.MenuMaterial("DFUVR Altar Icon", 2995);
            if (iconMaterial == null) return;
            Keep(iconMaterial);
            icon = AutomapHologram.MeshChild("Picture", on, Keep(AltarModel.Picture(16f * Pixel)), iconMaterial);
            icon.transform.localPosition = at;
            icon.transform.localRotation = turn;
        }

        void PressIcon()
        {
            if (step == (int)SpellEffects.Step.Icon) SpellIcons.Back(iconList);
            else Press(SpellMakerState.Icon(window));
        }

        // A place on the cylinder round the eyes: degrees to the right, and the height
        static Vector3 OnCylinder(float azimuth, float height, float around = Around)
        {
            return new Vector3(Mathf.Sin(azimuth * Mathf.Deg2Rad) * around, height, Mathf.Cos(azimuth * Mathf.Deg2Rad) * around);
        }

        // How many degrees a width takes there
        static float Degrees(float width, float around = Around) { return width / around * Mathf.Rad2Deg; }

        Stone Floating(string name, int w, int h, Vector3 home, System.Func<PixelCanvas> paint, System.Action press, bool later)
        {
            Stone s = Card(altar, name, w, h, paint);
            s.home = home;
            s.material.color = Color.white * FloatingLight;
            s.letters.GetComponent<MeshRenderer>().sharedMaterial = floatingLetters;
            s.holder.localPosition = home;
            s.holder.localRotation = Quaternion.LookRotation(home, Vector3.up);
            s.travel = FloatTravel;
            s.press = press;
            s.later = later;
            return s;
        }

        void MakeColumns()
        {
            float gap = Degrees(0.018f), orbHalf = Degrees(orbSizes[3]), effect = Degrees(EffectWidth * Pixel, EffectsAround), target = Degrees(TargetWidth * Pixel), element = Degrees(ElementWidth * Pixel);
            float effectAt = orbHalf + gap * 0.6f + effect / 2f, targetAt = effectAt + effect / 2f + gap + target / 2f, elementAt = effectAt + effect / 2f + gap + element / 2f;
            // Each at a row's height, those at the ends nearer the middle: an arc
            float[] inwards = { 1.6f, 0.4f, 0f, 0.4f, 1.6f };
            for (int k = 0; k < SpellMakerState.Kinds; k++)
            {
                int i = k;
                float up = OrbAt.y + (2 - i) * RowGap;
                Stone t = Floating("Target " + i, TargetWidth, CardHeight, OnCylinder(inwards[i] - targetAt, up), () => Bar(TargetWidth, false, i), () => Press(SpellMakerState.Target(window, i)), false);
                t.swing = 0.3f;
                t.live = () => state.targets[i];
                t.chosen = () => state.target == i;
                t.key = () => 4 + (state.targets[i] ? 1 : 0) + (state.target == i ? 2 : 0);
                Stone e = Floating("Element " + i, ElementWidth, CardHeight, OnCylinder(elementAt - inwards[i], up), () => Bar(ElementWidth, true, i), () => Press(SpellMakerState.Element(window, i)), false);
                e.swing = 0.3f;
                e.live = () => state.elements[i];
                e.chosen = () => state.element == i;
                e.key = () => 4 + (state.elements[i] ? 1 : 0) + (state.element == i ? 2 : 0);
            }
            Say(SpellEffects.Step.None, PixelCanvas.Yellow, () => "TARGET", () => OnCylinder(inwards[0] - targetAt, OrbAt.y + 2.95f * RowGap));
            Say(SpellEffects.Step.None, PixelCanvas.Yellow, () => "ELEMENT", () => OnCylinder(elementAt - inwards[0], OrbAt.y + 2.95f * RowGap));

            // The effects: the first to its left, the second to its right, the third (or Add Effect until there are three)
            // over it
            // (these are their places while they don't go round it, SpellAltar.Motion.cs)
            effectAzimuth = effectAt;
            Vector3[] homes = { OnCylinder(-effectAt, OrbAt.y - 0.012f, EffectsAround), OnCylinder(effectAt, OrbAt.y - 0.012f, EffectsAround), OnCylinder(0f, OrbAt.y + orbSizes[3] + 0.024f + EffectHeight * Pixel / 2f, EffectsAround) };
            for (int k = 0; k < SpellMakerState.Slots; k++)
            {
                int i = k;
                effectHomes[i] = homes[i];
                effectStones[i] = Floating("Effect " + i, EffectWidth, EffectHeight, homes[i], () =>
                {
                    if (!state.Filled(i) && AddAt != i) return null;
                    var c = new PixelCanvas(EffectWidth, EffectHeight, 37 * i, 61 * i);
                    BookArt.Effect(state, c, i, Seed("Effect " + i));
                    return c;
                }, () => SpellMakerState.PressSlot(window, state.Filled(i) ? i : state.FirstFree), true);
                effectStones[i].swing = 1f;
                effectStones[i].key = () => state.effectsHash;
            }
        }

        // Which place Add Effect has: over the orb, unless an effect is there; -1: there are three
        int AddAt { get { return state.Filled(SpellMakerState.Slots - 1) ? state.FirstFree : SpellMakerState.Slots - 1; } }

        PixelCanvas Bar(int width, bool isElement, int i)
        {
            var c = new PixelCanvas(width, CardHeight, 53 * i + (isElement ? 120 : 0), 31 * i);
            BookArt.Bar(state, c, isElement, i, Seed((isElement ? "Element " : "Target ") + i));
            return c;
        }

        static void Press(Button b) { if (b != null) b.TriggerMouseClick(); }

        void MakeOrb()
        {
            orb = AutomapHologram.MeshChild("Orb", altar, Keep(AltarModel.Orb()), orbMaterial).transform;
            halo = AutomapHologram.MeshChild("Halo", altar, Keep(AltarModel.Halo()), haloMaterial).transform;
            orbit = AutomapHologram.MeshChild("Orbit", altar, Keep(AltarModel.Orbit(0.008f)), orbitMaterial).transform;
            orb.localPosition = halo.localPosition = orbit.localPosition = OrbAt;
            halo.localRotation = Quaternion.LookRotation(OrbAt, Vector3.up);
            orbit.localRotation = Quaternion.Euler(OrbitTilt, 0f, 0f);
            cone = new ConsoleModel.Light();
            light = AutomapHologram.MeshChild("Light", altar, Keep(cone.mesh), lightMaterial).transform;
            Mesh thread = Keep(AltarModel.Thread());
            for (int i = 0; i < 2; i++) threads[i] = AutomapHologram.MeshChild("Thread", altar, thread, threadMaterial).transform;
        }

        void OnDestroy()
        {
            FreeStones();
            grip.Release();
            foreach (Dial d in dials)
                if (d != null && d.number != null && d.number.sharedMesh != null) Destroy(d.number.sharedMesh);
            foreach (Saying said in sayings)
                if (said.filter != null && said.filter.sharedMesh != null) Destroy(said.filter.sharedMesh);
            FreeSheet();
            if (instance == this) instance = null;
        }

        void UpdateIcon()
        {
            if (icon == null) return;
            Button b = SpellMakerState.Icon(window);
            Texture2D source = b != null ? b.BackgroundTexture : null;
            Texture2D picture = source != null ? Panel3D.IconPicture(source) : null;
            if (icon.activeSelf != (picture != null)) icon.SetActive(picture != null);
            if (picture != null) iconMaterial.mainTexture = picture;
        }

        Texture2D OrbPicture()
        {
            int i = state.element + 1;
            if (orbPictures[i] == null)
                orbPictures[i] = Keep(DFArt.SmoothCopy(AltarModel.OrbPicture(i == 0 ? noElement : elementColours[i - 1], i), AltarModel.OrbWidth, AltarModel.OrbHeight, "DFUVR Altar Orb", TextureWrapMode.Repeat));
            return orbPictures[i];
        }

        // ---- Coming and going ----

        // Round the player as they stand and look now, nearer when a wall is where the orb would be
        void Place()
        {
            Transform head = Var.VRCamera.transform;
            Vector3 eye = transform.InverseTransformPoint(head.position);
            float yaw = ConsolePose.Yaw(transform.InverseTransformDirection(head.forward), transform.InverseTransformDirection(head.up));
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            float reach = Around + 0.08f;
            Vector3 edge = transform.TransformPoint(eye + turn * new Vector3(0f, OrbAt.y, reach));
            Vector3 pulled = transform.InverseTransformPoint(PanelGrab.PullIn(transform, head.position, edge)) - eye;
            float back = Mathf.Clamp(reach - Vector3.Dot(pulled, turn * Vector3.forward), 0f, 0.18f);
            altar.localPosition = eye - turn * Vector3.forward * back;
            altar.localRotation = turn;
            PlaceBook();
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
            DaggerfallSpellMakerWindow open = Open;
            if (open == null && grown <= 0f)
            {
                shown = false;
                Show(false);
                return;
            }
            bool top = open != null && ReplacesPanel;
            if (open != null)
            {
                window = open;
                state.Read(open);
                if (top) ReadStep();
                int hash = state.hash * 31 + stepHash;
                if (hash != stateShown || !shown)
                {
                    stateShown = hash;
                    foreach (Stone s in stones) s.dirty |= Here(s) && s.paint != null;
                }
                Repaint(!shown);
                UpdateIcon();
                if (!shown)
                {
                    Place();
                    shown = true;
                    foreach (Stone s in stones) { s.wanted = Here(s); s.emerged = s.wanted ? 1f : 0f; }
                    frontShown = spread;
                    frontAngle = 0f;
                    leafAt = -1f;
                    inked = 1f;
                }
            }
            if (!top) pending = null;
            grown = Mathf.MoveTowards(grown, top ? 1f : 0f, dt / (top ? RiseTime : SinkTime));
            Show(grown > 0f);
            if (grown <= 0f) return;

            // The book comes up first, then the orb, and the cards out of it one after the other
            ReadHands();
            CarryBook(top && grown >= 1f, dt);
            TurnPages(dt);
            Move(dt);
            // (one after the other as the altar comes up, and again as a step's come out of the orb)
            int floating = 0, waiting = 0, count = 0, which = 0;
            foreach (Stone s in stones) if (s.home != null && Here(s)) count++;
            foreach (Stone s in stones)
            {
                which++;
                bool visible = s.there;
                if (s.home != null)
                {
                    bool want = Here(s) && s.there && !(s.dirty && s.emerged <= 0f);
                    if (want && !s.wanted && s.emerged <= 0f) s.emerged = s.wait >= 0f ? -s.wait : -0.12f * waiting++;
                    s.wanted = want;
                    s.emerged = want ? Mathf.Min(1f, s.emerged + dt / EmergeTime) : Mathf.MoveTowards(Mathf.Max(0f, s.emerged), 0f, dt / ReturnTime);
                    float out1 = Mathf.Min(Ease((grown - 0.4f - (Here(s) ? 0.27f * floating++ / count : 0f)) / 0.33f), Ease(s.emerged));
                    visible = s.there && out1 > 0f;
                    Vector3 move;
                    Quaternion turn;
                    Swing(s, which, out move, out turn);
                    Quaternion facing = s.facing ?? Quaternion.LookRotation(s.home.Value, Vector3.up);
                    s.holder.localPosition = Vector3.Lerp(OrbAt, s.home.Value + facing * move, out1);
                    s.holder.localRotation = facing * turn;
                    s.holder.localScale = Vector3.one * Mathf.Max(0.001f, out1 * s.size);
                }
                if (s.holder.gameObject.activeSelf != visible) s.holder.gameObject.SetActive(visible);
            }
            UpdateSayings(dt);
            UpdateName();

            bool use = top && grown >= 1f;
            UpdateWheel(use, dt);
            foreach (Stone s in stones)
                if ((s.press != null || s.home != null) && !s.airy && Here(s)) UpdatePress(s, use && Usable(s), dt);
            UpdateDials(use, dt);
            RunPending();
            Shine(dt);
        }

        // ---- The light ----

        void Shine(float dt)
        {
            int effects = 0;
            for (int i = 0; i < SpellMakerState.Slots; i++) if (state.Filled(i)) effects++;
            Color colour = state.element >= 0 ? elementColours[state.element] : noElement;
            glow = Color.Lerp(glow, colour, 1f - Mathf.Exp(-dt / 0.12f));
            orbSize = Mathf.Lerp(orbSize, orbSizes[effects], 1f - Mathf.Exp(-dt / 0.15f));
            float lit = Ease((grown - 0.3f) / 0.4f), strength = lit * (effects == 0 ? 0.6f : 1f);
            float now = clock;
            // (the beams' streaks turn with it; the automap, which sets it too, isn't open now)
            Shader.SetGlobalVector("_DFUVRHoloSlice", new Vector4(0f, now, 0f, 0f));

            float size = orbSize * lit * (1f + 0.025f * Mathf.Sin(now * 2.1f) + 0.22f * pulse * pulse * Mathf.Sin((1f - pulse) * Mathf.PI));
            spin += dt * 14f;
            orbMaterial.mainTexture = OrbPicture();
            orbMaterial.SetColor("_Glow", new Color(glow.r, glow.g, glow.b) * 0.55f);
            orb.localScale = Vector3.one * Mathf.Max(0.0005f, size);
            orb.localRotation = Quaternion.Euler(18f, 0f, 0f) * Quaternion.Euler(0f, spin, 0f);
            halo.localScale = Vector3.one * Mathf.Max(0.0005f, size * 2.4f);
            haloMaterial.color = new Color(glow.r, glow.g, glow.b, 0.75f * strength);
            orbitMaterial.color = new Color(glow.r, glow.g, glow.b, 0.7f * lit);

            bowlMaterial.color = new Color(glow.r, glow.g, glow.b) * (0.35f + 0.75f * strength);
            foreach (KeyValuePair<Material, float> m in warmed) m.Key.SetColor("_Glow", new Color(glow.r, glow.g, glow.b) * m.Value * strength);
            ShineBook(strength);
            lightMaterial.color = new Color(glow.r, glow.g, glow.b, 0.42f * strength);
            if (light.gameObject.activeSelf != strength > 0f) light.gameObject.SetActive(strength > 0f);
            Matrix4x4 from = altar.worldToLocalMatrix * source.localToWorldMatrix;
            Vector3 low = from.MultiplyPoint3x4(Vector3.back * 0.001f);
            cone.Reach(low, from.MultiplyVector(Vector3.right) * BowlRadius, from.MultiplyVector(Vector3.up) * BowlRadius,
                OrbAt + Vector3.down * size * 0.25f, Vector3.right * size * 0.95f, Vector3.forward * size * 0.95f);
            UpdateSparks(low, size, lit, effects);

            // To the chosen ones, which shine a little themselves
            Transform[] to = { null, null };
            float[] half = { 0f, 0f };
            foreach (Stone s in stones)
            {
                if (s.chosen == null || !Here(s) || !s.there) continue;
                bool on = s.chosen() && s.emerged > 0.6f;
                if (s.press != null) s.material.SetColor("_Glow", on ? new Color(glow.r, glow.g, glow.b) * 0.22f * lit : Color.black);
                if (!on) continue;
                int side = s.home.Value.x < 0f ? 0 : 1;
                to[side] = s.holder;
                half[side] = s.w * Pixel / 2f;
            }
            threadMaterial.color = new Color(glow.r, glow.g, glow.b, 0.5f * Ease((grown - 0.8f) / 0.2f));
            for (int i = 0; i < 2; i++)
            {
                if (threads[i].gameObject.activeSelf != (to[i] != null)) threads[i].gameObject.SetActive(to[i] != null);
                if (to[i] == null) continue;
                // Behind the effects' stones, to its near edge
                Vector3 end = to[i].localPosition + to[i].localRotation * new Vector3(half[i] * (i == 0 ? 1f : -1f), 0f, CardDepth * 0.5f), start = OrbAt + Vector3.forward * 0.03f;
                threads[i].localPosition = start;
                threads[i].localRotation = Quaternion.LookRotation(end - start, Vector3.up);
                threads[i].localScale = new Vector3(0.0011f, 0.0011f, (end - start).magnitude);
            }
        }

        // ---- Pointing and pressing ----

        // What the laser is on, for VRUIInput while the altar is in the panel's place (world)
        internal static bool PointAt(Transform aim, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            NoLaser();
            return instance != null && instance.grown >= 1f && !instance.Reaching(VRUIInput.ActiveHand) && instance.Meet(aim, out point, out normal);
        }

        // Where a pointing finger of this hand is stopped by what floats here (the book is solid by itself, TryGetBox): which
        // way that faces, and how far past it the real fingertip is (world metres). The drawn hand is held back so far.
        internal static bool TryRest(VRHand hand, out Vector3 front, out float past)
        {
            front = Vector3.zero;
            past = 0f;
            if (instance == null || instance.grown < 1f || !ReplacesPanel) return false;
            instance.Rest(hand, ref front, ref past);
            instance.RestOnWheel(hand, ref front, ref past);
            return past > 0f;
        }
    }
}
