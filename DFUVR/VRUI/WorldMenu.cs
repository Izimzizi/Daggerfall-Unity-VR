using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DaggerfallWorkshop.Game.InputManager;

namespace DFUVR
{
    // A world-space uGUI panel of buttons that the dominant hand's laser points at (trigger clicks)
    // or its fingertip pokes (either fingertip on menus with BothHands). Base of the wrist quick menu
    // (QuickMenu), the VR settings window (VRSettingsWindow) and the stone keyboard (StoneKeyboard).
    //
    // With 3D menus on (Panel3D.On) picture tiles are blocks (Block3D) standing out of the menu: a
    // fingertip pushes one down under it and it clicks when it bottoms out; a click with the laser
    // sinks it.
    //
    // Hit testing is a ray-vs-plane test against the button rects, not physics colliders,
    // so arrows, the stand-up check and the weapon never interact with it.
    public abstract class WorldMenu : MonoBehaviour
    {
        // Laser or fingertip is over an open menu this frame (the trigger then belongs to the menu, not the bow)
        public static bool Hovering { get { Poll(); return hoveredMenu != null; } }
        public static Vector3 HitPoint { get { Poll(); return hitPoint; } }
        // The menu's normal at HitPoint, toward the viewer (the laser's dot lies flat on it)
        public static Vector3 HitNormal { get { Poll(); return hoveredMenu != null ? -hoveredMenu.transform.forward : Vector3.zero; } }
        // True while the dominant fingertip, not the laser, is on a menu
        public static bool Poking { get { Poll(); return poking && hoveredMenu != null; } }
        public static bool AnyOpen
        {
            get
            {
                foreach (WorldMenu menu in all)
                    if (menu != null && menu.gameObject.activeSelf) return true;
                return false;
            }
        }

        protected static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.04f, 0.92f);
        protected static readonly Color ButtonColor = new Color(0.22f, 0.18f, 0.13f, 1f);
        protected static readonly Color HoverColor = new Color(0.55f, 0.42f, 0.2f, 1f);
        protected static readonly Color ActiveColor = new Color(0.25f, 0.4f, 0.22f, 1f);

        protected class Entry
        {
            public RectTransform rect;
            // Plain buttons: a coloured background. Picture tiles (AddTile): the picture, a yellow frame
            // while it's the active choice, and a dark shade while pressed in. Pointing at a tile doesn't
            // light it up: the laser's dot, or the poke ring, shows where it points.
            public Image background;
            public RawImage art;
            public Block3D block;
            // Clips the flat picture while it's shifted pressed in; off for 3D blocks, whose sides lie on
            // the clip edge and would flicker in and out
            public RectMask2D mask;
            public GameObject frame, pressedShade;
            public float pressedUntil;
            // 3D: how far the tile stands out (metres), and whether a fingertip is pushing it
            public float height;
            public bool touched;
            public string tooltip;
            public Action onClick;
            public Func<bool> isActive;
            public bool keepOpen;
            // Clicks again while held, like a keyboard key: after RepeatDelay, then every RepeatInterval
            public bool repeat;
        }

        protected static readonly Color DaggerfallYellow = new Color32(243, 239, 44, 255);
        // How long a clicked button shows pressed in; a button that closes the menu acts after it
        const float PressedSeconds = 0.15f;
        Entry pendingClick;
        float pendingAt;
        // Where the fingertip touches the menu while poking (the laser has its own dot, SPC)
        RectTransform pokeRing;
        const float PokeRingSize = 0.012f;
        static Sprite ringSprite;

        // 3D tiles, in metres (like Panel3D's keys)
        protected const float TileHeight = 0.006f;
        protected const float SmallTileHeight = 0.004f;
        const float SmallTileSize = 0.015f;
        const float TileMinHeight = 0.0012f;
        // Seconds for a laser press or release to travel
        const float TileSpeed = 0.05f;

        static readonly List<WorldMenu> all = new List<WorldMenu>();

        protected readonly List<Entry> entries = new List<Entry>();
        // How far in front of the menu's plane its surface is (metres): the laser's dot sits on it
        protected float SurfaceLift;
        // If above zero, how far 3D tiles stand out (metres) instead of the default, e.g. above a raised plate
        protected float MaxTileHeight;
        protected RectTransform panel;
        protected Font font;

        static int lastPollFrame = -1;
        static WorldMenu hoveredMenu;
        // The dominant hand's laser or fingertip is on this menu
        protected bool Hovered { get { return hoveredMenu == this; } }
        static Entry hovered;
        static Vector3 hitPoint;
        static bool pokeClicked;
        static bool poking;
        static float lastPokeDepth = float.MaxValue;
        // The off hand's fingertip, on menus that take both hands (BothHands)
        static WorldMenu offMenu;
        static Entry offEntry;
        static bool offClicked;
        static float lastOffDepth = float.MaxValue;
        // The main hand the depths above were last tracked for: switching hands (VRSettingsWindow's Main Hand)
        // swaps them, so each finger keeps its own depth and a finger already through a menu doesn't read as a new press
        static VRHand depthDominant = VRHand.Right;
        const float PokeReach = 0.06f;
        const float PokeBehind = 0.04f;
        const float LaserRange = 3f;

        // Canvas units: 1 unit = scale meters. Large units with a small scale keep text sharp.
        protected void BuildPanel(float scale, Vector2 pivot) { BuildPanel(scale, pivot, PanelColor); }

