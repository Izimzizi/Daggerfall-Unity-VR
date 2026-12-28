using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Single source of truth for VR pointer input on the DFU UI panel.
    // Instead of moving the OS cursor, the pointer position and button state are
    // injected straight into DFU (see UIInputPatches), so monitor resolution and
    // window focus no longer matter.
    //
    // Coordinates: DFU lays its IMGUI out in screen-pixel space (0..Screen.width,
    // 0..Screen.height, top-left origin) and stretches that onto the render texture.
    // So a UV on the panel maps to layout space as (u * Screen.width, (1 - v) * Screen.height).
    public static class VRUIInput
    {
        // Pointer is over the DFU panel this frame
        public static bool Active { get; private set; }
        // Cursor in DFU layout space, top-left origin
        public static Vector2 Cursor { get; private set; }
        public static Vector3 HitPoint { get; private set; }
        // The surface's normal at HitPoint, toward the pointer (the laser's dot lies flat on it)
        public static Vector3 HitNormal { get; private set; }

        // Left click: dominant trigger or Menu Select
        public static bool Button { get; private set; }
        public static bool ButtonDown { get; private set; }
        public static bool ButtonUp { get; private set; }
        // Right click (item info etc.): Menu Info
        public static bool Button1 { get; private set; }
        public static bool Button1Down { get; private set; }
        public static bool Button1Up { get; private set; }

        // Discrete mouse-wheel ticks emitted from the thumbstick, rate limited
        public static float ScrollTick { get; private set; }

        // Laser origins per hand (indexed by VRHand); set by SPC
        public static readonly Transform[] Pointers = new Transform[2];
        // Each hand's laser: children of Pointers at the same place, turned to the smoothed aim while the VR
        // settings window's Laser Smoothing is on (SPC). Everything the laser hits or clicks goes along these;
        // grabbing and holding use Pointers, which follow the controller exactly
        public static readonly Transform[] Aims = new Transform[2];

        // Hand that drives DFU windows: the one the laser is out in (MenuLaser), or the last one it was out in
        public static VRHand ActiveHand { get { return activeHandChosen ? activeHand : VRControls.Dominant; } }
        static VRHand activeHand;
        static bool activeHandChosen;

        public static Transform Pointer
        {
            get
            {
                Transform pointer = Pointers[(int)ActiveHand];
                return pointer != null ? pointer : Pointers[(int)VRControls.Dominant];
            }
        }

        // The active hand's laser (Aims), or its pointer without one
        public static Transform Aim { get { return AimOf(ActiveHand) ?? AimOf(VRControls.Dominant); } }

        public static Transform AimOf(VRHand hand)
        {
            Transform aim = Aims[(int)hand];
            return aim != null ? aim : Pointers[(int)hand];
        }

        // The live DaggerfallUI, captured in its Awake (see VRUITrackInstancePatch)
        public static DaggerfallUI TrackedUI;

        const float RaycastDistance = 20f;
        const float ScrollDeadzone = 0.2f;
        // Wheel ticks per second at full stick deflection
        const float ScrollTicksPerSecond = 12f;

        // Finger poke: with grip held (a pointing hand), a fingertip within reach of the panel's front
        // side takes over from the laser
        public static bool PokeActive { get; private set; }
        public static VRHand PokeHand { get; private set; }
        // The panel's facing (viewing direction) while poking, for drawing the fingertip dot
        public static Vector3 PokeNormal { get; private set; }
        // Fingertip distance in front of the panel (negative = pushed in), and whether it is over the panel
        public static float PokeDepth { get; private set; }
        public static bool PokeOverPanel { get; private set; }
        static bool pokePressed;
        static float lastPokeDepth = float.MaxValue;
        static Vector2 pressCursor;
        static Vector3 pressPoint;
        static bool cursorFrozen;
        // Meters. Poke mode starts within PokeEnter in front of the panel and ends past PokeExit
        const float PokeEnter = 0.15f;
        const float PokeExit = 0.20f;
        // A press releases once the fingertip is back out this far
        const float PokeRelease = 0.008f;
        // Fingertip this far behind the surface no longer counts (reaching through the panel)
        const float PokeBehind = 0.06f;
        // Slack around the panel edges, as a fraction of its size
        const float PokeMargin = 0.05f;
        // The cursor stays where the press started until the finger has moved this far along the panel
        const float FreezeDistance = 0.01f;

        // Touch scrolling: a poke that starts on something DFU scrolls with the wheel (TouchScroll) holds its click
        // back. Moving the fingertip past DragSlop along the panel makes it a drag, sent to DFU as wheel ticks at
        // the press position, one per row the finger travels; otherwise the release clicks where it started.
        public static bool Scrolling { get; private set; }
        static bool pokeHeldBack;
        // A held-back press that stays still this long (seconds) goes through to DFU as a held press, for
        // what acts while the mouse is held (the class questions' parchment scrolls while its rolled ends are held)
        const float HoldToPress = 0.35f;
        static float pressTime;
        // A press (3D menus) is let go when the finger slides from where it started (a button's well, or the
        // raised plate) to somewhere else, and pressed again a frame later when that's a well (pokeLifted).
        // Not for a press held back for scrolling, or one on a scroll thumb.
        static bool pokeSlides, pokeLifted;
        static int pokeRegion;
        // The window a press started on: once another is on top, sliding doesn't press again (closing an item's
        // info box with a touch mustn't press the item under it, which opens the box again)
        static object pokeWindow;
        static bool pokeDragging;
        static bool tapNow;
        static float scrollStep;
        static float dragLastY;
        static float scrollPixels;
        static float dragVelocity;
        static bool coasting;
        static float coastStart;
        // Meters on the panel before a held-back press becomes a drag
        const float DragSlop = 0.012f;
        // A released drag coasts on, slowing with this time constant (seconds), until under CoastMinRows rows a second
        const float CoastDecay = 0.25f;
        const float CoastMinRows = 3f;
        const float CoastMaxTime = 1.5f;
        // Finger travel not yet sent is capped at this many rows, so a fast flick doesn't scroll on after the finger stops
        const float MaxPendingRows = 3f;

        // Double tap: two poke clicks this close in time and on the panel count as a double click, whatever DFU's
        // own 0.3 s limit says (a fingertip has to come back out of the panel between taps). Other poke clicks never
        // double click. Read by VRUIDoubleClickPatch while DFU's components update; negative = leave DFU's delay alone.
        public static float DoubleClickOverride { get; private set; } = -1f;
        static float lastPokeClickTime = -10f;
        static Vector3 lastPokeClickPoint;
        const float DoubleTapTime = 0.6f;
        const float DoubleTapDistance = 0.025f;

        // Scroll bar thumbs: with 3D menus a thumb stands Panel3D.ThumbHeight out of the panel on its raised
        // track (Surface3D.ButtonHeight) and neither sinks, so a fingertip takes it as it touches its top (ThumbTouchDepth into it) rather than at the face,
        // and lets go PokeRelease back out of that. Any press on a scroll bar (finger or laser) ticks the
        // controller each time the bar's ScrollIndex changes.
        const float ThumbTouchDepth = 0.0015f;
        static float pokeSurface;
        static VerticalScrollBar pressBar;
        static int pressBarIndex;

        static int lastPolledFrame = -1;
        static float scrollAccumulator;
        static Collider panelCollider;
        static Bounds panelBounds;

        // Safe to call any number of times per frame: only the first call does work,
        // so the result is identical no matter whether SPC.Update or a DFU patch runs first.
        public static void Poll()
        {
            if (lastPolledFrame == Time.frameCount)
                return;
            lastPolledFrame = Time.frameCount;

            bool wasButton = Button;
            bool wasButton1 = Button1;
            Active = false;
            ScrollTick = 0;
            tapNow = false;

            // The laser comes out in the hand whose trigger is pulled (MenuLaser). While it's always there, pulling the
            // other hand's trigger hands it over (not in the middle of a drag)
            ButtonPressEffect.Tick();
            VRHand? laserIn = MenuLaser.OutIn;
            VRHand other = ActiveHand == VRHand.Left ? VRHand.Right : VRHand.Left;
            if (laserIn.HasValue)
            {
                activeHand = laserIn.Value;
                activeHandChosen = true;
            }
            else if (MenuLaser.Always && !wasButton && Pointers[(int)other] != null && VRControls.TriggerDown(other) && !PanelGrip.Holding(other) && IsUIOpen())
            {
                activeHand = other;
                activeHandChosen = true;
            }

            bool wasPoking = PokeActive;
            PokeActive = false;
            Collider col = PanelIfUsable();
            bool panelUsable = col != null;
            // The automap's console and hologram are there in the panel's place. The hand that carries the console points at
            // nothing, so the other one's laser has the map (and so with the altar's book)
            bool map = AutomapVR.ReplacesPanel;
            other = ActiveHand == VRHand.Left ? VRHand.Right : VRHand.Left;
            if ((map || PanelStandIn.There) && PanelGrip.Holding(ActiveHand) && !PanelGrip.Holding(other))
            {
                activeHand = other;
                activeHandChosen = true;
            }

            // Hands that take hold of the automap's hologram, before they could poke or click
            AutomapVR.PollHands();

            if (panelUsable)
                UpdatePoke(col, wasPoking);
            else
                ResetPoke();
            if (PokeActive) MenuLaser.AtFinger(PokeHand);

            // A hand carrying a menu, or with a fistful of the automap's hologram, a dial of the altar's or an ingredient, has no
            // laser
            bool carrying = PanelGrip.Holding(ActiveHand) || AutomapVR.HandOn(ActiveHand) || PanelStandIn.HandOn(ActiveHand) || !MenuLaser.Out(ActiveHand);
            // (away, the scroll stick still scrolls what a hand points at: it's looked for only meanwhile)
            bool scrolls = carrying && MenuLaser.Scrolls;
            if (!PokeActive && panelUsable && (!carrying || scrolls))
            {
                Vector3 point, normal;
                for (int i = 0; i < (scrolls ? 2 : 1) && !Active; i++)
                {
                    VRHand hand = i == 0 ? ActiveHand : ActiveHand == VRHand.Left ? VRHand.Right : VRHand.Left;
                    Transform aim = i == 0 && !scrolls ? Aim : AimOf(hand);
                    if (aim == null || scrolls && PanelGrip.Holding(hand) || !LaserHit(col, aim, out point, out normal)) continue;
                    Cursor = ToCursor(HitToUV(point));
                    HitPoint = point;
                    HitNormal = normal;
                    Active = true;
                }
            }
            PanelStandIn.NoLaser();
            if (PanelStandIn.There && Aim != null && !carrying)
            {
                Vector3 point, normal;
                if (PanelStandIn.PointAt(Aim, out point, out normal))
                {
                    // Nothing of DFU's window is under the pointer: what stands there presses its buttons itself
                    Cursor = new Vector2(-5000f, -5000f);
                    HitPoint = point;
                    HitNormal = normal;
                    Active = true;
                }
            }
            AutomapConsole.NoLaser();
            if (map && Aim != null && !carrying && !AutomapVR.FingerIn(ActiveHand))
            {
                Vector3 point, normal;
                Vector2 cursor;
                if (AutomapConsole.PointAt(Aim, out point, out normal, out cursor))
                {
                    Cursor = cursor;
                    HitPoint = point;
                    HitNormal = normal;
                    Active = true;
                }
            }

            bool pokeButton = PokeActive && ((pokePressed && !pokeHeldBack) || tapNow);
            // (with a fingertip over the panel the select and info buttons work without the laser)
            bool pressed = pokeButton || (MenuLaser.Held(ActiveHand) && !carrying) || (PokeActive ? VRControls.Get(VRAction.MenuSelect) : MenuLaser.PressHeld(ActiveHand));
            bool pressed1 = PokeActive ? VRControls.Get(VRAction.MenuInfo) : MenuLaser.InfoHeld(ActiveHand);

            // A press only starts while pointing at the panel, but a held press
            // survives sliding off it so drags (scrollbars, sliders) end cleanly.
            Button = pressed && (Active || wasButton);
            ButtonDown = Button && !wasButton;
            if (ButtonDown) Panel3D.Refused(Cursor, PokeActive ? PokeHand : ActiveHand);
            ButtonUp = !Button && wasButton;
            Button1 = pressed1 && (Active || wasButton1);
            Button1Down = Button1 && !wasButton1;
            Button1Up = !Button1 && wasButton1;

            DoubleClickOverride = -1f;
            if (ButtonDown && pokeButton)
            {
                float now = Time.unscaledTime;
                bool twice = now - lastPokeClickTime < DoubleTapTime && (pressPoint - lastPokeClickPoint).magnitude < DoubleTapDistance;
                DoubleClickOverride = twice ? 1e6f : 0f;
                // A third tap starts over rather than double clicking again
                lastPokeClickTime = twice ? -10f : now;
                lastPokeClickPoint = pressPoint;
            }

            // (on the map the sticks move it, AutomapConsole)
            if (Active && !map)
            {
                Vector2 stick = VRControls.MenuScroll;
                if (Mathf.Abs(stick.y) > ScrollDeadzone)
                {
                    scrollAccumulator += stick.y * ScrollTicksPerSecond * Time.unscaledDeltaTime;
                    if (scrollAccumulator >= 1f) { ScrollTick = 0.1f; scrollAccumulator -= 1f; }
                    else if (scrollAccumulator <= -1f) { ScrollTick = -0.1f; scrollAccumulator += 1f; }
                }
                else
                {
                    scrollAccumulator = 0;
                }
            }
            else
            {
                scrollAccumulator = 0;
            }

            UpdateTouchScroll(pressed);
            UpdateBarFeedback();
            UpdateArrowRepeat();
        }

        // A scroll arrow held down (finger or laser) clicks again, like the VR menus' arrows: after
        // ArrowRepeatDelay, then every ArrowRepeatInterval, while the press stays on it. DFU's arrows step once per click.
        const float ArrowRepeatDelay = 0.4f, ArrowRepeatInterval = 0.08f;
        static DaggerfallWorkshop.Game.UserInterface.Button heldArrow;
        static VerticalScrollBar heldArrowBar;
        static int heldArrowDirection;
        static float arrowRepeatAt;
        // How often the button held now has clicked again
        internal static int HeldRepeats { get; private set; }
        static MethodInfo triggerMouseClick;
        static bool triggerLooked;

        static void UpdateArrowRepeat()
        {
            if (ButtonDown)
            {
                // (the mod's own keys that go on are Panel3D's: an effect's numbers in the spell maker)
                heldArrow = TouchScroll.ScrollArrowAt(Cursor, out heldArrowBar, out heldArrowDirection) ?? Panel3D.RepeatingKeyAt(Cursor);
                HeldRepeats = 0;
                arrowRepeatAt = Time.unscaledTime + ArrowRepeatDelay;
            }
            if (!Button || heldArrow == null || !heldArrow.Enabled || !heldArrow.Rectangle.Contains(Cursor))
            {
                heldArrow = null;
                HeldRepeats = 0;
                return;
            }
            if (Time.unscaledTime < arrowRepeatAt) return;
            arrowRepeatAt = Time.unscaledTime + ArrowRepeatInterval;
            HeldRepeats++;
            // The arrow's own click: some step the bar, the list pickers' move the selection
            if (ClickArrow(heldArrow))
                VRControls.Haptic(activeHand, 0.01f, 0.25f);
            else if (heldArrowBar != null)
                heldArrowBar.ScrollIndex += heldArrowDirection;
        }

        // Runs the arrow's own click handlers (DFU's BaseScreenComponent.TriggerMouseClick)
        static bool ClickArrow(DaggerfallWorkshop.Game.UserInterface.Button arrow)
        {
            if (!triggerLooked)
            {
                triggerLooked = true;
                triggerMouseClick = AccessTools.Method(typeof(BaseScreenComponent), "TriggerMouseClick");
                if (triggerMouseClick == null) Debug.LogWarning("VRUIInput: TriggerMouseClick not found; held scroll arrows step the bar");
            }
            if (triggerMouseClick == null) return false;
            ParameterInfo[] parameters = triggerMouseClick.GetParameters();
            object[] args = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue :
                    parameters[i].ParameterType.IsValueType ? System.Activator.CreateInstance(parameters[i].ParameterType) : null;
            try { triggerMouseClick.Invoke(arrow, args); return true; }
            catch (System.Exception e) { Debug.LogWarning("VRUIInput: held scroll arrow click failed: " + e.Message); triggerMouseClick = null; return false; }
        }

        // Where a laser meets the shown part of the panel. With 3D menus the window's surface stands in front of
        // the panel: aim at it there (the plate, or a raised platform's top), so the dot and the click are where the
        // surface is seen. That's worked out from the face's plane, not where the ray meets the panel's collider: a
        // ray at a slant onto the plate's edge meets the plate inside the window but the face beyond the panel, and
        // went through
        static bool LaserHit(Collider col, Transform pointer, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;
            Ray ray = new Ray(pointer.position, pointer.forward);
            float lift = Panel3D.SurfaceLift;
            Transform panel = col.transform;
            Vector3 front = -panel.forward;
            Vector3 face = panel.TransformPoint(new Vector3(panelBounds.center.x, panelBounds.center.y, panelBounds.min.z));
            if (lift > 0f && Vector3.Dot(ray.origin - face, front) > 0f && Vector3.Dot(ray.direction, front) < 0f)
            {
                normal = front;
                // The plate first, then the height of what's seen there (a second pass settles a platform's edge, a few
                // more the quest log's rolls)
                float height = lift * Var.worldScale;
                bool met = false;
                for (int i = 0; i < 6; i++)
                {
                    float distance;
                    if (!new Plane(normal, face + normal * height).Raycast(ray, out distance) || distance > RaycastDistance) break;
                    point = ray.GetPoint(distance);
                    met = true;
                    float seen = Panel3D.LaserSurfaceAt(point);
                    if (Mathf.Abs(seen - height) < 0.0001f) break;
                    height = seen;
                }
                // Not clamped to the board: a point past its edge is off the window, and so is one past the quest
                // log's torn paper
                if (!met || !InContent(UnclampedUV(point), 0f) || Panel3D.OffScroll(point)) return false;
                normal = Panel3D.LaserNormalAt(point, normal);
                return true;
            }
            RaycastHit hit;
            if (!col.Raycast(ray, out hit, RaycastDistance))
                return false;
            point = hit.point;
            normal = Vector3.Dot(hit.normal, ray.direction) < 0f ? hit.normal : -hit.normal;
            return InContent(HitToUV(point), 0f);
        }

        // Where this hand's laser points on the panel, as a layout position (for gestures that use both hands)
        internal static bool TryLaser(VRHand hand, out Vector2 cursor)
        {
            cursor = Vector2.zero;
            if (PanelGrip.Holding(hand) || !MenuLaser.Gripping) return false;   // a hand carrying a menu has no laser
            Collider col = PanelIfUsable();
            Transform pointer = AimOf(hand);
            Vector3 point, normal;
            if (col == null || pointer == null || !LaserHit(col, pointer, out point, out normal))
                return false;
            cursor = ToCursor(HitToUV(point));
            return true;
        }

        // This hand's pointing fingertip within poke reach in front of the panel (grip held), as a layout position,
        // and its depth in front of the panel's face in the player's metres (negative = pushed in)
        internal static bool TryFingertip(VRHand hand, out Vector2 cursor, out float depth)
        {
            cursor = Vector2.zero;
            depth = 0f;
            Collider col = PanelIfUsable();
            Vector3 tip;
            if (col == null)
                return false;
            Transform panel = col.transform;
            Vector3 normal = -panel.forward;
            if (!Pointing(hand) || !HandSkeleton.TryGetPokePoint(hand, normal, out tip))
                return false;
            Vector3 origin = panel.TransformPoint(new Vector3(panelBounds.center.x, panelBounds.center.y, panelBounds.min.z));
            float worldDepth = Vector3.Dot(tip - origin, normal);
            depth = worldDepth / Var.worldScale;
            if (depth > PokeEnter || depth < -PokeBehind)
                return false;
            Vector2 uv = HitToUV(tip - normal * worldDepth);
            if (!InContent(uv, PokeMargin))
                return false;
            cursor = ToCursor(uv);
            return true;
        }

        // Grip held, and not to carry a menu or the automap's hologram
        internal static bool Pointing(VRHand hand) { return VRControls.Grip(hand) && !PanelGrip.Holding(hand) && !AutomapVR.HandOn(hand) && !PanelStandIn.HandOn(hand); }

        // The panel while it shows a window (null while the automap's hologram or the spell maker's altar is there instead)
        static Collider PanelIfUsable()
        {
            Collider col = Var.isCalibrated && IsUIOpen() && !VRSettingsWindow.Welcoming && !AutomapVR.ReplacesPanel && !PanelStandIn.There ? GetPanelCollider() : null;
            return col != null && col.enabled && col.gameObject.activeInHierarchy ? col : null;
        }

        // The player's metres per DFU layout pixel on the panel (0 before the panel exists)
        internal static float MetresPerLayoutPixel
        {
            get
            {
                Collider col = GetPanelCollider();
                if (col == null || Screen.width <= 0) return 0f;
                float boardWidth = panelBounds.size.x * Mathf.Abs(col.transform.lossyScale.x) / Var.worldScale;
                float layoutWidth = PanelGrab.Crop.width * Screen.width;
                return layoutWidth > 0f ? boardWidth / layoutWidth : 0f;
            }
        }

        // A held-back fingertip press (TouchScroll) that has turned into a drag
        internal static bool PokeDragging { get { return PokeActive && pokePressed && pokeHeldBack && pokeDragging; } }

        // The held-back fingertip press won't click when it lifts (a two-finger pinch took it over)
        internal static void CancelPokeTap()
        {
            if (pokePressed && pokeHeldBack && !pokeDragging)
            {
                pokeDragging = true;
                dragLastY = Cursor.y;
            }
        }

        // Turns drag travel (and the coast after a flick) into wheel ticks at the press position
        static void UpdateTouchScroll(bool pressed)
        {
            float dt = Time.unscaledDeltaTime;
            if (coasting)
            {
                // Any new press stops it, like a finger on a tablet
                if (pressed || pokePressed || Time.unscaledTime - coastStart > CoastMaxTime)
                    coasting = false;
                else
                {
                    dragVelocity *= Mathf.Exp(-dt / CoastDecay);
                    scrollPixels += dragVelocity * dt;
                    if (Mathf.Abs(dragVelocity) < scrollStep * CoastMinRows)
                        coasting = false;
                }
            }

            bool dragging = PokeActive && pokePressed && pokeHeldBack && pokeDragging;
            Scrolling = dragging || coasting;
            if (!Scrolling)
            {
                scrollPixels = 0f;
                return;
            }

            float max = scrollStep * MaxPendingRows;
            scrollPixels = Mathf.Clamp(scrollPixels, -max, max);
            // Finger moving down the panel pulls the list down, showing earlier rows: wheel up
            if (scrollPixels >= scrollStep) { ScrollTick = 0.1f; scrollPixels -= scrollStep; }
            else if (scrollPixels <= -scrollStep) { ScrollTick = -0.1f; scrollPixels += scrollStep; }
            // A tick per row; fine steps (a pixel of text) would buzz all the time
            if (ScrollTick != 0f && dragging && scrollStep >= Screen.height / 200f * 3f)
                VRControls.Haptic(PokeHand, 0.01f, 0.15f);
            Cursor = pressCursor;
        }

        static void ResetPoke()
        {
            // A drag whose finger leaves the panel coasts on; a held-back press that didn't move is dropped
            EndHeldBack(false);
            pokePressed = false;
            pokeLifted = false;
            lastPokeDepth = float.MaxValue;
        }

        // A held-back press ends: a moving drag starts coasting; a press that didn't move clicks if it was released
        static void EndHeldBack(bool released)
        {
            if (pokePressed && pokeHeldBack)
            {
                if (pokeDragging)
                {
                    coasting = Mathf.Abs(dragVelocity) > scrollStep * CoastMinRows;
                    coastStart = Time.unscaledTime;
                }
                else if (released)
                    tapNow = true;
            }
            pokeHeldBack = false;
            pokeDragging = false;
        }

        // Picks the fingertip nearest the panel's front within reach, then runs the press state machine:
        // a press starts when the fingertip crosses the surface from the front (never from behind or the
        // side) and ends when it comes back out past PokeRelease.
        static void UpdatePoke(Collider col, bool wasPoking)
        {
            Transform panel = col.transform;
            // Viewers look along the panel's +Z, so its front faces -Z
            Vector3 normal = -panel.forward;
            // The board mesh has some thickness: measure from its visible front face, not its middle,
            // or the finger sinks into the picture before a press registers
            Vector3 origin = panel.TransformPoint(new Vector3(panelBounds.center.x, panelBounds.center.y, panelBounds.min.z));
            PokeNormal = panel.forward;

            bool found = false;
            VRHand best = VRHand.Right;
            float bestDepth = float.MaxValue;
            Vector3 bestPoint = Vector3.zero;
            Vector2 bestUV = Vector2.zero;
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                // Only a pointing hand (grip held) pokes; an open hand on the panel does nothing
                if (!Pointing((VRHand)h)) continue;
                if (!HandSkeleton.TryGetPokePoint((VRHand)h, normal, out tip)) continue;
                bool continuing = wasPoking && PokeHand == (VRHand)h;
                // In the player's own metres (the rig's scale divided out), like Panel3D's key heights
                float worldDepth = Vector3.Dot(tip - origin, normal);
                float depth = worldDepth / Var.worldScale;
                // A held press lasts as long as the drawn finger is held at the panel (HandContact), however far
                // the real finger goes through
                float behind = continuing && (pokePressed || pokeLifted) ? HandContact.PanelMaxBehind : PokeBehind;
                if (depth > (continuing ? PokeExit : PokeEnter) || depth < -behind) continue;
                // A new poke has to start in front of the panel
                if (!continuing && depth <= 0f) continue;
                Vector3 onPanel = tip - normal * worldDepth;
                Vector2 uv = HitToUV(onPanel);
                if (!InContent(uv, PokeMargin)) continue;
                if (depth < bestDepth)
                {
                    found = true;
                    best = (VRHand)h;
                    bestDepth = depth;
                    bestPoint = onPanel;
                    bestUV = uv;
                }
            }

            if (!found)
            {
                ResetPoke();
                return;
            }
            if (!wasPoking || PokeHand != best)
            {
                EndHeldBack(false);
                pokePressed = false;
                pokeLifted = false;
                lastPokeDepth = bestDepth;
            }

            PokeHand = best;
            PokeActive = true;
            activeHand = best;
            activeHandChosen = true;

            Vector2 cursor = ToCursor(new Vector2(Mathf.Clamp01(bestUV.x), Mathf.Clamp01(bestUV.y)));
            float thumbHere = ThumbSurface(cursor);
            // The inventory's item slots, raised or sunken, are pressed at their surface, the cursor held still for
            // the click
            float slotHere = thumbHere > 0f ? 0f : Mathf.Max(0f, Panel3D.SlotSurfaceAt(cursor) - ThumbTouchDepth);
            // A list's rows (the talk window's topics and conversation, a save list) are pressed as the finger
            // touches the stone they're drawn on, not pushed through it to the face; the cursor held still too
            if (!pokePressed && thumbHere <= 0f && slotHere <= 0f && Panel3D.SurfaceLift > 0f && TouchScroll.ListAt(cursor))
                slotHere = Mathf.Max(0f, Panel3D.SurfaceAt(bestPoint) / Var.worldScale - ThumbTouchDepth);
            float surface = pokePressed ? pokeSurface : thumbHere > 0f ? thumbHere : slotHere;
            bool raised = Panel3D.SurfaceAt(bestPoint) > 0f;
            // A slide goes on while the finger stays near the surface: up to a key's top and a little more
            if (bestDepth > Panel3D.ThumbHeight + PokeRelease)
            {
                pokeLifted = false;
                // Out in front: what's on top now is the window this finger works on
                pokeWindow = TopWindow();
            }
            // Where the finger is: a well's index, or -2 on the raised plate (or a scroll thumb)
            int region = raised ? -2 : Panel3D.WellAt(bestPoint);
            bool onButton = !raised && Panel3D.OnWellButton(bestPoint, region);
            // A thumb being dragged, or text being scrolled, goes on over stone and its track, and lets go only
            // onto a button
            bool leaving = region != pokeRegion && ((pokeSurface <= 0f && !pokeHeldBack) || onButton);
            bool justLet = false;
            if (pokePressed && pokeSlides && leaving)
            {
                // Let go this frame; DFU needs a frame up before the next button's press (a held-back press
                // that slid off doesn't click where it started)
                EndHeldBack(!pokeHeldBack);
                pokePressed = false;
                pokeLifted = TopWindow() == pokeWindow;
                surface = thumbHere;
                justLet = true;
            }
            // Whatever the finger pushes down is pressed, wherever it came from (in this window): a button it
            // has pushed all the way to the face, or a scroll thumb it touches (sliding on from another press)
            bool slidIn = !justLet && !pokePressed && TopWindow() == pokeWindow && (pokeLifted || bestDepth <= 0f) &&
                (thumbHere > 0f ? bestDepth <= thumbHere : onButton && bestDepth <= 0f);
            if (!pokePressed && ((!justLet && lastPokeDepth > surface && bestDepth <= surface) || slidIn))
            {
                pokeLifted = false;
                pokeSurface = surface;
                pokePressed = true;
                pressCursor = cursor;
                pressPoint = bestPoint;
                // A thumb follows the finger at once; elsewhere the cursor holds still for the click
                cursorFrozen = surface <= 0f || slotHere > 0f;
                VRControls.Haptic(best, 0.02f, 0.5f);
                coasting = false;
                pokeHeldBack = TouchScroll.TryFind(cursor, out scrollStep);
                pressTime = Time.unscaledTime;
                pokeSlides = true;
                pokeRegion = region;
                pokeWindow = TopWindow();
                pokeDragging = false;
                scrollPixels = 0f;
                dragVelocity = 0f;
            }
            else if (pokePressed && bestDepth > pokeSurface + PokeRelease)
            {
                EndHeldBack(true);
                pokePressed = false;
            }
            // Not a press whose drag pans (the travel map's endless step): a second finger may still come to pinch,
            // and its first finger mustn't click when it lifts
            if (pokePressed && pokeHeldBack && !pokeDragging && !float.IsInfinity(scrollStep) && Time.unscaledTime - pressTime > HoldToPress &&
                (bestPoint - pressPoint).magnitude <= DragSlop)
            {
                // Held still: a long press, DFU gets it held down where it started
                pokeHeldBack = false;
                cursorFrozen = true;
            }
            if (pokePressed && pokeHeldBack)
            {
                // Pressed on a list: the click waits for the release, and moving the finger drags the list instead
                if (!pokeDragging && (bestPoint - pressPoint).magnitude > DragSlop)
                {
                    pokeDragging = true;
                    dragLastY = cursor.y;
                }
                if (pokeDragging)
                {
                    float dy = cursor.y - dragLastY;
                    dragLastY = cursor.y;
                    scrollPixels += dy;
                    float dt = Time.unscaledDeltaTime;
                    if (dt > 0f)
                        dragVelocity = Mathf.Lerp(dragVelocity, dy / dt, 0.3f);
                }
                cursor = pressCursor;
            }
            else if (tapNow)
            {
                cursor = pressCursor;
            }
            else if (pokePressed && cursorFrozen)
            {
                if ((bestPoint - pressPoint).magnitude > FreezeDistance) cursorFrozen = false;
                else cursor = pressCursor;
            }
            lastPokeDepth = bestDepth;
            PokeDepth = bestDepth;
            PokeOverPanel = bestUV.x >= 0f && bestUV.x <= 1f && bestUV.y >= 0f && bestUV.y <= 1f;

            Cursor = cursor;
            HitPoint = bestPoint;
            Active = true;
        }

        static object TopWindow()
        {
            DaggerfallUI ui = TrackedUI;
            return ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow : null;
        }

        // Where a fingertip press starts at this layout position, metres in front of the panel's face: just
        // into the top of a 3D scroll thumb, otherwise the face
        static float ThumbSurface(Vector2 cursor)
        {
            if (Panel3D.SurfaceLift <= 0f) return 0f;
            // A pause menu slider's trough: pressed as the finger touches its floor, and the bar follows it (Panel3D.Pause)
            float trough = Panel3D.TrackSurfaceAt(cursor);
            if (trough > 0f) return Mathf.Max(0f, trough - ThumbTouchDepth);
            bool onThumb;
            if (TouchScroll.ScrollBarAt(cursor, out onThumb) == null) return 0f;
            // The thumb's top, or the raised track's round it
            return Mathf.Max(0f, (onThumb ? Panel3D.ThumbHeight : Surface3D.ButtonHeight) - ThumbTouchDepth);
        }

        // A press that started on a DFU scroll bar ticks the controller as the bar moves (dragging the thumb)
        static void UpdateBarFeedback()
        {
            if (ButtonDown)
            {
                bool onThumb;
                pressBar = TouchScroll.ScrollBarAt(Cursor, out onThumb);
                if (pressBar != null) pressBarIndex = pressBar.ScrollIndex;
            }
            if (!Button || pressBar == null)
            {
                pressBar = null;
                return;
            }
            int index = pressBar.ScrollIndex;
            if (index != pressBarIndex)
            {
                pressBarIndex = index;
                VRControls.Haptic(PokeActive ? PokeHand : ActiveHand, 0.01f, 0.15f);
            }
        }

        // Off everything: where the pointer is for DFU while neither a laser nor a fingertip is on the panel, or the PC's
        // mouse lying somewhere over the window would light up, and explain, whatever is there. Moved or clicked, the mouse
        // works for a while (for testing at the desk)
        internal static readonly Vector2 Nowhere = new Vector2(-5000f, -5000f);
        static Vector3 mouseWas;
        static float mouseMovedAt = -10f, mouseTurnedAt = -10f;
        static int mouseFrame = -1;

        internal static bool MouseUsed
        {
            get
            {
                if (mouseFrame != Time.frameCount)
                {
                    // (moved in two frames soon after each other: DFU locking or freeing the cursor makes it jump once)
                    float now = Time.unscaledTime;
                    bool moved = mouseFrame >= 0 && (Input.mousePosition - mouseWas).sqrMagnitude > 4f;
                    if (moved && now - mouseTurnedAt < 0.2f || Input.GetMouseButton(0) || Input.GetMouseButton(1)) mouseMovedAt = now;
                    if (moved) mouseTurnedAt = now;
                    mouseFrame = Time.frameCount;
                    mouseWas = Input.mousePosition;
                }
                return Time.unscaledTime - mouseMovedAt < 3f;
            }
        }

        // Any window above the HUD (title menu, inventory, pause, dialogs...) counts as open UI
        public static bool IsUIOpen()
        {
            // Never touch DaggerfallUI.Instance here: when no UI exists yet it *creates* one,
            // and this runs every frame from startup. Use the instance DFU itself created.
            DaggerfallUI ui = TrackedUI;
            if (ui == null || ui.UserInterfaceManager == null)
                return false;
            object top = ui.UserInterfaceManager.TopWindow;
            return top != null && top != (object)ui.DaggerfallHUD;
        }

        static Collider GetPanelCollider()
        {
            if (panelCollider == null)
            {
                GameObject vrui = GameObject.Find("VRUI");
                if (vrui != null)
                {
                    panelCollider = vrui.GetComponent<MeshCollider>();
                    // The collider keeps the board mesh; the renderer's mesh changes while a window is shown
                    MeshCollider meshCollider = panelCollider as MeshCollider;
                    panelBounds = meshCollider != null && meshCollider.sharedMesh != null ? meshCollider.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
                }
            }
            return panelCollider;
        }

        // The open game panel's front face as a solid surface for the drawn hand (HandContact): a point on it,
        // its outward normal (towards the viewer), and whether a point lies over the shown window (with margin,
        // in panel UV). False while no window is open on the panel.
        public static bool TryGetSolidFace(out Vector3 origin, out Vector3 normal)
        {
            origin = normal = Vector3.zero;
            Collider col = PanelIfUsable();
            if (col == null)
                return false;
            Transform panel = col.transform;
            normal = -panel.forward;
            origin = panel.TransformPoint(new Vector3(panelBounds.center.x, panelBounds.center.y, panelBounds.min.z));
            return true;
        }

        public static Collider PanelCollider { get { return panelCollider; } }

        // The open game panel as a solid box for the drawn hand (HandContact): the shown window's part of the face
        // (PanelGrab.Content, which the 3D block covers too) and the block's depth behind it
        public static bool TryGetSolidBox(out HandContact.SolidBox box)
        {
            box = default(HandContact.SolidBox);
            Vector3 origin, normal;
            if (!TryGetSolidFace(out origin, out normal)) return false;
            Transform panel = panelCollider.transform;
            Rect c = PanelGrab.Content;
            // (the quest log's paper is narrower than its picture)
            Vector4 inset = Panel3D.SolidInset;
            c = Rect.MinMaxRect(c.xMin + inset.x * c.width, c.yMin + inset.y * c.height, c.xMax - inset.z * c.width, c.yMax - inset.w * c.height);
            float z = panelBounds.min.z;
            Vector3 c00 = panel.TransformPoint(new Vector3(Mathf.Lerp(panelBounds.min.x, panelBounds.max.x, c.xMin), Mathf.Lerp(panelBounds.min.y, panelBounds.max.y, c.yMin), z));
            Vector3 c10 = panel.TransformPoint(new Vector3(Mathf.Lerp(panelBounds.min.x, panelBounds.max.x, c.xMax), Mathf.Lerp(panelBounds.min.y, panelBounds.max.y, c.yMin), z));
            Vector3 c01 = panel.TransformPoint(new Vector3(Mathf.Lerp(panelBounds.min.x, panelBounds.max.x, c.xMin), Mathf.Lerp(panelBounds.min.y, panelBounds.max.y, c.yMax), z));
            box.corner = c00;
            box.width = (c10 - c00).magnitude;
            box.height = (c01 - c00).magnitude;
            if (box.width < 1e-5f || box.height < 1e-5f) return false;
            box.right = (c10 - c00) / box.width;
            box.up = (c01 - c00) / box.height;
            box.normal = normal;
            box.depth = (Panel3D.On ? Panel3D.BackDepth : 0.002f) * Var.worldScale;
            box.rim = Panel3D.SurfaceLift * Var.worldScale;
            box.highest = Panel3D.SurfaceLift > 0f ? Surface3D.Highest * Var.worldScale : 0f;
            return true;
        }

        // The panel mesh is a flat board in its local XY plane with UVs spanning its bounds.
        // Mapping through the bounds avoids RaycastHit.textureCoord, which needs a CPU-readable, non-convex mesh.
        static Vector2 HitToUV(Vector3 worldPoint)
        {
            Vector3 local = panelCollider.transform.InverseTransformPoint(worldPoint);
            float u = Mathf.InverseLerp(panelBounds.min.x, panelBounds.max.x, local.x);
            float v = Mathf.InverseLerp(panelBounds.min.y, panelBounds.max.y, local.y);
            return new Vector2(u, v);
        }

        // HitToUV without clamping to the board
        static Vector2 UnclampedUV(Vector3 worldPoint)
        {
            Vector3 local = panelCollider.transform.InverseTransformPoint(worldPoint);
            Vector3 size = panelBounds.size;
            return new Vector2(size.x > 0f ? (local.x - panelBounds.min.x) / size.x : 0f, size.y > 0f ? (local.y - panelBounds.min.y) / size.y : 0f);
        }

        // Whether a panel UV falls on the shown part of the window (PanelGrab.Content), with some slack
        static bool InContent(Vector2 uv, float margin)
        {
            Rect c = PanelGrab.Content;
            return uv.x >= c.xMin - margin && uv.x <= c.xMax + margin && uv.y >= c.yMin - margin && uv.y <= c.yMax + margin;
        }

        // Panel UV -> DFU layout pixels (top-left origin). The panel may show only part of the UI
        // texture (PanelGrab crops away the black bars beside DFU's native panel).
        static Vector2 ToCursor(Vector2 panelUV)
        {
            Rect crop = PanelGrab.Crop;
            float u = crop.x + panelUV.x * crop.width;
            float v = crop.y + panelUV.y * crop.height;
            return new Vector2(u * Screen.width, (1f - v) * Screen.height);
        }

        #region Transpiler shims
        // Replaces Input.GetAxis inside BaseScreenComponent.Update so the thumbstick drives the mouse wheel
        public static float GetAxisShim(string axisName)
        {
            float value = Input.GetAxis(axisName);
            if (axisName == "Mouse ScrollWheel")
            {
                Poll();
                if ((Active || Scrolling) && ScrollTick != 0)
                    return ScrollTick;
            }
            return value;
        }
        #endregion
    }
}
