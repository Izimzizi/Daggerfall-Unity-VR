using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The automaps with 3D menus as a hologram (while HologramOn, a temporary Debug switch, Look; off, they're plain
    // picture windows on the tablet): instead of a tablet a stone console, held by its sides like a handheld game, flies
    // out in front of the player and throws the dungeon's or interior's own automap models, or the town's real buildings,
    // up into a globe of glass over it (AutomapConsole has the console, AutomapHologram draws what stands in the globe,
    // HologramView has the maths).
    //
    // DFU's window goes on underneath, not drawn (HidesWindow), and where the hologram looks stays its automap
    // camera's: Target reads the view from it each frame (what's in the middle, which way is away from the player, how
    // large), eased. The mod adds which height is at the globe's level (level; Up and Down walk through the dungeon's
    // floors). What the hands do is written back to DFU's camera.
    //
    // A hand spins the globe: with its open hand on it, a fist, or the laser's trigger, and it runs on for a while when
    // flicked. Sideways turns the map, up or down zooms it; two hands turn it between them and zoom it as they spread or
    // close (SpinGlobe). The console's stick moves the map along (AutomapConsole.Moving), and a click of it puts the player
    // back in the middle.
    public static class AutomapVR
    {
        // The globe, or DFU's own window on the stone tablet
        static bool globe = true;
        public static bool HologramOn { get { return globe; } }
        public static string LookName { get { return globe ? "Globe" : "Tablet"; } }
        public static void ToggleLook() { globe = !globe; }

        // ---- Its look (a temporary Debug switch) ----

        struct Style
        {
            public string name;
            public Color tint;          // alpha: how much of its own colours it keeps
            public Color glow;          // alpha: how solid it is
            public float lines;
        }

        static readonly Style[] styles =
        {
            new Style { name = "Colour", tint = new Color(1f, 1.02f, 1.06f, 0.95f), glow = new Color(0.35f, 0.75f, 1f, 0.95f), lines = 0.04f },
            new Style { name = "Blue", tint = new Color(0.5f, 0.95f, 1.45f, 0.12f), glow = new Color(0.4f, 0.8f, 1f, 0.8f), lines = 0.16f },
            new Style { name = "Gold", tint = new Color(1.35f, 1.02f, 0.5f, 0.2f), glow = new Color(1f, 0.78f, 0.32f, 0.85f), lines = 0.1f },
            new Style { name = "Green", tint = new Color(0.55f, 1.4f, 0.75f, 0.12f), glow = new Color(0.4f, 1f, 0.55f, 0.8f), lines = 0.16f },
        };
        static int style;
        public static string StyleName { get { return styles[style].name; } }
        public static void StepStyle(int step) { style = VRSettingsWindow.Cycle(style, step, styles.Length); }

        // ---- DFU's windows ----

        static readonly System.Type D = typeof(DaggerfallAutomapWindow), T = typeof(DaggerfallExteriorAutomapWindow);
        static readonly FieldInfo[] cameraField = { AccessTools.Field(D, "cameraAutomap"), AccessTools.Field(T, "cameraExteriorAutomap") };
        static readonly FieldInfo[] areaField = { AccessTools.Field(D, "dummyPanelAutomap"), AccessTools.Field(T, "dummyPanelAutomap") };
        static readonly FieldInfo[] pictureField = { AccessTools.Field(D, "panelRenderAutomap"), AccessTools.Field(T, "panelRenderAutomap") };
        static readonly FieldInfo[] leftDownField = { AccessTools.Field(D, "leftMouseDownOnPanelAutomap"), AccessTools.Field(T, "leftMouseDownOnPanelAutomap") };
        static readonly MethodInfo[] redraw = { AccessTools.Method(D, "UpdateAutomapView"), AccessTools.Method(T, "UpdateAutomapView") };
        static readonly MethodInfo[] resetView = { AccessTools.Method(D, "ActionResetView"), AccessTools.Method(T, "ActionResetView") };
        static readonly FieldInfo hoverField = AccessTools.Field(D, "labelHoverText");
        static readonly MethodInfo renameLabel = AccessTools.Method(typeof(ExteriorAutomap), "TextLabel_OnMouseDoubleClick");

        const int Dungeon = 0, Town = 1;

        static int KindOf(UserInterfaceWindow w)
        {
            return w is DaggerfallAutomapWindow ? Dungeon : w is DaggerfallExteriorAutomapWindow ? Town : -1;
        }

        static bool Ready(int kind)
        {
            return cameraField[kind] != null && areaField[kind] != null && pictureField[kind] != null && redraw[kind] != null;
        }

        static T1 Get<T1>(FieldInfo field, object from) where T1 : class { return field != null && from != null ? field.GetValue(from) as T1 : null; }

        // Whether this window's map is shown as a hologram
        public static bool Active(UserInterfaceWindow window)
        {
            int kind = KindOf(window);
            if (kind < 0 || !HologramOn || !Panel3D.On || failed || !Ready(kind) || !Var.isCalibrated || Var.VRCamera == null || Var.VRParent == null) return false;
            if (VRShaders.Hologram == null || VRShaders.HologramBeam == null || VRShaders.HologramShell == null || VRShaders.ConsoleStone == null) return false;
            if (Get<Camera>(cameraField[kind], window) == null) return false;
            return kind == Dungeon ? Automap.instance != null && Get<GameObject>(HologramScene.geometryField, Automap.instance) != null
                : ExteriorAutomap.instance != null && HologramTown.Location != null;
        }

        // The map window that was opened last (AutomapOpenedPatch), until it closes
        static UserInterfaceWindow openWindow;

        // The map window that's open and shown as a hologram, on top or under a dialog of its own (a note's text, a
        // building's name); null: none
        internal static UserInterfaceWindow Open
        {
            get
            {
                if (openWindow == null) return null;
                DaggerfallUI ui = VRUIInput.TrackedUI;
                if (ui == null || ui.UserInterfaceManager == null || !ui.UserInterfaceManager.ContainsWindow(openWindow)) return null;
                return Active(openWindow) ? openWindow : null;
            }
        }

        // The hologram is there in place of the game's panel: its window is on top
        internal static bool ReplacesPanel
        {
            get
            {
                UserInterfaceWindow open = Open;
                return open != null && ReferenceEquals(VRUIInput.TrackedUI.UserInterfaceManager.TopWindow, open);
            }
        }

        // DFU doesn't draw this window: the hologram shows it, and a dialog over it stands alone on the panel
        internal static bool HidesWindow(UserInterfaceWindow w) { return w != null && w == openWindow && Open == w; }

        // The console's Exit
        internal static void Close()
        {
            if (openWindow != null) openWindow.CloseWindow();
        }

        // Something went wrong drawing it: DFU's flat map for the rest of this session
        static bool failed;
        internal static void Fail(string where, System.Exception e)
        {
            failed = true;
            Plugin.LoggerInstance.LogError("Automap hologram, " + where + ": " + e);
            Hide();
        }

        // Where the pointer is for DFU while it's on the hologram: in the middle of the window's map (its clicks there are
        // a note's, a teleporter's or a building's; what's pointed at comes from Pointed)
        internal static Vector2 MapCursor
        {
            get
            {
                int kind = KindOf(openWindow);
                Panel p = kind >= 0 ? Get<Panel>(areaField[kind], openWindow) : null;
                return p != null && p.Rectangle.width > 1f ? p.Rectangle.center : new Vector2(Screen.width / 2f, Screen.height / 2f);
            }
        }

        // What DFU says is under the pointer on the dungeon's map
        internal static string HoverText
        {
            get
            {
                TextLabel label = shownKind == Dungeon ? Get<TextLabel>(hoverField, shownWindow) : null;
                return label != null ? label.Text : null;
            }
        }

        // ---- The view ----

        // The window it's shown for (null: not shown), its kind, and this frame's geometry
        static UserInterfaceWindow shownWindow;
        static int shownKind;
        internal static bool Showing { get { return shownWindow != null; } }
        internal static bool ShowsTown { get { return shownWindow != null && shownKind == Town; } }
        internal static readonly HologramFrame Frame = new HologramFrame();
        internal static HologramView View;
        internal static Matrix4x4 MapToRoot = Matrix4x4.identity, RootToMap = Matrix4x4.identity;
        internal static float SliceY;
        // The player's arrow is never smaller than this (root metres)
        internal const float ArrowSize = 0.018f;
        static Transform root;
        static bool viewKnown;

        static float level;
        // How far Up and Down moved DFU's cutting height with it
        static float floorsWalked;

        // Set as a map window opens (AutomapOpenedPatch): it's built anew, from the player's own floor
        static bool opened = true;
        internal static bool ToBuild { get { return opened; } }
        static float openedAt;
        // How far under its level it starts as it comes up
        const float RiseDepth = 0.1f;
        const float EaseTime = 0.07f;
        const float Pulse = 5f;
        // DFU's picture of the map stands for this much of the hologram's height and width (root metres)
        const float PictureHeight = 0.27f;

        // How the globe has been turned: with the map, and about the player's left and right as it zooms
        internal static Quaternion GlobeTurn = Quaternion.identity;
        // Where the level's or town's models are (the map's x and z), so the map isn't moved off into the empty; null:
        // not known
        internal static Rect? Extent;

        internal static void Opened(UserInterfaceWindow w)
        {
            openWindow = w;
            opened = true;
            Release();
        }

        static readonly System.Reflection.FieldInfo CameraFlies = AccessTools.Field(typeof(Automap), "iTweenCameraAnimationIsRunning");

        internal static void Closed(UserInterfaceWindow w)
        {
            // Closed while the view flies to a teleporter's other end (the console's Exit doesn't wait for it): what would end
            // the flight goes with DFU's camera, and until it ends DFU's maps take no input
            if (w is DaggerfallAutomapWindow && Automap.instance != null && CameraFlies != null) CameraFlies.SetValue(Automap.instance, false);
            if (openWindow != w) return;
            ForgetFloors();
            openWindow = null;
            shownWindow = null;
            Release();
        }

        // The view DFU's camera shows
        static HologramView Target(Camera cam)
        {
            HologramView v = new HologramView { level = level };
            Transform t = cam.transform;
            Vector3 forward = t.forward, at = t.position;
            Vector3 ahead = -forward.y > 0.7f ? t.up : forward;
            v.yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            if (shownKind == Town)
            {
                v.focus = HologramTown.FromCanvas(at);
                v.scale = PictureHeight * HologramTown.CanvasPerMetre / (2f * Mathf.Max(cam.orthographicSize, 1f));
            }
            else
            {
                float distance = FloorDistance(at, forward);
                Vector3 middle = at + forward * distance;
                v.focus = new Vector2(middle.x, middle.z);
                v.scale = PictureHeight / (2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            }
            return v;
        }

        // How far along its view the camera meets the map's floor; a fixed distance when it hardly looks down or is
        // near the floor
        static float FloorDistance(Vector3 at, Vector3 forward)
        {
            float distance = LooksDown(at, forward) ? (at.y - Frame.baseY) / -forward.y : 20f;
            return Mathf.Clamp(distance, 2f, 3000f);
        }

        static bool LooksDown(Vector3 at, Vector3 forward) { return forward.y < -0.1f && at.y - Frame.baseY > 0.5f; }

        // Puts DFU's camera where it shows this view
        static void Apply(HologramView v)
        {
            Camera cam = Get<Camera>(cameraField[shownKind], shownWindow);
            if (cam == null) return;
            level = v.level;
            Transform t = cam.transform;
            Vector3 forward = t.forward, at = t.position;
            Vector3 ahead = -forward.y > 0.7f ? t.up : forward;
            bool looksDown = LooksDown(at, forward);
            float turn = Mathf.DeltaAngle(Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, v.yaw);
            t.rotation = Quaternion.AngleAxis(turn, Vector3.up) * t.rotation;
            if (shownKind == Town)
            {
                Vector3 canvas = HologramTown.ToCanvas(v.focus);
                t.position = new Vector3(canvas.x, at.y, canvas.z);
                cam.orthographicSize = PictureHeight * HologramTown.CanvasPerMetre / (2f * v.scale);
                if (ExteriorAutomap.instance != null) ExteriorAutomap.instance.RotateBuildingNameplates(turn);
                return;
            }
            forward = t.forward;
            float distance = PictureHeight / (2f * v.scale * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            Vector3 p = new Vector3(v.focus.x, Frame.baseY, v.focus.y) - forward * distance;
            if (!looksDown) p.y = at.y;
            t.position = p;
        }

        // Before it's drawn: where the hologram is this frame. at: its space (HologramView), grown: how far it has opened
        // (0 to 1). Returns true when its models have to be made anew.
        internal static bool Place(UserInterfaceWindow window, Transform at, float grown)
        {
            int kind = KindOf(window);
            Camera cam = Get<Camera>(cameraField[kind], window);
            bool rebuild = opened;
            if (window != shownWindow) viewKnown = false;
            if (opened)
            {
                opened = false;
                openedAt = Time.unscaledTime;
                viewKnown = false;
                ResetView();
            }
            shownWindow = window;
            shownKind = kind;
            Frame.stretch = kind == Town;
            if (kind == Town) HologramTown.Find();
            Frame.baseY = kind == Town ? 0f : HologramScene.FloorY;

            // (the turn about the player's right needs it already)
            root = at;
            HologramView target = Target(cam);
            HologramView before = viewKnown ? View : target;
            if (!viewKnown || Holding || RunsOn) View = target;
            else View = HologramView.Lerp(View, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / EaseTime));
            viewKnown = true;
            // The globe turns with the map
            Vector3 ahead, right;
            PlayersWay(out ahead, out right);
            float rolled = Mathf.Log(View.scale / before.scale) / ZoomPerTurn * Mathf.Rad2Deg;
            GlobeTurn = (Quaternion.AngleAxis(rolled, right) * Quaternion.AngleAxis(Mathf.DeltaAngle(View.yaw, before.yaw), Vector3.up) * GlobeTurn).normalized;

            MapToRoot = Frame.MapToRoot(View, (1f - grown) * RiseDepth);
            RootToMap = MapToRoot.inverse;
            SliceY = kind == Town ? 1e6f : Mathf.Min(Shader.GetGlobalFloat("_SclicingPositionY"), 1e6f);
            PrepareWindow();
            Grow(at, grown);
            return rebuild;
        }

        // Opening and closing: only how large the globe is. While it closes DFU's window may be gone already
        internal static void Grow(Transform at, float grown)
        {
            root = at;
            Frame.radius = HologramFrame.FullRadius * grown;
            ready = grown > 0.7f;
            SetShaderGlobals();
        }

        // The globe is shut (the console on its way, or a dialog over the map)
        internal static void Shut() { ready = false; }

        static void SetShaderGlobals()
        {
            Style s = styles[style];
            float height = View.scale * Frame.Stretch(View.scale);
            Shader.SetGlobalMatrix("_DFUVRHoloToRoot", root.worldToLocalMatrix);
            Shader.SetGlobalMatrix("_DFUVRHoloToMap", RootToMap);
            Shader.SetGlobalVector("_DFUVRHoloBall", new Vector4(Mathf.Max(Frame.radius, 1e-4f), Frame.Centre.y, HologramFrame.Within, height));
            Shader.SetGlobalVector("_DFUVRHoloSlice", new Vector4(SliceY, Time.unscaledTime % 1000f, s.lines, View.scale));
            Shader.SetGlobalVector("_DFUVRHoloTint", s.tint);
            Shader.SetGlobalVector("_DFUVRHoloGlow", GlowNow);
            // A ring of light spreads over the floor from the player every few seconds
            Vector3 player = shownKind == Town ? HologramTown.Player : HologramScene.Player;
            float phase = Mathf.Repeat(Time.unscaledTime - openedAt, Pulse) / Pulse;
            Shader.SetGlobalVector("_DFUVRHoloPulse", new Vector4(player.x, player.z, phase * 0.45f / Mathf.Max(View.scale, 1e-5f), 0.35f * (1f - phase)));
        }

        // The style's light, brighter while a hand holds the globe
        internal static Color GlowNow
        {
            get
            {
                Color glow = styles[style].glow;
                return !Holding ? glow : new Color(Mathf.Min(1f, glow.r * 1.2f + 0.08f), Mathf.Min(1f, glow.g * 1.2f + 0.08f), Mathf.Min(1f, glow.b * 1.2f + 0.08f), glow.a);
            }
        }

        // Not shown any more; switched off while its window is open, DFU's own flat map is drawn again
        internal static void Hide()
        {
            if (shownWindow == null) return;
            UserInterfaceWindow w = shownWindow;
            int kind = shownKind;
            shownWindow = null;
            Release();
            if (w == openWindow) Redraw(w, kind);
        }

        static void Redraw(UserInterfaceWindow w, int kind)
        {
            if (redraw[kind] == null || Get<Camera>(cameraField[kind], w) == null) return;
            try { redraw[kind].Invoke(w, null); }
            catch (System.Exception e) { Plugin.LoggerInstance.LogWarning("Automap redraw: " + e.Message); }
        }

        // The town's names on DFU's flat map aren't there to be clicked, and a double click on the map renames the building
        // pointed at in the hologram
        static void PrepareWindow()
        {
            if (shownKind != Town) return;
            Panel p = Get<Panel>(pictureField[Town], shownWindow);
            if (p == null) return;
            if (p.Components.Count > 0) p.Components.Clear();
            if (p == renamePanel) return;
            if (renamePanel != null) renamePanel.OnMouseDoubleClick -= RenameBuilding;
            p.OnMouseDoubleClick += RenameBuilding;
            renamePanel = p;
        }

        // DFU renders its map and reads it back each time the view changes: not while the hologram is there
        internal static bool SkipsRedraw(UserInterfaceWindow w) { return shownWindow != null && shownWindow == w && !opened; }

        // DFU's Up and Down in the dungeon: the floors come up through the globe's level or sink through it, and what's cut away
        // above goes along
        const float FloorSpeed = 5f;

        internal static bool WalkFloors(DaggerfallAutomapWindow w, float direction)
        {
            if (shownWindow != w) return false;
            float step = direction * FloorSpeed * Time.unscaledDeltaTime;
            level = Mathf.Clamp(level + step, -300f, 300f);
            Automap.instance.SlicingBiasY += step;
            floorsWalked += step;
            return true;
        }

        // Back on the player's own floor
        static void ForgetFloors()
        {
            if (shownKind == Dungeon && floorsWalked != 0f && Automap.instance != null) Automap.instance.SlicingBiasY -= floorsWalked;
            floorsWalked = 0f;
            level = 0f;
        }

        // DFU has reset its view, its cutting height with it
        internal static void ResetView() { level = floorsWalked = 0f; }

        // The console's key for it, and a click of its stick: the player in the middle again, at the turn and size it has; when they are already, DFU's
        // own reset
        internal static void Centre()
        {
            Camera cam = shownWindow != null ? Get<Camera>(cameraField[shownKind], shownWindow) : null;
            if (cam == null) return;
            Vector3 player = shownKind == Town ? HologramTown.Player : HologramScene.Player;
            HologramView v = Target(cam);
            Vector2 middle = new Vector2(player.x, player.z);
            if ((v.focus - middle).magnitude < 1.5f && Mathf.Abs(v.level) < 0.3f && resetView[shownKind] != null)
            {
                resetView[shownKind].Invoke(shownWindow, null);
                return;
            }
            ForgetFloors();
            v.focus = middle;
            v.level = 0f;
            Apply(v);
        }

        // ---- Hands ----

        // (Touch: an open hand on the globe)
        enum Grab { None, Fist, Laser, Touch }

        class Hold
        {
            public Grab grab;
            public bool wasFist;
            public Vector3 start;       // where it was when this hold (or the other hand's) began, or last frame, root space
            public Vector3 on;          // the part of an open hand that touches the globe, in the hand's own space
            public bool wasOn = true;   // an open hand has to come to the globe from outside it to take hold
        }

        static readonly Hold[] holds = { new Hold(), new Hold() };
        // The hands that held it last frame and the view as they took hold
        static readonly Grab[] held = new Grab[2];
        static HologramView from;

        static bool Holding { get { return held[0] != Grab.None || held[1] != Grab.None; } }

        // It's open and its window takes the hands' doing
        static bool ready;
        static bool Interactive { get { return ready && shownWindow != null && root != null && ReplacesPanel; } }

        // This hand has a fistful of hologram, or lies on the globe: no laser and no poke meanwhile (VRUIInput)
        internal static bool HandOn(VRHand hand) { return shownWindow != null && (holds[(int)hand].grab == Grab.Fist || holds[(int)hand].grab == Grab.Touch); }

        static void Release()
        {
            for (int h = 0; h < 2; h++)
            {
                holds[h].grab = Grab.None;
                holds[h].wasOn = true;
                held[h] = Grab.None;
            }
            spin = Vector2.zero;
        }

        internal static bool FistClosed(VRHand hand)
        {
            return VRControls.Grip(hand) && (VRControls.TriggerHeld(hand) || VRControls.IndexOnTrigger(hand)) && !PanelGrip.Holding(hand);
        }

        // At the start of VRUIInput.Poll, so a fist that takes hold of the map doesn't click or poke in the same frame
        internal static void PollHands()
        {
            if (shownWindow == null || root == null) return;
            if (!Interactive) { Release(); return; }
            // An error here would stop every menu's input
            try { TakeHold(); }
            catch (System.Exception e) { Fail("taking hold", e); }
        }

        static void TakeHold()
        {
            for (int h = 0; h < 2; h++)
            {
                VRHand hand = (VRHand)h;
                Hold hold = holds[h];
                bool fist = FistClosed(hand);
                Vector3 on = Vector3.zero;
                bool lies = LiesOn(hand, hold.grab == Grab.Touch ? TouchLeave : TouchReach, out on);
                bool open = !VRControls.Grip(hand) && !PanelGrip.Holding(hand);
                if (hold.grab == Grab.Fist && !fist) hold.grab = Grab.None;
                else if (hold.grab == Grab.Laser && (!VRControls.TriggerHeld(hand) || PanelGrip.Holding(hand))) hold.grab = Grab.None;
                else if (hold.grab == Grab.Touch && !(lies && open)) hold.grab = Grab.None;
                if (hold.grab == Grab.None)
                {
                    if (fist && !hold.wasFist && PalmInside(hand)) hold.grab = Grab.Fist;
                    else if (MenuLaser.Takes(hand) && !PanelGrip.Holding(hand) && LaserTakes(hand)) hold.grab = Grab.Laser;
                    else if (lies && open && !hold.wasOn)
                    {
                        hold.grab = Grab.Touch;
                        hold.on = on;
                    }
                    if (hold.grab != Grab.None) VRControls.Haptic(hand, 0.02f, hold.grab == Grab.Touch ? 0.2f : 0.4f);
                }
                hold.wasFist = fist;
                hold.wasOn = lies;
            }
        }

        // An open hand takes hold of the globe this near its surface, and lets go this far off it (root metres)
        const float TouchReach = 0.008f, TouchLeave = 0.03f;

        // Whether a hand's palm or fingers are on the globe or in it, and which part is deepest in (in the hand's own space)
        static bool LiesOn(VRHand hand, float reach, out Vector3 on)
        {
            on = Vector3.zero;
            Transform tracked = HandSkeleton.Tracked(hand);
            Vector3 tip;
            if (tracked == null || !HandSkeleton.TryGetFingertip(hand, out tip)) return false;
            Vector3 palm = PhysicalClimbing.PalmPoint(hand);
            float nearest = Frame.radius + reach;
            bool any = false;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = Vector3.Lerp(palm, tip, i / 2f);
                float d = (root.InverseTransformPoint(p) - Frame.Centre).magnitude;
                if (d >= nearest) continue;
                nearest = d;
                on = tracked.InverseTransformPoint(p);
                any = true;
            }
            return any;
        }

        static bool PalmInside(VRHand hand)
        {
            return (root.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand)) - Frame.Centre).magnitude < Frame.radius + 0.045f;
        }

        // A laser is on the globe, and not on one of the console's keys
        static bool LaserTakes(VRHand hand)
        {
            Transform aim = VRUIInput.AimOf(hand);
            Vector3 at;
            return aim != null && !AutomapConsole.OnKey(aim) && OnGlobe(aim, out at);
        }

        // Where a laser meets the globe, or passing it, comes nearest to it (root space)
        static bool OnGlobe(Transform aim, out Vector3 at)
        {
            return Frame.OnBall(root.InverseTransformPoint(aim.position), root.InverseTransformDirection(aim.forward).normalized, out at);
        }

        // Where a holding hand is (root space)
        static bool HandPlace(int h, out Vector3 place)
        {
            VRHand hand = (VRHand)h;
            place = Vector3.zero;
            if (holds[h].grab == Grab.Touch)
            {
                Transform tracked = HandSkeleton.Tracked(hand);
                if (tracked == null) return false;
                place = root.InverseTransformPoint(tracked.TransformPoint(holds[h].on));
                return true;
            }
            if (holds[h].grab == Grab.Fist)
            {
                place = root.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand));
                return true;
            }
            Transform aim = VRUIInput.AimOf(hand);
            if (aim == null) return false;
            OnGlobe(aim, out place);
            return true;
        }

        // Before DFU's window updates: the map goes where the hands, the console's sticks and its keys take it
        internal static void BeforeUpdate(UserInterfaceWindow w)
        {
            if (shownWindow != w || !Interactive) return;
            // DFU's own drag with the left mouse button is the hands' now
            if (leftDownField[shownKind] != null) leftDownField[shownKind].SetValue(w, false);
            if (shownKind == Dungeon && Automap.instance != null && Automap.instance.ITweenCameraAnimationIsRunning)
            {
                Release();
                return;
            }
            Camera cam = Get<Camera>(cameraField[shownKind], w);
            if (cam == null) return;
            if (AutomapConsole.Floors != 0f && shownKind == Dungeon)
            {
                float before = level;
                WalkFloors((DaggerfallAutomapWindow)w, AutomapConsole.Floors);
                from.level += level - before;
            }
            float turning = AutomapConsole.Turning * Time.unscaledDeltaTime, zooming = AutomapConsole.Zooming;
            if (shownKind == Town) zooming = Mathf.Clamp(zooming + AutomapConsole.Floors, -1f, 1f);
            zooming = Mathf.Exp(zooming * AutomapConsole.ZoomSpeed * Time.unscaledDeltaTime);
            float least = shownKind == Town ? 0.0004f : 0.0012f, most = shownKind == Town ? 0.025f : 0.06f;
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            Vector3[] now = new Vector3[2];
            int first = -1, second = -1;
            for (int h = 0; h < 2; h++)
            {
                if (holds[h].grab == Grab.None || !HandPlace(h, out now[h])) { holds[h].grab = Grab.None; continue; }
                if (first < 0) first = h;
                else second = h;
            }
            bool same = held[0] == holds[0].grab && held[1] == holds[1].grab;
            held[0] = holds[0].grab;
            held[1] = holds[1].grab;
            SpinGlobe(Target(cam), now, first, second, same, turning, zooming, least, most, dt);
        }

        // ---- Spinning it ----

        // How much the map zooms as the globe is rolled up or down (e-folds a radian), how fast the stick moves the map in it
        // (root metres a second), and how long a flick runs on: its turning and its zoom
        const float ZoomPerTurn = 1.15f, MoveSpeed = 0.24f, SpinTime = 0.85f, RollTime = 0.22f;
        // How long a hand's speed is measured over as it lets go; the hand's way before it's clear which way it spins it
        const float FlickTime = 0.05f, SwipeSlack = 0.006f;

        // How it spins (degrees a second: x sideways, y up and down)
        static Vector2 spin;
        // It's being spun, or runs on
        internal static bool Spun { get { return Holding || RunsOn; } }
        static bool RunsOn { get { return spin != Vector2.zero; } }
        // Which way this hold spins it (0: not known yet, 1 sideways, 2 up and down), so turning doesn't zoom it a little too
        static int swipe;
        static Vector2 swiped;
        static Vector3 swipeFrom;
        static float ticked;

        // Away from the player and to their right (root space, level), from where their eyes are now
        static void PlayersWay(out Vector3 ahead, out Vector3 right)
        {
            ahead = Vector3.forward;
            if (root != null && Var.VRCamera != null)
            {
                Vector3 to = Frame.Centre - root.InverseTransformPoint(Var.VRCamera.transform.position);
                to.y = 0f;
                if (to.magnitude > 0.08f) ahead = to.normalized;
            }
            right = new Vector3(ahead.z, 0f, -ahead.x);
        }

        // Not further out of the models than it was
        static Vector2 WithinExtent(Vector2 was, Vector2 now)
        {
            if (!Extent.HasValue) return now;
            Rect r = Extent.Value;
            return new Vector2(Mathf.Clamp(now.x, Mathf.Min(r.xMin, was.x), Mathf.Max(r.xMax, was.x)), Mathf.Clamp(now.y, Mathf.Min(r.yMin, was.y), Mathf.Max(r.yMax, was.y)));
        }

        static void SpinGlobe(HologramView v, Vector3[] now, int first, int second, bool same, float turning, float zooming, float least, float most, float dt)
        {
            Vector3 ahead, right;
            PlayersWay(out ahead, out right);
            Vector2 turned = Vector2.zero;      // degrees: sideways, and rolled up and away
            bool changed = turning != 0f || zooming != 1f;
            if (first < 0)
            {
                // It runs on after a flick
                if (!same && spin.magnitude < 25f) spin = Vector2.zero;
                turned = spin * dt;
                spin.x *= Mathf.Exp(-dt / SpinTime);
                spin.y *= Mathf.Exp(-dt / RollTime);
                if (spin.magnitude < 4f) spin = Vector2.zero;
            }
            else if (!same)
            {
                // Taking hold stops it, where it's drawn if a move was still easing
                v = View;
                changed = true;
                spin = swiped = Vector2.zero;
                swipe = 0;
                swipeFrom = now[first];
                for (int h = 0; h < 2; h++) holds[h].start = now[h];
                from = v;
            }
            else if (second >= 0)
            {
                // Two hands turn it between them, and zoom it as they spread or close
                from.yaw += turning;
                from.scale = Zoomed(from.scale, zooming, least, most);
                from.focus = v.focus;
                v = HologramFrame.TwoHands(from, holds[first].start, holds[second].start, now[first], now[second], Mathf.Min(least, from.scale), Mathf.Max(most, from.scale));
                turning = 0f;
                zooming = 1f;
                changed = true;
            }
            else
            {
                Vector3 moved = now[first] - holds[first].start;
                holds[first].start = now[first];
                Vector2 by = new Vector2(Frame.Rolled(now[first], moved, Vector3.up), Frame.Rolled(now[first], moved, right));
                swiped = Vector2.Lerp(swiped, by / dt, 1f - Mathf.Exp(-dt / 0.12f));
                float sideways = Mathf.Abs(swiped.x), up = Mathf.Abs(swiped.y);
                if (swipe == 0 && (now[first] - swipeFrom).magnitude > SwipeSlack) swipe = up > sideways ? 2 : 1;
                else if (swipe == 1 && up > 25f && up > sideways * 1.7f) swipe = 2;
                else if (swipe == 2 && sideways > 25f && sideways > up * 1.7f) swipe = 1;
                turned = new Vector2(swipe == 1 ? by.x : 0f, swipe == 2 ? by.y : 0f);
                spin = Vector2.ClampMagnitude(Vector2.Lerp(spin, turned / dt, 1f - Mathf.Exp(-dt / FlickTime)), 540f);
                // It clicks round under the hand
                ticked += turned.magnitude;
                if (ticked > 12f)
                {
                    ticked = 0f;
                    VRControls.Haptic((VRHand)first, 0.005f, 0.15f);
                }
            }

            if (turned != Vector2.zero)
            {
                v.yaw -= turned.x;
                float scale = v.scale;
                v.scale = Zoomed(scale, Mathf.Exp(turned.y * Mathf.Deg2Rad * ZoomPerTurn), least, most);
                if (turned.y != 0f && v.scale == scale) spin.y = 0f;
                changed = true;
            }
            v.yaw += turning;
            v.scale = Zoomed(v.scale, zooming, least, most);
            Vector2 stick = AutomapConsole.Moving;
            if (stick != Vector2.zero)
            {
                Vector3 along = Quaternion.Euler(0f, v.yaw, 0f) * (right * stick.x + ahead * stick.y) * (MoveSpeed * dt / v.scale);
                v.focus = WithinExtent(v.focus, v.focus + new Vector2(along.x, along.z));
                changed = true;
            }
            if (changed) Apply(v);
        }

        // A size zoomed by `by`, not past the limits unless it was already
        static float Zoomed(float scale, float by, float least, float most)
        {
            return Mathf.Clamp(scale * by, Mathf.Min(least, scale), Mathf.Max(most, scale));
        }

        // ---- Pointing at it ----

        // Where the laser meets the hologram, and how far along it (world)
        internal static bool LaserHit(Transform aim, out Vector3 point, out Vector3 normal, out float distance)
        {
            point = normal = Vector3.zero;
            distance = 0f;
            if (!Interactive) return false;
            try
            {
                Pick pick;
                if (!Cast(aim.position, aim.forward, out pick))
                {
                    // Nothing of the map: the globe itself, which it can spin
                    Vector3 o = root.InverseTransformPoint(aim.position), on;
                    if (!OnGlobe(aim, out on)) return false;
                    point = root.TransformPoint(on);
                    normal = root.TransformDirection((on - Frame.Centre).normalized);
                    distance = (on - o).magnitude * Var.worldScale;
                    return true;
                }
                point = root.TransformPoint(pick.place);
                normal = root.TransformDirection(pick.normal);
                distance = pick.distance * Var.worldScale;
                return true;
            }
            catch (System.Exception e)
            {
                Fail("pointing", e);
                return false;
            }
        }

        // A pointing hand has its fingertip in the hologram: it points at what's there, without its laser
        internal static bool FingerIn(VRHand hand)
        {
            Vector3 tip;
            if (!Interactive || !VRUIInput.Pointing(hand) || !HandSkeleton.TryGetFingertip(hand, out tip)) return false;
            return Frame.Inside(root.InverseTransformPoint(tip)) > 0f;
        }

        internal struct Pick
        {
            public float distance;          // along the ray, root metres
            public Vector3 place, normal;   // root space
            public Vector3 map, mapNormal;
            public RaycastHit? hit;
        }

        static int pickFrame = -1;
        static bool picked;
        static Pick lastPick;

        // What's pointed at in it this frame: by a fingertip in it (seen from the eyes), or by the laser
        internal static bool Pointed(out Pick pick)
        {
            if (pickFrame != Time.frameCount)
            {
                pickFrame = Time.frameCount;
                picked = false;
                if (Interactive)
                {
                    Vector3 tip;
                    for (int h = 0; h < 2 && !picked; h++)
                    {
                        if (!FingerIn((VRHand)h) || Var.VRCamera == null || !HandSkeleton.TryGetFingertip((VRHand)h, out tip)) continue;
                        Vector3 eye = Var.VRCamera.transform.position;
                        picked = Cast(eye, (tip - eye).normalized, out lastPick);
                    }
                    if (!picked && VRUIInput.Active && VRUIInput.Aim != null && !AutomapConsole.LaserOnKey)
                        picked = Cast(VRUIInput.Aim.position, VRUIInput.Aim.forward, out lastPick);
                }
            }
            pick = lastPick;
            return picked;
        }

        // The nearest thing shown in the hologram along a world ray
        static bool Cast(Vector3 origin, Vector3 direction, out Pick pick)
        {
            pick = new Pick();
            Vector3 o = root.InverseTransformPoint(origin), d = root.InverseTransformDirection(direction).normalized;
            float start, end;
            if (!Frame.Clip(o, d, out start, out end)) return false;
            Vector3 a = RootToMap.MultiplyPoint3x4(o + d * start), b = RootToMap.MultiplyPoint3x4(o + d * end);
            Vector3 at, normal;
            RaycastHit? hit;
            bool met = shownKind == Town ? HologramTown.Cast(a, b, out at, out normal, out hit) : HologramScene.Cast(a, b, SliceY, out at, out normal, out hit);
            if (!met) return false;
            pick.map = at;
            pick.mapNormal = normal;
            pick.hit = hit;
            pick.place = MapToRoot.MultiplyPoint3x4(at);
            pick.normal = RootToMap.transpose.MultiplyVector(normal).normalized;
            pick.distance = Vector3.Dot(pick.place - o, d);
            return true;
        }

        // The building whose sign the pointer brings out (an index into DFU's nameplates), or -1
        internal static int PointedSign = -1;
        static Panel renamePanel;

        // DFU renames a building when its flat label is double clicked; here, when the building is
        static void RenameBuilding(BaseScreenComponent sender, Vector2 position)
        {
            ExteriorAutomap map = ExteriorAutomap.instance;
            if (!ShowsTown || PointedSign < 0 || renameLabel == null || map == null || map.buildingNameplates == null || PointedSign >= map.buildingNameplates.Length) return;
            renameLabel.Invoke(map, new object[] { map.buildingNameplates[PointedSign].textLabel, position });
        }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), nameof(DaggerfallAutomapWindow.Update))]
    static class AutomapUpdatePatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallAutomapWindow __instance)
        {
            try { AutomapVR.BeforeUpdate(__instance); }
            catch (System.Exception e) { AutomapVR.Fail("hands", e); }
        }
    }

    [HarmonyPatch(typeof(DaggerfallExteriorAutomapWindow), nameof(DaggerfallExteriorAutomapWindow.Update))]
    static class ExteriorAutomapUpdatePatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallExteriorAutomapWindow __instance)
        {
            try { AutomapVR.BeforeUpdate(__instance); }
            catch (System.Exception e) { AutomapVR.Fail("hands", e); }
        }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), nameof(DaggerfallAutomapWindow.OnPush))]
    static class AutomapOpenedPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallAutomapWindow __instance) { AutomapVR.Opened(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallExteriorAutomapWindow), nameof(DaggerfallExteriorAutomapWindow.OnPush))]
    static class ExteriorAutomapOpenedPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallExteriorAutomapWindow __instance) { AutomapVR.Opened(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), nameof(DaggerfallAutomapWindow.OnPop))]
    static class AutomapClosedPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallAutomapWindow __instance) { AutomapVR.Closed(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallExteriorAutomapWindow), nameof(DaggerfallExteriorAutomapWindow.OnPop))]
    static class ExteriorAutomapClosedPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallExteriorAutomapWindow __instance) { AutomapVR.Closed(__instance); }
    }

    // The map's window isn't drawn while the hologram stands for it. A dialog over it draws it first (its previous
    // window), so the dialog is alone on the panel.
    [HarmonyPatch(typeof(DaggerfallPopupWindow), nameof(DaggerfallPopupWindow.Draw))]
    static class AutomapDrawPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallPopupWindow __instance) { return !AutomapVR.HidesWindow(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), "UpdateAutomapView")]
    static class AutomapRedrawPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallAutomapWindow __instance) { return !AutomapVR.SkipsRedraw(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallExteriorAutomapWindow), nameof(DaggerfallExteriorAutomapWindow.UpdateAutomapView))]
    static class ExteriorAutomapRedrawPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallExteriorAutomapWindow __instance) { return !AutomapVR.SkipsRedraw(__instance); }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), "ActionMoveUpstairs")]
    static class AutomapUpPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallAutomapWindow __instance) { return !AutomapVR.WalkFloors(__instance, 1f); }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), "ActionMoveDownstairs")]
    static class AutomapDownPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallAutomapWindow __instance) { return !AutomapVR.WalkFloors(__instance, -1f); }
    }

    [HarmonyPatch(typeof(DaggerfallAutomapWindow), "ActionResetView")]
    static class AutomapResetPatch
    {
        [HarmonyPostfix]
        static void Postfix() { AutomapVR.ResetView(); }
    }

    [HarmonyPatch(typeof(DaggerfallExteriorAutomapWindow), "ActionResetView")]
    static class ExteriorAutomapResetPatch
    {
        [HarmonyPostfix]
        static void Postfix() { AutomapVR.ResetView(); }
    }

    // DFU's own arrows (on the tablet's maps) point where its character does, which the head turns without
    [HarmonyPatch(typeof(Automap), nameof(Automap.UpdateAutomapStateOnWindowPush))]
    static class AutomapArrowPatch
    {
        [HarmonyPostfix]
        static void Postfix(GameObject ___gameobjectPlayerMarkerArrow)
        {
            if (___gameobjectPlayerMarkerArrow != null)
                ___gameobjectPlayerMarkerArrow.transform.rotation = Quaternion.Euler(0f, HologramScene.Facing, 0f);
        }
    }

    // (the town's is a stack: the arrow, a dark one under it a little behind, and a circle)
    [HarmonyPatch(typeof(ExteriorAutomap), "UpdatePlayerMarker")]
    static class ExteriorAutomapArrowPatch
    {
        [HarmonyPostfix]
        static void Postfix(GameObject ___gameobjectPlayerMarkerArrow, GameObject ___gameobjectPlayerMarkerArrowStamp, GameObject ___gameobjectPlayerMarkerCircle)
        {
            Quaternion turn = Quaternion.Euler(0f, HologramScene.Facing, 0f);
            if (___gameobjectPlayerMarkerArrow == null) return;
            ___gameobjectPlayerMarkerArrow.transform.rotation = turn;
            if (___gameobjectPlayerMarkerCircle != null) ___gameobjectPlayerMarkerCircle.transform.rotation = turn;
            if (___gameobjectPlayerMarkerArrowStamp == null) return;
            Vector3 at = ___gameobjectPlayerMarkerArrow.transform.position - turn * Vector3.forward * 0.8f;
            at.y = -10f;
            ___gameobjectPlayerMarkerArrowStamp.transform.SetPositionAndRotation(at, turn);
        }
    }

    // What DFU's dungeon map does with the mouse over it (its hover text, notes, teleporters) goes by what the pointer
    // points at in the hologram
    [HarmonyPatch(typeof(Automap), "GetRayCastNearestHitOnAutomapLayer")]
    static class AutomapPointPatch
    {
        [HarmonyPrefix]
        static bool Prefix(ref RaycastHit? nearestHit)
        {
            if (!AutomapVR.Showing || AutomapVR.ShowsTown) return true;
            AutomapVR.Pick pick;
            nearestHit = AutomapVR.Pointed(out pick) ? pick.hit : null;
            return false;
        }
    }
}