        // Metres per canvas unit, in the player's own metres: in the world it's times Var.worldScale, so the
        // menu scales with the VR rig like the hands (WorldMenuDriver.KeepRigSize). Every size and depth in
        // the menus (tile heights, plate, poke reach) is in these metres; world distances are divided by
        // Var.worldScale before they're compared with them.
        public float unitScale = 1f;

        protected void BuildPanel(float scale, Vector2 pivot, Color background)
        {
            all.Add(this);
            UICamera.AddUI(gameObject);
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            panel = (RectTransform)transform;
            panel.localScale = Vector3.one * scale;
            unitScale = scale;
            panel.pivot = pivot;
            gameObject.AddComponent<Image>().color = background;

            GameObject ring = new GameObject("PokeRing", typeof(RectTransform));
            ring.transform.SetParent(panel, false);
            Image ringImage = ring.AddComponent<Image>();
            ringImage.sprite = RingSprite();
            ringImage.raycastTarget = false;
            pokeRing = (RectTransform)ring.transform;
            pokeRing.anchorMin = pokeRing.anchorMax = new Vector2(0.5f, 0.5f);
            pokeRing.pivot = new Vector2(0.5f, 0.5f);
            ring.SetActive(false);
        }

        protected virtual void OnDestroy()
        {
            all.Remove(this);
        }

