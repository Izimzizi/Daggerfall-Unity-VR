using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // The stone console the automaps' hologram comes from (AutomapVR): opening the map sends it out from the player to
    // chest height, where it opens a cone of light with the map in a globe of glass on top; closing the map takes both back.
    //   - It's held like a handheld game: a hand that grips it carries it by its own short side (PanelGrip, console), its
    //     thumb on the stone stick there, which leans as the controller's does. A holding hand's stick moves the map along,
    //     and a click of it puts the player back in the middle (AutomapVR). Both hands holding it, the left one's moves and
    //     the right one's turns and zooms. Nobody holding it, either hand's stick moves the map.
    //   - The globe stands over its light, and moves, tilts and turns as it does (ConsolePose); the map in it turns with it
    //     too, but faces the eyes (GlobePose). Let go, the console stays where it is, facing the eyes and at its usual lean
    //     again. Where the globe is, how the map lies in it and where the console comes out are set on the settings window's
    //     Automap page, live.
    //   - Its few stone keys (Up and Down, or in a town larger and smaller; the player in the middle; Exit) are in a row
    //     under the light. The laser and any pointing fingertip press them.
    //   - In a town a leaf with the legend of the houses' colours slides out of its lower side.
    // While a dialog of the map's is open (a note's text) the hologram goes out and the console waits.
    public class AutomapConsole : MonoBehaviour
    {
        static AutomapConsole instance;

        // The nearest to the eyes a wall behind it brings it (the player's metres)
        const float LeastAhead = 0.24f;
        const float FlyTime = 0.6f, BackTime = 0.35f, OpenTime = 0.55f, ShutTime = 0.2f;
        // How far its sticks lean (degrees)
        const float Lean = 21f;
        const int LightQueue = 2999;

        // What its sticks and keys ask for now: degrees a second, and from -1 to 1 (ZoomSpeed is how fast 1 is, e-folds a
        // second); Floors is Up's and Down's
        const float TurnSpeed = 110f;
        internal const float ZoomSpeed = 1.5f;
        internal static float Turning { get; private set; }
        internal static float Zooming { get; private set; }
        internal static float Floors { get; private set; }
        // Where a stick moves the map along: right and away, up to 1
        internal static Vector2 Moving { get; private set; }

        // globe: the hologram's space (HologramView)
        Transform console, globe, rim, legend;
        readonly Transform[] sticks = new Transform[2];
        Transform glassFar, glassNear;
        Material stoneMaterial, goldMaterial, ringMaterial, lightMaterial, rimMaterial, glassFarMaterial, glassNearMaterial;
        readonly Material[] legendMaterials = new Material[3];
        float glassLit;
        ConsoleModel.Light lightMesh;
        PanelGrip grip;
        AutomapHologram hologram;
        readonly List<Object> made = new List<Object>();

        // How far it has flown out, how far the hologram has opened, and how far the legend is out (0 to 1)
        float flown, grown, legendOut;
        bool wanted;
        // The flight's ends, in VRParent's space
        Vector3 near, far;
        Quaternion farTurn;
        // How the globe is turned (VRParent's space), and which way the console faces when nobody holds it (degrees)
        readonly GlobePose pose = new GlobePose();
        float heading;
        bool wasHeld;
        // Each stick as it's shown: where it leans, and how far it's pressed in (0 to 1)
        readonly Vector2[] stickShown = new Vector2[2];
        readonly float[] stickIn = new float[2];

        // Once a frame (PanelGrab): there's a map to show and no console yet
        internal static void Ensure()
        {
            if (instance != null || AutomapVR.Open == null) return;
            GameObject go = new GameObject("Automap Console");
            go.transform.SetParent(Var.VRParent.transform, false);
            instance = go.AddComponent<AutomapConsole>();
        }

        void Awake()
        {
            UICamera.AddUI(gameObject);
            stoneMaterial = Keep(new Material(VRShaders.ConsoleStone) { name = "DFUVR Console Stone", renderQueue = StoneBlock.OpaqueQueue });
            stoneMaterial.mainTexture = DFArt.Smooth(DFArt.StoneSlab(StoneBlock.TextureWidth, StoneBlock.TextureHeight, StoneBlock.FaceStoneBrightness));
            goldMaterial = Keep(new Material(VRShaders.ConsoleStone) { name = "DFUVR Console Writing", renderQueue = StoneBlock.OpaqueQueue });
            goldMaterial.mainTexture = Texture2D.whiteTexture;
            ringMaterial = Keep(new Material(VRShaders.ConsoleStone) { name = "DFUVR Console Ring", renderQueue = StoneBlock.OpaqueQueue });
            ringMaterial.mainTexture = stoneMaterial.mainTexture;
            ringMaterial.SetFloat("_Bright", 1f);
            lightMaterial = Keep(new Material(VRShaders.HologramBeam) { name = "DFUVR Console Light", renderQueue = LightQueue });
            rimMaterial = Keep(new Material(VRShaders.HologramBeam) { name = "DFUVR Hologram Rim", renderQueue = LightQueue });
            rimMaterial.SetFloat("_Streaks", 0f);

            console = Child("Console", transform);
            AutomapHologram.MeshChild("Stone", console, Keep(ConsoleModel.Body()), stoneMaterial);
            AutomapHologram.MeshChild("Ring", console, Keep(ConsoleModel.Ring()), ringMaterial);
            Mesh stick = Keep(ConsoleModel.Stick());
            for (int h = 0; h < 2; h++)
            {
                sticks[h] = AutomapHologram.MeshChild("Stick", console, stick, stoneMaterial).transform;
                sticks[h].localPosition = ConsoleModel.StickAt(h == (int)VRHand.Right);
            }
            MakeKeys();
            MakeLegend();

            globe = Child("Hologram", transform);
            lightMesh = new ConsoleModel.Light();
            AutomapHologram.MeshChild("Light", globe, Keep(lightMesh.mesh), lightMaterial);
            rim = AutomapHologram.MeshChild("Rim", globe, Keep(ConsoleModel.Rim(HologramFrame.FullRadius, 0.0012f)), rimMaterial).transform;
            Mesh ball = Keep(ConsoleModel.Ball());
            glassFarMaterial = Glass("Far", 0f, 1f, FarGlassQueue);
            glassNearMaterial = Glass("Near", 1f, 2f, NearGlassQueue);
            glassFar = AutomapHologram.MeshChild("Glass Far", globe, ball, glassFarMaterial).transform;
            glassNear = AutomapHologram.MeshChild("Glass Near", globe, ball, glassNearMaterial).transform;
            hologram = new AutomapHologram(globe);

            grip = new PanelGrip(console, Box) { console = true };
            PutAway();
        }

        // The far glass is drawn before the map, the near glass after it but before the signs (AutomapHologram)
        const int FarGlassQueue = 2995, NearGlassQueue = 3000;

        // cull: 1 leaves its near side out, 2 its far side
        Material Glass(string name, float kind, float cull, int queue)
        {
            Material m = Keep(new Material(VRShaders.HologramShell) { name = "DFUVR Globe " + name, renderQueue = queue });
            m.SetFloat("_Kind", kind);
            m.SetFloat("_Cull", cull);
            return m;
        }

        T Keep<T>(T thing) where T : Object { made.Add(thing); return thing; }

        static Transform Child(string name, Transform parent)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        void OnDestroy()
        {
            if (grip != null) grip.Release();
            if (hologram != null) hologram.Destroy();
            foreach (Object o in made) if (o != null) Destroy(o);
            Turning = Zooming = Floors = 0f;
            Moving = Vector2.zero;
            LaserOnKey = false;
            if (instance == this) instance = null;
        }

        void PutAway()
        {
            flown = grown = legendOut = 0f;
            console.gameObject.SetActive(false);
            globe.gameObject.SetActive(false);
        }

        // Its box for the hands (PanelGrip)
        bool Box(out HandContact.SolidBox box)
        {
            box = default(HandContact.SolidBox);
            if (!console.gameObject.activeInHierarchy) return false;
            float scale = Var.worldScale;
            box.right = console.right;
            box.up = console.forward;
            box.normal = console.up;
            box.width = ConsoleModel.Width * scale;
            box.height = ConsoleModel.Height * scale;
            box.depth = ConsoleModel.Thickness * scale;
            box.corner = console.position - (box.right * box.width + box.up * box.height) * 0.5f;
            return true;
        }

        // ---- Coming and going ----

        static float Ease(float t) { return Mathf.SmoothStep(0f, 1f, t); }

        // The player's middle, where it comes from (VRParent's space)
        Vector3 Body()
        {
            Transform head = Var.VRCamera.transform;
            Vector3 at = transform.InverseTransformPoint(head.position);
            return at + Quaternion.Euler(0f, HeadYaw(), 0f) * Vector3.forward * 0.1f + Vector3.down * 0.5f;
        }

        float HeadYaw()
        {
            Transform head = Var.VRCamera.transform;
            return ConsolePose.Yaw(transform.InverseTransformDirection(head.forward), transform.InverseTransformDirection(head.up));
        }

        // In front of the player's chest, seated or standing, nearer when a wall is where it or the hologram would be
        void FindPlace(out Vector3 place, out float yaw)
        {
            Transform head = Var.VRCamera.transform;
            Vector3 eye = transform.InverseTransformPoint(head.position);
            yaw = HeadYaw();
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float below = ConsolePose.Get(ConsolePose.Value.Below) * 0.01f, ahead = ConsolePose.Get(ConsolePose.Value.Ahead) * 0.01f;
            Vector3 middle = ConsolePose.AtRest(0f) * OverLight;
            float reach = ahead + Mathf.Max(ConsoleModel.Height * 0.5f, middle.z + HologramFrame.FullRadius);
            Vector3 edge = transform.TransformPoint(eye + forward * reach + Vector3.up * (middle.y - below));
            Vector3 pulled = transform.InverseTransformPoint(PanelGrab.PullIn(transform, head.position, edge)) - eye;
            ahead = Mathf.Max(LeastAhead, ahead - (reach - Vector3.Dot(pulled, forward)));
            place = eye + forward * ahead + Vector3.down * below;
        }

        // Back in front of the player (Recenter, and the settings window's Automap page changing where that is)
        internal static void Recenter()
        {
            if (instance == null || !instance.wanted || instance.grip.Held) return;
            instance.Launch(true);
        }

        void Launch(bool there)
        {
            FindPlace(out far, out heading);
            farTurn = ConsolePose.AtRest(heading);
            pose.Reset(farTurn, ToEyes(far + farTurn * OverLight));
            wasHeld = false;
            near = Body();
            if (there && flown >= 1f)
            {
                console.localRotation = farTurn;
                console.localPosition = far;
            }
            console.gameObject.SetActive(true);
        }

        // Which way it faces the eyes from where it is; as it does now when it's right under them
        float FacingEyes()
        {
            Vector3 to = console.localPosition - transform.InverseTransformPoint(Var.VRCamera.transform.position);
            to.y = 0f;
            return to.magnitude > 0.12f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : ConsolePose.Heading(console.localRotation);
        }

        void Update()
        {
            try
            {
                VRUIInput.Poll();
                // (making a town's models holds a frame up: the console doesn't jump over its flight then)
                Step(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            }
            catch (System.Exception e)
            {
                AutomapVR.Fail("console", e);
                grip.Release();
                PutAway();
            }
        }

        void Step(float dt)
        {
            Turning = Zooming = Floors = 0f;
            Moving = Vector2.zero;
            if (Var.VRCamera == null)
            {
                grip.Release();
                PutAway();
                wanted = false;
                return;
            }
            bool was = wanted;
            wanted = AutomapVR.Open != null;
            if (!wanted && flown <= 0f)
            {
                if (console.gameObject.activeSelf) PutAway();
                return;
            }
            bool top = wanted && AutomapVR.ReplacesPanel;
            if (wanted && !was) Launch(false);
            if (!wanted && was)
            {
                // Back from where it is
                grip.Release();
                near = Body();
                far = flown > 0.1f ? near + (console.localPosition - near) / Ease(flown) : console.localPosition;
                farTurn = console.localRotation;
            }

            if (flown < 1f || !wanted)
            {
                flown = Mathf.MoveTowards(flown, wanted ? 1f : 0f, dt / (wanted ? FlyTime : BackTime));
                if (!wanted) near = Body();
                float t = Ease(flown);
                console.localPosition = Vector3.Lerp(near, far, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.05f;
                // A turn about itself on the way
                console.localRotation = Quaternion.Euler(0f, (t - 1f) * (wanted ? 360f : -180f), 0f) * farTurn;
                console.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(t * 1.6f));
            }
            bool there = wanted && flown >= 1f;
            grown = Mathf.MoveTowards(grown, there && top ? 1f : 0f, dt / (there && top ? OpenTime : ShutTime));

            if (there)
            {
                grip.Update();
                if (!grip.Held)
                {
                    // Let go: level again and facing the player, where it is
                    if (wasHeld) heading = FacingEyes();
                    console.localRotation = Quaternion.Slerp(console.localRotation, ConsolePose.AtRest(heading), 1f - Mathf.Exp(-dt / 0.12f));
                }
                wasHeld = grip.Held;
                // The globe goes with it, and the map in it faces the eyes; not while a hand has hold of it
                pose.Follow(console.localRotation, ToEyes(console.localPosition + console.localRotation * OverLight), AutomapVR.Spun, dt);
            }
            // Its middle stays where it is as it grows
            HologramFrame frame = AutomapVR.Frame;
            frame.radius = HologramFrame.FullRadius * Ease(grown);
            Vector3 middle = console.localPosition + console.localRotation * OverLight;
            globe.localRotation = pose.Map;
            globe.localPosition = middle - globe.localRotation * frame.Centre;

            UpdateSticks(there && top, dt);
            UpdateKeys(there && top, dt);
            UpdateLegend(there && top, dt);
        }

        // The middle of its light, in its own space
        static readonly Vector3 Light = new Vector3(0f, ConsoleModel.RingOver, ConsoleModel.LightUp);

        // The globe's middle there
        static Vector3 OverLight { get { return Light + ConsolePose.ToGlobe; } }

        // To the eyes from a place in VRParent's space
        Vector3 ToEyes(Vector3 from) { return transform.InverseTransformPoint(Var.VRCamera.transform.position) - from; }

        // ---- The sticks ----

        static float Pushed(float along, float across)
        {
            // Pushing it one way doesn't bring a little of the other along
            float dead = 0.18f + 0.3f * Mathf.Abs(across);
            float v = Mathf.Clamp01((Mathf.Abs(along) - dead) / (1f - dead));
            return Mathf.Sign(along) * v * (0.35f + 0.65f * v);
        }

        void UpdateSticks(bool use, float dt)
        {
            Vector2 move = Vector2.zero, turn = Vector2.zero;
            bool both = PanelGrip.HoldsConsole(VRHand.Left) && PanelGrip.HoldsConsole(VRHand.Right);
            for (int h = 0; h < 2; h++)
            {
                // Those of the hands that hold it; without one, either's
                VRHand hand = (VRHand)h;
                bool holds = PanelGrip.HoldsConsole(hand), uses = use && (grip.Held ? holds : !WorldMenu.Hovering);
                Vector2 pushed = uses ? Vector2.ClampMagnitude(VRControls.Stick(hand), 1f) : Vector2.zero;
                if (uses && VRControls.StickClicked(hand))
                {
                    VRControls.Haptic(hand, 0.02f, 0.5f);
                    ButtonPressEffect.PlayClick();
                    AutomapVR.Centre();
                }
                if (both && hand == VRHand.Right) turn = pushed;
                else if (pushed.sqrMagnitude > move.sqrMagnitude) move = pushed;

                // The stone stick leans the way the thumb pushes, and the drawn thumb goes with it
                stickShown[h] = Vector2.Lerp(stickShown[h], pushed, 1f - Mathf.Exp(-dt / 0.025f));
                stickIn[h] = Mathf.MoveTowards(stickIn[h], uses && VRControls.StickPressed(hand) ? 1f : 0f, dt / 0.05f);
                Vector3 way = new Vector3(stickShown[h].x, 0f, stickShown[h].y);
                Transform stick = sticks[h];
                stick.localPosition = ConsoleModel.StickAt(hand == VRHand.Right) + Vector3.down * 0.002f * stickIn[h];
                stick.localRotation = way.magnitude < 1e-3f ? Quaternion.identity : Quaternion.AngleAxis(Lean * Mathf.Min(1f, way.magnitude), Vector3.Cross(Vector3.up, way));
                if (holds) PanelGrip.Thumb(hand, stick.TransformPoint(Vector3.up * ConsoleModel.StickTop), stick.up);
            }
            float far = Mathf.Clamp01((move.magnitude - 0.18f) / 0.82f);
            Moving = move.normalized * far * (0.3f + 0.7f * far);
            Turning = Pushed(turn.x, turn.y) * TurnSpeed;
            Zooming = Pushed(turn.y, turn.x);
        }

        // ---- The keys ----

        enum Use { Up, Down, Centre, Exit }

        class Key
        {
            public Use use;
            public float width;
            public Transform holder, body;
            public GameObject mark, townMark;
            public float sunk;
            public bool down, byLaser;
            public int finger = -1;
            public readonly float[] lastDepth = { 1f, 1f };
        }

        const float KeyTravel = 0.0038f, KeyPressed = 0.0026f, MarkPixel = 0.0013f, MarkHeight = 0.0011f;

        readonly List<Key> keys = new List<Key>();
        float exitAt = -1f;

        static readonly string[] upArt = { "....#....", "...###...", "..#####..", ".#######.", "#########" };
        static readonly string[] downArt = { "#########", ".#######.", "..#####..", "...###...", "....#...." };
        static readonly string[] plusArt = { "...##...", "...##...", "...##...", "########", "########", "...##...", "...##...", "...##..." };
        static readonly string[] minusArt = { "########", "########" };
        static readonly string[] centreArt = { "...###...", ".##...##.", ".#.....#.", "#...#...#", "#..###..#", "#...#...#", ".#.....#.", ".##...##.", "...###..." };
        static readonly string[] crossArt = { "#...#", ".#.#.", "..#..", ".#.#.", "#...#" };

        void MakeKeys()
        {
            AddKey(Use.Up, Color.white, Mark(upArt), Mark(plusArt));
            AddKey(Use.Down, Color.white, Mark(downArt), Mark(minusArt));
            AddKey(Use.Centre, Color.white, Mark(centreArt), null);
            AddKey(Use.Exit, new Color(0.86f, 0.24f, 0.17f), Mark("EXIT", MarkPixel, float.MaxValue), null);
        }

        void AddKey(Use use, Color tint, Mesh mark, Mesh townMark)
        {
            int number = keys.Count;
            Key key = new Key { use = use, width = ConsoleModel.KeyWidths[number] };
            // Its face looks out of the console: its own space has that at z 0, towards -z
            key.holder = Child(use.ToString(), console);
            key.holder.localPosition = ConsoleModel.KeyAt(number);
            key.holder.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            key.body = AutomapHologram.MeshChild("Stone", key.holder, Keep(ConsoleModel.Key(key.width, ConsoleModel.KeyHeight, tint, number + 1)), stoneMaterial).transform;
            key.mark = AutomapHologram.MeshChild("Mark", key.body, mark, goldMaterial);
            key.mark.transform.localRotation = Quaternion.Inverse(key.holder.localRotation);
            if (townMark != null)
            {
                key.townMark = AutomapHologram.MeshChild("Town Mark", key.body, townMark, goldMaterial);
                key.townMark.transform.localRotation = key.mark.transform.localRotation;
            }
            keys.Add(key);
        }

        // A sign's raised writing from a drawing of its pixels
        Mesh Mark(string[] art)
        {
            int w = art[0].Length, h = art.Length;
            var on = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) on[(h - 1 - y) * w + x] = art[y][x] == '#';
            return Keep(ConsoleModel.Writing(on, w, h, MarkPixel, MarkHeight));
        }

        // Raised letters in Daggerfall's font, no wider than this
        Mesh Mark(string text, float pixel, float widest)
        {
            float width;
            return Mark(text, pixel, widest, out width);
        }

        Mesh Mark(string text, float pixel, float widest, out float width)
        {
            Texture2D letters = DFArt.Text(text);
            Color32[] from = DFArt.TextPixels(letters);
            width = 0f;
            if (from == null) return Mark(crossArt);
            var on = new bool[from.Length];
            for (int i = 0; i < on.Length; i++) on[i] = from[i].a > 127;
            pixel = Mathf.Min(pixel, widest / letters.width);
            width = letters.width * pixel;
            return Keep(ConsoleModel.Writing(on, letters.width, letters.height, pixel, MarkHeight));
        }

        // Which key a laser is on, its place and facing there (world)
        bool KeyAt(Transform aim, out Key at, out Vector3 point, out Vector3 normal)
        {
            at = null;
            point = normal = Vector3.zero;
            float nearest = float.MaxValue;
            if (!console.gameObject.activeInHierarchy || grown < 1f) return false;
            foreach (Key key in keys)
            {
                Vector3 o = key.holder.InverseTransformPoint(aim.position), d = key.holder.InverseTransformDirection(aim.forward);
                if (d.z < 0.05f) continue;
                float t = (key.sunk - o.z) / d.z;
                Vector3 p = o + d * t;
                if (t <= 0f || t >= nearest || t > 5f || Mathf.Abs(p.x) > key.width / 2f + 0.0015f || Mathf.Abs(p.y) > ConsoleModel.KeyHeight / 2f + 0.002f) continue;
                nearest = t;
                at = key;
                point = key.holder.TransformPoint(p);
                normal = -key.holder.forward;
            }
            return at != null;
        }

        internal static bool OnKey(Transform aim)
        {
            Key key;
            Vector3 point, normal;
            return instance != null && instance.KeyAt(aim, out key, out point, out normal);
        }

        // The active hand's laser is on one of the keys
        internal static bool LaserOnKey { get; private set; }
        Key laserKey;
        static readonly Vector2 Nowhere = new Vector2(-5000f, -5000f);

        // What the laser is on, for VRUIInput while the hologram is in the panel's place: a key, or the map. cursor: where
        // the pointer is for DFU's window (nothing of it is under a key)
        internal static bool PointAt(Transform aim, out Vector3 point, out Vector3 normal, out Vector2 cursor)
        {
            point = normal = Vector3.zero;
            cursor = Nowhere;
            LaserOnKey = false;
            if (instance == null) return false;
            LaserOnKey = instance.KeyAt(aim, out instance.laserKey, out point, out normal);
            if (LaserOnKey) return true;
            float distance;
            if (!AutomapVR.LaserHit(aim, out point, out normal, out distance)) return false;
            cursor = AutomapVR.MapCursor;
            return true;
        }

        // Nothing is pointed at any more (a poll without a laser)
        internal static void NoLaser() { LaserOnKey = false; }

        void UpdateKeys(bool use, float dt)
        {
            bool town = AutomapVR.ShowsTown;
            foreach (Key key in keys)
            {
                bool swapped = town && key.townMark != null;
                Show(key.mark.transform, !swapped);
                if (key.townMark != null) Show(key.townMark.transform, swapped);
            }
            if (grown <= 0f) exitAt = -1f;
            foreach (Key key in keys) PressKey(key, use && grown >= 1f, dt);
            if (exitAt >= 0f && Time.unscaledTime >= exitAt)
            {
                exitAt = -1f;
                AutomapVR.Close();
            }
        }

        void PressKey(Key key, bool use, float dt)
        {
            bool was = key.down;
            float pushed = 0f;
            VRHand by = VRUIInput.ActiveHand;
            // A fingertip pushes it from in front
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                if (!use || !VRUIInput.Pointing((VRHand)h) || !HandSkeleton.TryGetPokePoint((VRHand)h, -key.holder.forward, out tip))
                {
                    key.lastDepth[h] = 1f;
                    if (key.finger == h) key.finger = -1;
                    continue;
                }
                tip = key.holder.InverseTransformPoint(tip);
                float room = key.finger == h ? 0.008f : 0.0015f;
                bool over = Mathf.Abs(tip.x) < key.width / 2f + room && Mathf.Abs(tip.y) < ConsoleModel.KeyHeight / 2f + room;
                if (key.finger == h) { if (!over || tip.z < 0f || tip.z > 0.08f) key.finger = -1; }
                else if (key.finger < 0 && over && key.lastDepth[h] < 0f && tip.z >= 0f) key.finger = h;
                key.lastDepth[h] = tip.z;
                if (over && tip.z > -0.05f && tip.z < 0.08f) MenuLaser.AtFinger((VRHand)h);
                if (key.finger != h) continue;
                pushed = Mathf.Min(tip.z, KeyTravel);
                by = (VRHand)h;
            }
            // Or the laser's trigger holds it
            bool laser = use && LaserOnKey && laserKey == key && key.finger < 0;
            if (laser && MenuLaser.PressDown(VRUIInput.ActiveHand)) key.byLaser = true;
            if (!laser || !MenuLaser.PressHeld(VRUIInput.ActiveHand)) key.byLaser = false;
            if (key.finger >= 0) key.sunk = pushed;
            else key.sunk = Mathf.MoveTowards(key.sunk, key.byLaser ? KeyTravel : 0f, dt * 0.08f);
            key.body.localPosition = Vector3.forward * key.sunk;

            key.down = key.finger >= 0 ? key.sunk >= KeyPressed || (was && key.sunk > 0.0008f) : key.byLaser;
            if (key.down && !was)
            {
                VRControls.Haptic(by, 0.02f, 0.5f);
                ButtonPressEffect.PlayClick();
                if (key.use == Use.Centre) AutomapVR.Centre();
                // Once its press has shown
                if (key.use == Use.Exit) exitAt = Time.unscaledTime + 0.12f;
            }
            if (key.down && key.use == Use.Up) Floors = 1f;
            if (key.down && key.use == Use.Down) Floors = -1f;
        }

        // ---- The town's legend ----

        static readonly string[] legendNames = { "GUILDS", "SHOPS", "TAVERNS" };

        void MakeLegend()
        {
            legend = AutomapHologram.MeshChild("Legend", console, Keep(ConsoleModel.Legend()), stoneMaterial).transform;
            Mesh tile = Keep(ConsoleModel.Tile(0.0085f, 0.0022f));
            for (int i = 0; i < legendNames.Length; i++)
            {
                float up = -ConsoleModel.LegendHeight / 2f + (1 - i) * 0.0145f;
                legendMaterials[i] = Keep(new Material(goldMaterial) { name = "DFUVR Console Legend" });
                AutomapHologram.MeshChild("Colour", legend, tile, legendMaterials[i]).transform.localPosition = new Vector3(-0.038f, 0f, up);
                float width;
                Mesh name = Mark(legendNames[i], 0.0015f, 0.07f, out width);
                AutomapHologram.MeshChild("Name", legend, name, goldMaterial).transform.localPosition = new Vector3(-0.0285f + width / 2f, 0f, up);
            }
        }

        // Out of the console's lower side while it shows a town
        void UpdateLegend(bool use, float dt)
        {
            legendOut = Mathf.MoveTowards(legendOut, use && grown >= 1f && AutomapVR.ShowsTown ? 1f : 0f, dt / 0.35f);
            Show(legend, legendOut > 0f);
            if (legendOut <= 0f) return;
            legend.localPosition = new Vector3(0f, -ConsoleModel.LegendUnder, Mathf.Lerp(ConsoleModel.LegendHeight / 2f, 0.003f - ConsoleModel.Height / 2f, Ease(legendOut)));
            // DFU's colours, which players can set
            legendMaterials[0].color = Opaque(DaggerfallUnity.Settings.AutomapTempleColor);
            legendMaterials[1].color = Opaque(DaggerfallUnity.Settings.AutomapShopColor);
            legendMaterials[2].color = Opaque(DaggerfallUnity.Settings.AutomapTavernColor);
        }

        static Color Opaque(Color c) { return new Color(c.r, c.g, c.b, 1f); }

        // ---- The light and what stands in it ----

        void LateUpdate()
        {
            if (!console.gameObject.activeSelf) return;
            try { Shine(); }
            catch (System.Exception e)
            {
                AutomapVR.Fail("drawing", e);
                grip.Release();
                PutAway();
            }
        }

        void Shine()
        {
            float g = Ease(grown);
            UserInterfaceWindow window = AutomapVR.Open;
            bool light = g > 0f;
            Show(globe, light);
            // Its models are made as the console sets out
            if (window != null && (light || AutomapVR.ToBuild)) hologram.Draw(window, g);
            else if (window == null)
            {
                // Switched off, its window still there: DFU's own map again
                AutomapVR.Hide();
                if (g > 0f) AutomapVR.Grow(globe, g);
            }
            if (!light) AutomapVR.Shut();

            Color glow = AutomapVR.GlowNow;
            float lit = Mathf.Max(0.35f * flown, g);
            ringMaterial.color = new Color(glow.r, glow.g, glow.b) * (0.4f + 0.75f * lit);
            stoneMaterial.SetColor("_Glow", new Color(glow.r, glow.g, glow.b) * 0.55f * lit);
            if (!light) return;
            HologramFrame frame = AutomapVR.Frame;
            lightMaterial.color = new Color(glow.r, glow.g, glow.b, 0.5f * g);
            rimMaterial.color = new Color(Mathf.Min(1f, glow.r * 1.25f), Mathf.Min(1f, glow.g * 1.13f), glow.b, 0.6f * g);
            rim.localScale = new Vector3(frame.LevelRadius, 1f, frame.LevelRadius);
            glassFar.localPosition = glassNear.localPosition = frame.Centre;
            glassFar.localRotation = glassNear.localRotation = pose.Glass * AutomapVR.GlobeTurn;
            glassFar.localScale = glassNear.localScale = Vector3.one * frame.radius;
            glassFarMaterial.color = glassNearMaterial.color = new Color(glow.r, glow.g, glow.b, g);
            // Its lines are brighter while it's spun
            glassLit = Mathf.MoveTowards(glassLit, AutomapVR.Spun ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
            glassFarMaterial.SetFloat("_Lines", 0.8f + 0.8f * glassLit);
            glassNearMaterial.SetFloat("_Lines", 0.7f + 1.6f * glassLit);
            // From the ring, which lies as the hand holds it, to where it touches the globe
            const float Ring = (ConsoleModel.RingInner + ConsoleModel.RingOuter) / 2f;
            Vector3 x = Vector3.ProjectOnPlane(globe.right, console.up);
            x = x.sqrMagnitude > 1e-4f ? x.normalized : console.right;
            Vector3 z = Vector3.Cross(x, console.up);
            Vector3 source = globe.InverseTransformPoint(console.TransformPoint(Light));
            x = globe.InverseTransformDirection(x);
            z = globe.InverseTransformDirection(z);
            Vector3 top, topX, topZ;
            frame.LightReaches(source, x, z, out top, out topX, out topZ);
            lightMesh.Reach(source, x * Ring, z * Ring, top, topX, topZ);
        }

        static void Show(Transform t, bool shown)
        {
            if (t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown);
        }
    }
}