        protected Text AddText(RectTransform parent, string value, int size, FontStyle style)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        // A child container covering the whole panel, so Layout coordinates are panel coordinates
        protected RectTransform AddPage(string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(panel, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        // Positions a rect in panel units, origin at the panel's bottom-left
        protected static void Layout(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        protected Text AddButton(RectTransform parent, string label, Action onClick, Func<bool> isActive = null, bool keepOpen = false, int fontSize = 36)
        {
            GameObject go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = ButtonColor;
            Text text = AddText((RectTransform)go.transform, label, fontSize, FontStyle.Normal);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            entries.Add(new Entry { rect = (RectTransform)go.transform, background = image, onClick = onClick, isActive = isActive, keepOpen = keepOpen });
            return text;
        }

        // A button made of a picture (Daggerfall's own art); position it with Layout
        protected Entry AddTile(RectTransform parent, string name, Texture texture, Rect uv, Action onClick, string tooltip = null, Func<bool> isActive = null, bool keepOpen = false)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            // Clips the picture while it's pressed in
            RectMask2D mask = go.AddComponent<RectMask2D>();
            Block3D art = AddPicture<Block3D>(rect, texture, Color.white);
            art.uvRect = uv;
            Stretch(art.rectTransform);
            GameObject shade = AddFill(rect, new Color(0f, 0f, 0f, 0.45f));
            GameObject frame = AddFrame(rect, DaggerfallYellow, 3f);
            shade.SetActive(false);
            frame.SetActive(false);
            Entry entry = new Entry { rect = rect, art = art, block = art, mask = mask, frame = frame, pressedShade = shade, tooltip = tooltip, onClick = onClick, isActive = isActive, keepOpen = keepOpen };
            entries.Add(entry);
            return entry;
        }

        protected static RawImage AddRawImage(RectTransform parent, Texture texture, Color color)
        {
            return AddPicture<PixelImage>(parent, texture, color);
        }

        protected static T AddPicture<T>(RectTransform parent, Texture texture, Color color) where T : RawImage
        {
            GameObject go = new GameObject("Picture", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            T image = go.AddComponent<T>();
            image.texture = texture;
            // A missing picture shows as a plain grey stone colour
            image.color = texture != null ? color : new Color(0.25f, 0.24f, 0.23f, 1f);
            image.raycastTarget = false;
            return image;
        }

        protected static GameObject AddFill(RectTransform parent, Color color)
        {
            GameObject go = new GameObject("Fill", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            Stretch((RectTransform)go.transform);
            return go;
        }

        // A rectangle outline of the given thickness, just inside the parent's edges
        protected static GameObject AddFrame(RectTransform parent, Color color, float thickness)
        {
            GameObject go = new GameObject("Frame", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform root = (RectTransform)go.transform;
            Stretch(root);
            for (int i = 0; i < 4; i++)
            {
                GameObject side = new GameObject("Side", typeof(RectTransform));
                side.transform.SetParent(root, false);
                Image image = side.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                RectTransform r = (RectTransform)side.transform;
                // bottom, top, left, right
                r.anchorMin = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                r.anchorMax = new Vector2(i == 2 ? 0 : 1, i == 0 ? 0 : 1);
                r.pivot = new Vector2(i == 3 ? 1 : 0, i == 1 ? 1 : 0);
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = new Vector2(i >= 2 ? thickness : 0, i < 2 ? thickness : 0);
            }
            return go;
        }

        protected static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // The entry pointed at in this menu, or null
        protected Entry HoveredEntry
        {
            get { Poll(); return hoveredMenu == this ? hovered : null; }
        }

        // The dominant fingertip is on this menu, and its press started this frame (read before UpdateButtons,
        // which uses the press up)
        protected bool PokingHere { get { Poll(); return hoveredMenu == this && poking; } }
        protected bool PokePressStarted { get { Poll(); return hoveredMenu == this && poking && pokeClicked; } }

        // Where the laser and fingertip count as on the menu (panel-local point); the whole panel by default
        protected virtual bool HitArea(Vector2 local)
        {
            return panel.rect.Contains(local);
        }

        // Both fingertips press its buttons (the keyboard); otherwise only the dominant hand's
        protected virtual bool BothHands { get { return false; } }

        // A hand near it points (and pokes) without grip being held (the keyboard)
        protected virtual bool AutoPoint { get { return false; } }

        // How near: in front of the surface, and beyond its edge
        const float AutoPointReach = 0.1f, AutoPointMargin = 0.03f;

        // The fingertip is near a shown menu with AutoPoint, over it or just past its edge: the hand
        // points and pokes it without grip (HandSkeleton shows the pointing pose)
        public static bool AutoPointing(VRHand hand, Vector3 tip)
        {
            if (hand != VRControls.Dominant && hand != VRControls.OffHand) return false;
            foreach (WorldMenu menu in all)
            {
                if (menu == null || !menu.gameObject.activeSelf || !menu.AutoPoint) continue;
                if (hand != VRControls.Dominant && !menu.BothHands) continue;
                Vector3 front = -menu.transform.forward;
                float worldDepth = Vector3.Dot(tip - menu.transform.position, front);
                float depth = worldDepth / Var.worldScale;
                float held = hand == VRControls.Dominant ? lastPokeDepth : lastOffDepth;
                if (depth > AutoPointReach || depth < -Behind(held)) continue;
                Vector3 local = menu.panel.InverseTransformPoint(tip - front * worldDepth);
                float margin = AutoPointMargin / Mathf.Max(1e-6f, menu.unitScale);
                Rect r = menu.panel.rect;
                if (local.x >= r.xMin - margin && local.x <= r.xMax + margin && local.y >= r.yMin - margin && local.y <= r.yMax + margin)
                    return true;
            }
            return false;
        }

        // Shown menus as solid surfaces for the drawn hand (HandContact): the menu's plane (where a poke clicks),
        // its outward normal, and whether a point on it lies over the menu (margin in metres)
        public static IEnumerable<WorldMenu> Shown()
        {
            foreach (WorldMenu menu in all)
                if (menu != null && menu.gameObject.activeSelf)
                    yield return menu;
        }

        // The menu as solid boxes for the drawn hand (HandContact), exactly what's drawn: its panel's rect on the
        // menu's plane, its plate in front and its stone block behind
        public virtual void AddSolidBoxes(List<HandContact.SolidBox> boxes)
        {
            float highest = SurfaceLift > 0f ? Surface3D.Highest : Panel3D.On ? TileHeight : 0f;
            boxes.Add(SolidBoxOf(panel.rect, Panel3D.On ? Surface3D.SlabDepth : 0.002f, SurfaceLift, highest));
        }

        // It's carried on this hand, so the hand can't run into it (the quick menu, over the off hand's wrist)
        public virtual bool RidesOn(VRHand hand) { return false; }

        // A rect of the panel (panel units) as a solid box: depth behind the menu's plane, rim: how far its sides
        // reach in front of it, highest: the most anything on it stands out (the player's metres)
        protected HandContact.SolidBox SolidBoxOf(Rect r, float depth, float rim, float highest)
        {
            HandContact.SolidBox box = default(HandContact.SolidBox);
            Vector3 origin = transform.position, normal = -transform.forward;
            Vector3 c00 = panel.TransformPoint(new Vector3(r.xMin, r.yMin, 0f));
            Vector3 c10 = panel.TransformPoint(new Vector3(r.xMax, r.yMin, 0f));
            Vector3 c01 = panel.TransformPoint(new Vector3(r.xMin, r.yMax, 0f));
            c00 -= normal * Vector3.Dot(c00 - origin, normal);
            box.corner = c00;
            box.width = (c10 - c00).magnitude;
            box.height = (c01 - c00).magnitude;
            if (box.width < 1e-5f || box.height < 1e-5f) return box;
            box.right = (c10 - (c00 + normal * Vector3.Dot(c10 - c00, normal))).normalized;
            box.up = Vector3.Cross(normal, box.right).normalized;
            if (Vector3.Dot(box.up, c01 - c00) < 0f) box.up = -box.up;
            box.normal = normal;
            box.depth = depth * Var.worldScale;
            box.rim = rim * Var.worldScale;
            box.highest = Mathf.Max(rim, highest) * Var.worldScale;
            return box;
        }

        // The shown picture tiles' rects (panel units) and entries, worked out once a frame
        readonly List<Rect> tileRects = new List<Rect>();
        readonly List<Entry> tileEntries = new List<Entry>();
        int tilesFrame = -1;

        void FindTiles()
        {
            if (tilesFrame == Time.frameCount) return;
            tilesFrame = Time.frameCount;
            tileRects.Clear();
            tileEntries.Clear();
            foreach (Entry entry in entries)
            {
                if (entry.art == null || !entry.rect.gameObject.activeInHierarchy) continue;
                tileRects.Add(PanelRect(entry.rect, 0f));
                tileEntries.Add(entry);
            }
        }

        // How far in front of the menu's plane the surface a fingertip meets is at a point (world metres): the
        // plate, or the plane inside a button's well (the button sinks to it). 0 without the 3D plate. With keys a
        // button's tile counts too, as high as it stands now (Panel3D.SurfaceAt).
        public virtual float SurfaceAt(Vector3 worldPoint, bool keys = false)
        {
            if (!Panel3D.On || (SurfaceLift <= 0f && !keys)) return 0f;
            Vector3 local = panel.InverseTransformPoint(worldPoint);
            Vector2 at = new Vector2(local.x, local.y);
            if (keys)
            {
                FindTiles();
                for (int i = 0; i < tileRects.Count; i++)
                    if (tileRects[i].Contains(at)) return tileEntries[i].height * Var.worldScale;
            }
            foreach (Rect r in wells)
                if (r.Contains(at)) return 0f;
            return SurfaceLift * Var.worldScale;
        }

        // A pointing hand: grip held, or near a menu that points on its own
        static bool Pointing(VRHand hand, out Vector3 tip)
        {
            tip = Vector3.zero;
            if (PanelGrip.Holding(hand)) return false;   // carrying a menu
            if (!HandSkeleton.TryGetFingertip(hand, out tip)) return false;
            return VRControls.Grip(hand) || AutoPointing(hand, tip);
        }

        // A pointing hand's fingertip over this menu, as deep as its lowest point
        Vector3 TipOn(VRHand hand, Vector3 tip)
        {
            Vector3 point;
            return HandSkeleton.TryGetPokePoint(hand, -transform.forward, out point) ? point : tip;
        }

        // Daggerfall's yellow pixel font with a shadow, centred and shrunk to fit (maxWidth and maxHeight
        // in Daggerfall pixels, unit panel units per pixel, never larger than maxScale); Arial if the font
        // isn't there
        protected void AddLabel(RectTransform parent, string label, float maxWidth, float maxHeight, float unit, float maxScale = 1f)
        {
            Texture2D text = DFArt.Text(label);
            if (text == null)
            {
                Text fallback = AddText(parent, label, Mathf.RoundToInt(maxHeight * unit * 0.6f), FontStyle.Bold);
                fallback.color = DaggerfallYellow;
                Stretch(fallback.rectTransform);
                return;
            }
            float scale = Mathf.Min(maxScale, maxWidth / text.width, maxHeight / text.height);
            Vector2 size = new Vector2(text.width, text.height) * scale * unit;
            RawImage shadow = AddRawImage(parent, text, new Color(0f, 0f, 0f, 0.8f));
            RawImage face = AddRawImage(parent, text, DaggerfallYellow);
            foreach (RawImage image in new[] { shadow, face })
            {
                RectTransform r = image.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
                r.sizeDelta = size;
            }
            shadow.rectTransform.anchoredPosition = new Vector2(unit * scale, -unit * scale);
        }

        // Lays out entries[first..] in a grid below the header, top to bottom; returns the height they take
        protected float LayoutGrid(int first, int columns, float top, float width, float buttonHeight, float gap)
        {
            float buttonWidth = (width - (columns + 1) * gap) / columns;
            int count = entries.Count - first;
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, column = i % columns;
                float y = top - (row + 1) * buttonHeight - row * gap;
                Layout(entries[first + i].rect, gap + column * (buttonWidth + gap), y, buttonWidth, buttonHeight);
            }
            int rows = (count + columns - 1) / columns;
            return rows * buttonHeight + Mathf.Max(0, rows - 1) * gap;
        }

        // An action that only runs on a second press within a few seconds (the first one says so)
        static string armed;
        static float armedUntil;
        protected static Action Confirmed(string what, Action action)
        {
            return () =>
            {
                if (armed == what && Time.unscaledTime < armedUntil)
                {
                    armed = null;
                    action();
                    return;
                }
                armed = what;
                armedUntil = Time.unscaledTime + 3f;
                VRToast.Show("Press again to " + what, 2.5f);
            };
        }

        // Queued DFU actions are injected next frame by VRGameplayActionsPatch
        protected static void SendAction(Actions action)
        {
            Var.actionList.Add(action);
        }

        // Shown or hidden; hiding forgets the hover so a reopened menu doesn't click straight away
        protected void SetShown(bool shown)
        {
            if (gameObject.activeSelf != shown)
                gameObject.SetActive(shown);
            if (!shown)
                pendingClick = null;
            if (!shown && hoveredMenu == this)
            {
                hoveredMenu = null;
                hovered = null;
            }
            if (!shown && offMenu == this)
            {
                offMenu = null;
                offEntry = null;
            }
        }

        // Colours the buttons and runs the one that was clicked. Returns false when a click on a
        // button without keepOpen asks the menu to close.
        const float RepeatDelay = 0.4f, RepeatInterval = 0.08f;
        // The repeating button held by each hand, and when it next clicks
        Entry repeatEntry, offRepeatEntry;
        float repeatAt, offRepeatAt;

        protected bool UpdateButtons()
        {
            Poll();
            Entry current = hoveredMenu == this ? hovered : null;
            Entry offCurrent = offMenu == this ? offEntry : null;
            float now = Time.unscaledTime;
            // Held down on a button (trigger, or the fingertip through the surface) shows it pressed too
            bool holding = current != null && (poking ? lastPokeDepth <= 0f : MenuLaser.Held(VRControls.Dominant));
            bool solid = Panel3D.On;
            float metresPerUnit = Mathf.Max(1e-6f, unitScale);
            foreach (Entry entry in entries)
            {
                bool active = entry.isActive != null && entry.isActive();
                if (entry.background != null)
                    entry.background.color = entry == current ? HoverColor : active ? ActiveColor : ButtonColor;
                if (entry.art != null)
                {
                    bool pressed = now < entry.pressedUntil || (holding && entry == current) || entry == pendingClick ||
                        (entry == offCurrent && lastOffDepth <= 0f);
                    entry.frame.SetActive(active);
                    if (entry.mask != null && entry.mask.enabled == solid)
                        entry.mask.enabled = !solid;
                    // Flat: pressed in, the picture darkens, drops and shifts, like Daggerfall's buttons.
                    // 3D: the block goes down.
                    entry.pressedShade.SetActive(pressed && !solid);
                    Rect r = entry.rect.rect;
                    entry.art.rectTransform.anchoredPosition = pressed && !solid ? new Vector2(r.width * 0.03f, -r.height * 0.1f) : Vector2.zero;
                    if (entry.block != null)
                    {
                        if (solid) Raise(entry, TileRaise(entry, current, offCurrent, pressed, metresPerUnit, MaxTileHeight) / metresPerUnit);
                        else
                        {
                            // Flat: a picture laid exactly on the menu's face fights it for depth at an angle (the
                            // pictures' depth offset is only a couple of steps), so it lies FlatLift in front of it
                            Raise(entry, 0f);
                            float lift = -FlatLift / metresPerUnit;
                            SetZ(entry.block.rectTransform, lift);
                            SetZ(entry.frame.transform, lift);
                            SetZ(entry.pressedShade.transform, lift);
                        }
                    }
                }
            }

            UpdatePokeRing(holding, current != null && current.block != null ? current.block.Depth : 0f);

            // A repeating button goes on clicking while it's held (trigger, or the fingertip pushed in)
            if (repeatEntry != null && (repeatEntry != current || !holding || pendingClick != null)) repeatEntry = null;
            if (repeatEntry != null && now >= repeatAt)
            {
                repeatAt = now + RepeatInterval;
                repeatEntry.pressedUntil = now + PressedSeconds;
                VRControls.Haptic(VRControls.Dominant, 0.02f, 0.3f);
                Run(repeatEntry);
            }
            bool offHolding = offCurrent != null && lastOffDepth <= 0f;
            if (offRepeatEntry != null && (offRepeatEntry != offCurrent || !offHolding || pendingClick != null)) offRepeatEntry = null;
            if (offRepeatEntry != null && now >= offRepeatAt)
            {
                offRepeatAt = now + RepeatInterval;
                offRepeatEntry.pressedUntil = now + PressedSeconds;
                VRControls.Haptic(VRControls.OffHand, 0.02f, 0.3f);
                Run(offRepeatEntry);
            }

            // The off hand's fingertip types on its own (keyboard)
            if (pendingClick == null && offCurrent != null && offClicked)
            {
                VRControls.Haptic(VRControls.OffHand, 0.04f, 0.6f);
                offCurrent.pressedUntil = now + PressedSeconds;
                if (offCurrent.repeat) { offRepeatEntry = offCurrent; offRepeatAt = now + RepeatDelay; }
                offClicked = false;
                offEntry = null;
                Run(offCurrent);
                if (!offCurrent.keepOpen) return false;
            }

            // A button that closes the menu acts once its press has shown
            if (pendingClick != null && now >= pendingAt)
            {
                Entry clicked = pendingClick;
                pendingClick = null;
                Run(clicked);
                return false;
            }

            if (pendingClick == null && current != null && (MenuLaser.Down(VRControls.Dominant) || pokeClicked))
            {
                VRControls.Haptic(VRControls.Dominant, 0.04f, 0.6f);
                current.pressedUntil = now + PressedSeconds;
                if (current.repeat) { repeatEntry = current; repeatAt = now + RepeatDelay; }
                // A click is used once, even if the button opens another menu under the pointer
                pokeClicked = false;
                hovered = null;
                if (current.art != null && !current.keepOpen)
                {
                    pendingClick = current;
                    pendingAt = now + PressedSeconds;
                    return true;
                }
                Run(current);
                return current.keepOpen;
            }
            return true;
        }

        // How far a 3D tile stands out, in metres: a fingertip on it holds its top where the tip is
        // (so it clicks as it bottoms out); otherwise it sinks while pressed and rises again
        static float TileRaise(Entry entry, Entry current, Entry offCurrent, bool pressed, float metresPerUnit, float maxHeight)
        {
            Rect r = entry.rect.rect;
            float full = Mathf.Min(r.width, r.height) * metresPerUnit < SmallTileSize ? SmallTileHeight : TileHeight;
            if (maxHeight > 0f) full = maxHeight;
            if (entry.height <= 0f) entry.height = full;
            float tip = entry == current && poking ? lastPokeDepth : entry == offCurrent ? lastOffDepth : float.MaxValue;
            if (tip < full)
            {
                if (!entry.touched)
                {
                    entry.touched = true;
                    VRControls.Haptic(entry == offCurrent && entry != current ? VRControls.OffHand : VRControls.Dominant, 0.01f, 0.25f);
                }
                entry.height = Mathf.Clamp(tip, TileMinHeight, full);
            }
            else
            {
                entry.touched = false;
                float target = pressed ? TileMinHeight : full;
                entry.height = Mathf.MoveTowards(Mathf.Min(entry.height, full), target, (full - TileMinHeight) / TileSpeed * Time.unscaledDeltaTime);
            }
            return entry.height;
        }

        // Lifts a tile's picture (and its frame and shade) off the menu, its block's sides reaching back down
        static void Raise(Entry entry, float units)
        {
            entry.block.Depth = units;
            SetZ(entry.block.rectTransform, -units);
            SetZ(entry.frame.transform, -units);
            SetZ(entry.pressedShade.transform, -units);
        }

        // Without 3D menus, how far (metres) a tile's picture lies in front of the menu's face
        public const float FlatLift = 0.001f;

        readonly List<Rect> wells = new List<Rect>();
        readonly List<Rect> tightWells = new List<Rect>();
        readonly Vector3[] corners = new Vector3[4];

        // The 3D surface (Surface3D) on a stone block filling the panel: with 3D menus a raised plate
        // with a well round each shown picture tile, the tiles as high as Surface3D.ButtonHeight, solid
        // tiles' edges chamfered, and the laser's dot on the plate. Returns the plate's height in panel units.
        protected float UpdateSurface(StoneBlock block, float slabDepth, float flatDepth)
        {
            bool solid = Panel3D.On;
            float metresPerUnit = Mathf.Max(1e-6f, unitScale);
            wells.Clear();
            if (solid)
            {
                float margin = Surface3D.WellMargin / metresPerUnit;
                foreach (Entry entry in entries)
                {
                    if (entry.art == null || !entry.rect.gameObject.activeInHierarchy) continue;
                    wells.Add(PanelRect(entry.rect, margin));
                }
                // The tiles fill their wells; other wells (a scroll track) keep their chamfer
                tightWells.Clear();
                tightWells.AddRange(wells);
                AddWells(wells);
            }
            block.TightWells = tightWells;
            block.SetSurface(solid, slabDepth, flatDepth, metresPerUnit, wells);
            SurfaceLift = solid ? Surface3D.PlateHeight : 0f;
            MaxTileHeight = Surface3D.ButtonHeight;
            foreach (Entry entry in entries)
                if (entry.block != null && entry.block.SolidSides)
                    entry.block.Chamfer = solid ? Surface3D.ButtonChamfer / metresPerUnit : 0f;
            return solid ? Surface3D.PlateHeight / metresPerUnit : 0f;
        }

        // More wells in the plate (panel units), e.g. a scroll bar's sunken housing
        protected virtual void AddWells(List<Rect> wells) { }

        // A rect's place on the panel (panel units), grown by margin on each side
        protected Rect PanelRect(RectTransform rect, float margin)
        {
            rect.GetLocalCorners(corners);
            Vector3 a = panel.InverseTransformPoint(rect.TransformPoint(corners[0]));
            Vector3 b = panel.InverseTransformPoint(rect.TransformPoint(corners[2]));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) - margin, Mathf.Min(a.y, b.y) - margin,
                Mathf.Max(a.x, b.x) + margin, Mathf.Max(a.y, b.y) + margin);
        }

        protected static void SetZ(Transform t, float z)
        {
            Vector3 p = t.localPosition;
            if (p.z == z) return;
            p.z = z;
            t.localPosition = p;
        }

        // A small yellow ring where the fingertip is on this menu, smaller while pushed in; lifted onto
        // the top of the tile under it
        void UpdatePokeRing(bool pressed, float lift)
        {
            bool show = hoveredMenu == this && poking;
            if (pokeRing.gameObject.activeSelf != show)
                pokeRing.gameObject.SetActive(show);
            if (!show) return;
            pokeRing.SetAsLastSibling();
            Vector3 local = panel.InverseTransformPoint(hitPoint);
            pokeRing.anchoredPosition = new Vector2(local.x, local.y) - panel.rect.center;
            SetZ(pokeRing, -lift - 0.5f);
            float size = PokeRingSize / Mathf.Max(1e-6f, unitScale) * (pressed ? 0.7f : 1f);
            pokeRing.sizeDelta = new Vector2(size, size);
        }

        // A yellow ring with a dark rim, so it shows on light and dark art
        static Sprite RingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int Size = 64;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.ARGB32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[Size * Size];
            Color32 yellow = DaggerfallYellow;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float r = new Vector2(x + 0.5f - Size / 2f, y + 0.5f - Size / 2f).magnitude / (Size / 2f);
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (r <= 1f && r >= 0.5f)
                        c = r > 0.62f && r < 0.88f ? yellow : new Color32(0, 0, 0, 170);
                    pixels[y * Size + x] = c;
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            ringSprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
            return ringSprite;
        }

        void Run(Entry entry)
        {
            ButtonPressEffect.PlayClick();
            try { entry.onClick(); }
            catch (Exception e) { Plugin.LoggerInstance.LogError(GetType().Name + ": " + e); }
        }

        // Frame-guarded so SPC (laser end) and the bow see the same result as the menus
        static void Poll()
        {
            if (lastPollFrame == Time.frameCount) return;
            lastPollFrame = Time.frameCount;

            if (VRControls.Dominant != depthDominant)
            {
                depthDominant = VRControls.Dominant;
                float swap = lastPokeDepth;
                lastPokeDepth = lastOffDepth;
                lastOffDepth = swap;
            }

            WorldMenu previousMenu = hoveredMenu;
            Entry previous = hovered;
            hoveredMenu = null;
            hovered = null;
            pokeClicked = false;

            // Without the laser (MenuLaser) the scroll stick still scrolls what the hand points at
            bool laser = MenuLaser.Out(VRControls.Dominant);
            Transform pointer = PanelGrip.Holding(VRControls.Dominant) || !laser && !MenuLaser.Scrolls ? null : VRUIInput.AimOf(VRControls.Dominant);
            Vector3 tip = Vector3.zero;
            // Only a pointing hand (grip held) pokes
            bool haveTip = Pointing(VRControls.Dominant, out tip);

            // A fingertip near a menu wins over the laser; crossing its surface from the front clicks
            poking = false;
            if (haveTip)
            {
                foreach (WorldMenu menu in all)
                {
                    if (menu == null || !menu.gameObject.activeSelf) continue;
                    Vector3 front = -menu.transform.forward, at = menu.TipOn(VRControls.Dominant, tip);
                    float worldDepth = Vector3.Dot(at - menu.transform.position, front);
                    Vector3 point = at - front * worldDepth;
                    float depth = worldDepth / Var.worldScale;
                    if (depth > PokeReach || depth < -Behind(lastPokeDepth) || !menu.Contains(point)) continue;
                    pokeClicked = slide.Step(lastPokeDepth > 0f && depth <= 0f, depth, menu, point);
                    lastPokeDepth = depth;
                    poking = true;
                    MenuLaser.AtFinger(VRControls.Dominant);
                    Hit(menu, point);
                    break;
                }
            }
            if (!poking)
            {
                slide.Reset();
                lastPokeDepth = float.MaxValue;
                if (pointer != null)
                {
                    Vector3 point;
                    WorldMenu menu = Along(pointer, out point);
                    if (menu != null)
                        Hit(menu, point);
                }
            }

            if (hovered != null && (poking || laser) && (hovered != previous || hoveredMenu != previousMenu))
                VRControls.Haptic(VRControls.Dominant, 0.015f, 0.25f);

            PollOffHand();
        }

        // The nearest open menu a laser meets, and what's under that point on it
        static WorldMenu Along(Transform pointer, out Vector3 at)
        {
            at = Vector3.zero;
            Ray ray = new Ray(pointer.position, pointer.forward);
            float nearest = LaserRange;
            WorldMenu found = null;
            foreach (WorldMenu menu in all)
            {
                if (menu == null || !menu.gameObject.activeSelf) continue;
                // Where the laser meets the surface that's seen (the 3D plate, SurfaceLift toward the viewer),
                // and what's under that point on the menu: the dot and the button pressed are one place
                Vector3 lift = -menu.transform.forward * menu.SurfaceLift * Var.worldScale;
                Plane plane = new Plane(menu.transform.forward, menu.transform.position + lift);
                float distance;
                if (!plane.Raycast(ray, out distance) || distance > nearest) continue;
                Vector3 point = ray.GetPoint(distance) - lift;
                if (!menu.Contains(point)) continue;
                nearest = distance;
                found = menu;
                at = point;
            }
            return found;
        }

        // A laser along this would be on an open menu (MenuLaser)
        internal static bool LaserMeets(Transform pointer)
        {
            Vector3 point;
            return Along(pointer, out point) != null;
        }

        // The off hand's fingertip on a menu that takes both hands; it clicks as it crosses the surface
        static void PollOffHand()
        {
            offMenu = null;
            offEntry = null;
            offClicked = false;
            VRHand off = VRControls.OffHand;
            Vector3 tip;
            if (Pointing(off, out tip))
            {
                foreach (WorldMenu menu in all)
                {
                    if (menu == null || !menu.gameObject.activeSelf || !menu.BothHands) continue;
                    Vector3 front = -menu.transform.forward, at = menu.TipOn(off, tip);
                    float worldDepth = Vector3.Dot(at - menu.transform.position, front);
                    Vector3 point = at - front * worldDepth;
                    float depth = worldDepth / Var.worldScale;
                    if (depth > PokeReach || depth < -Behind(lastOffDepth) || !menu.Contains(point)) continue;
                    offClicked = offSlide.Step(lastOffDepth > 0f && depth <= 0f, depth, menu, point);
                    lastOffDepth = depth;
                    MenuLaser.AtFinger(off);
                    offMenu = menu;
                    offEntry = menu.EntryAt(point);
                    return;
                }
            }
            offSlide.Reset();
            lastOffDepth = float.MaxValue;
        }

        // A fingertip pressed in and slid sideways rises over the plate (the drawn finger stops on it,
        // HandContact) and drops into the next button's well: that's a press of that button too, wherever
        // the press started (not while the menu drags something with it, SlideBlocked)
        class PokeSlide
        {
            bool lifted;
            Entry pressed;
            WorldMenu pressedMenu;
            // A slide goes on while the finger stays this near the surface (a key's top and a little more)
            const float SlideMargin = 0.008f;

            public bool Step(bool crossed, float depth, WorldMenu menu, Vector3 point)
            {
                Entry entry = menu.EntryAt(point);
                if (depth > Surface3D.ButtonHeight + SlideMargin) { Reset(); return false; }
                if (crossed)
                {
                    pressed = entry;
                    pressedMenu = menu;
                    lifted = false;
                    return true;
                }
                if (pressedMenu == null) pressedMenu = menu;
                // A press that opened or switched menus doesn't press what's under it there
                if (menu != pressedMenu || !pressedMenu.gameObject.activeSelf) return false;
                // ... or that rebuilt its page (the keyboard's numpad) or turned to another one (the settings window's
                // topics, whose buttons are all there and only hidden)
                if (pressed != null && (!menu.entries.Contains(pressed) || !pressed.rect.gameObject.activeInHierarchy)) return false;
                // Whatever the finger pushes all the way down is pressed, wherever it came from
                bool raisedHere = menu.SurfaceAt(point) > 0f;
                if (raisedHere || entry != pressed) lifted = true;
                if (!lifted || entry == null || raisedHere || depth > 0f) return false;
                // A drag that reaches a button ends there
                if (menu.SlideBlocked) menu.EndSlide();
                lifted = false;
                pressed = entry;
                return true;
            }

            public void Reset() { pressed = null; pressedMenu = null; lifted = false; }
        }
        static readonly PokeSlide slide = new PokeSlide(), offSlide = new PokeSlide();

        // How far behind a menu a fingertip still pokes it: a held press (last depth through the surface) lasts
        // as long as the drawn finger is held at the menu (HandContact), however far the real finger goes
        static float Behind(float lastDepth)
        {
            return lastDepth <= 0f ? HandContact.PanelMaxBehind : PokeBehind;
        }

        // While true the menu is dragging something with the finger (the settings window's page or thumb): a
        // finger that slides onto a button ends it (EndSlide) and presses the button
        protected virtual bool SlideBlocked { get { return false; } }
        protected virtual void EndSlide() { }

        bool Contains(Vector3 world)
        {
            return HitArea(panel.InverseTransformPoint(world));
        }

        static void Hit(WorldMenu menu, Vector3 point)
        {
            hoveredMenu = menu;
            hitPoint = point - menu.transform.forward * menu.SurfaceLift * Var.worldScale;
            hovered = menu.EntryAt(point);
        }

        Entry EntryAt(Vector3 point)
        {
            foreach (Entry entry in entries)
                if (entry.rect.gameObject.activeInHierarchy && entry.rect.rect.Contains(entry.rect.InverseTransformPoint(point)))
                    return entry;
            return null;
        }
    }

    // Opens and closes the quick menu and the VR settings window, shows the keyboard, and keeps ticking them while
    // their own GameObjects are inactive (closed)
    public class WorldMenuDriver : MonoBehaviour
    {
        // The menu's own canvas scale (unitScale) times the rig's (Var.worldScale), whatever it's parented to
        static void KeepRigSize(WorldMenu menu)
        {
            Transform t = menu.transform;
            float s = menu.unitScale * Var.worldScale;
            Vector3 parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
            Vector3 wanted = new Vector3(s / Mathf.Max(1e-4f, parent.x), s / Mathf.Max(1e-4f, parent.y), s / Mathf.Max(1e-4f, parent.z));
            if ((t.localScale - wanted).sqrMagnitude > 1e-8f)
                t.localScale = wanted;
        }

        public static void Ensure()
        {
            if (FindObjectOfType<WorldMenuDriver>() != null) return;
            QuickMenu.Create();
            VRSettingsWindow.Create();
            StoneKeyboard.Create();
            GameObject go = new GameObject("WorldMenuDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<WorldMenuDriver>();
        }

        void Update()
        {
            QuickMenu quick = QuickMenu.Instance;
            VRSettingsWindow settings = VRSettingsWindow.Instance;
            StoneKeyboard keyboard = StoneKeyboard.Instance;
            if (quick == null || settings == null || keyboard == null || Var.leftHand == null || Var.rightHand == null || Var.VRCamera == null)
                return;
            // The menus scale with the VR rig (Var.worldScale), like the hands, so they look the same size at
            // any world scale
            KeepRigSize(quick);
            KeepRigSize(settings);
            KeepRigSize(keyboard);

            bool windowOpen = VRUIInput.IsUIOpen();
            bool settingsChord = VRControls.Down(VRAction.VRSettings);
            // A click of both chord buttons (both thumbsticks) recentres
            if (VRControls.Down(VRAction.Recenter))
                Recenter.Apply("stick click");
            bool quickMenu = VRControls.Down(VRAction.QuickMenu);

            if (WeaponFit.Adjusting)
            {
                // B (Inventory) throws the changes away; Quick Menu or the settings chord keeps them.
                // Either way, back to the settings window it was started from.
                if (VRControls.Down(VRAction.Inventory))
                {
                    WeaponFit.CancelAdjust();
                    settings.Open();
                }
                else if (quickMenu || settingsChord)
                {
                    WeaponFit.StopAdjust();
                    settings.Open();
                }
            }
            else if (SheathPlacer.Active)
            {
                // Same as the weapon fit: B puts it back, Quick Menu or the settings hold keeps it
                if (VRControls.Down(VRAction.Inventory))
                {
                    SheathPlacer.Cancel();
                    settings.Open();
                }
                else if (quickMenu || settingsChord)
                {
                    SheathPlacer.Stop();
                    settings.Open();
                }
            }
            else if (windowOpen && settingsChord && !Var.fStartMenu)
            {
                // With a game window open the settings window opens beside it
                quick.Close();
                settings.Toggle();
            }
            else if (!windowOpen)
            {
                if (settingsChord)
                {
                    quick.Close();
                    settings.Toggle();
                }
                else if (quickMenu)
                {
                    // Quick Menu closes the settings window rather than opening a second menu
                    if (settings.IsOpen) settings.Close();
                    else quick.Toggle();
                }
            }

            quick.Tick(windowOpen);
            settings.Tick(windowOpen);
            keyboard.Tick(windowOpen);
        }
    }
}
