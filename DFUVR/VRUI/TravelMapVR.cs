using System.Collections.Generic;
using System.Reflection;
using DaggerfallConnect;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Utility;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Makes Daggerfall's travel map usable with a laser or a fingertip, keeping its look.
    //
    // DFU marks each location with one pixel of a 320x160 map and only takes the location under the exact
    // cursor pixel (UpdateMouseOverLocation), which a laser's shake or a fingertip can't hold. Here:
    // - Hover takes the nearest shown location within a reach (millimetres on the panel, wider for a fingertip),
    //   and keeps it until another is clearly nearer. The laser dot and the hand never move; a yellow frame and
    //   a name tag show what is selected, and the controller ticks when the selection changes.
    // - A fingertip tap between two locations about as near zooms in on that spot instead of guessing.
    // - Zoom: Menu Info (DFU's right click) steps through 2x, 4x and 8x at the pointer and back to the whole map;
    //   two fingertips pressed on the map (or two hands gripping while their lasers point at it) pinch to zoom.
    //   A fingertip dragged on the zoomed map pans it, and so does the thumbstick.
    // - Optionally (off by default) the dots are drawn larger, with a black outline, while the whole region shows (DotSize).
    //
    // Map coordinates here are the unzoomed region map's pixels (0..320, 0..160, top-left origin), as floats;
    // view coordinates are the map area on screen in Daggerfall's native pixels (the same range, but zoomed).
    public static class TravelMapVR
    {
        // How the travel map's dots are drawn while the whole region shows: 1 = Daggerfall's single pixels,
        // 2 or 3 = squares that many native pixels wide, outlined (Settings.txt line 14). They touch where places are
        // close together, so Daggerfall's pixels are the default
        public static int DotSize = 1;
        public const int MaxDotSize = 3;

        // Zoom levels: 1 (whole region), 2, 4, 8
        const int MaxLevel = 8;
        // Reach of a hover, in the player's millimetres on the panel
        const float LaserReach = 0.006f;
        const float PokeReach = 0.010f;
        // The current selection is kept while it is no further than this share of the reach behind the nearest
        const float Stickiness = 0.35f;
        // A fingertip tap zooms in rather than choosing only when another place is about as near as the chosen one:
        // within this share of the reach of its distance
        const float TieShare = 0.25f;
        // Thumbstick panning speed: view widths per second at full deflection
        const float PanSpeed = 0.75f;
        const float StickDeadzone = 0.2f;
        // A fingertip counts as pressed on the map at the face, and lets go this far back out (metres)
        const float ContactRelease = 0.008f;

        const int MapWidth = 320, MapHeight = 160, MapTop = 12;

        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, bool> zoomRef = Ref<bool>("zoom");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, int> zoomFactorRef = Ref<int>("zoomfactor");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Vector2> zoomPositionRef = Ref<Vector2>("zoomPosition");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Vector2> zoomOffsetRef = Ref<Vector2>("zoomOffset");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, int> selectedRegionRef = Ref<int>("selectedRegion");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, int> mouseOverRegionRef = Ref<int>("mouseOverRegion");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, bool> locationSelectedRef = Ref<bool>("locationSelected");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, ContentReader.MapSummary> locationSummaryRef = Ref<ContentReader.MapSummary>("locationSummary");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, string[]> mapNamesRef = Ref<string[]>("selectedRegionMapNames");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, int> mapIndexRef = Ref<int>("mapIndex");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Dictionary<string, Vector2>> offsetLookupRef = Ref<Dictionary<string, Vector2>>("offsetLookup");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, DFRegion> currentRegionRef = Ref<DFRegion>("currentDFRegion");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Panel> mapPanelRef = Ref<Panel>("regionTextureOverlayPanel");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Panel> dotsPanelRef = Ref<Panel>("regionLocationDotsOverlayPanel");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Panel> identifyPanelRef = Ref<Panel>("identifyOverlayPanel");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Panel[]> outlinePanelsRef = Ref<Panel[]>("regionLocationDotsOutlinesOverlayPanel");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Texture2D> dotsTextureRef = Ref<Texture2D>("locationDotsTexture");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Texture2D> outlineTextureRef = Ref<Texture2D>("locationDotsOutlineTexture");
        static readonly AccessTools.FieldRef<DaggerfallTravelMapWindow, Color32[]> dotsBufferRef = Ref<Color32[]>("locationDotsPixelBuffer");
        static readonly FieldInfo betonyField = AccessTools.Field(typeof(DaggerfallTravelMapWindow), "betonyIndex");
        static readonly MethodInfo colorIndexMethod = AccessTools.Method(typeof(DaggerfallTravelMapWindow), "GetPixelColorIndex");
        static readonly MethodInfo discoveredMethod = AccessTools.Method(typeof(DaggerfallTravelMapWindow), "checkLocationDiscovered");
        static readonly MethodInfo mapScaleMethod = AccessTools.Method(typeof(DaggerfallTravelMapWindow), "GetRegionMapScale");
        static readonly MethodInfo locationNameMethod = AccessTools.Method(typeof(DaggerfallTravelMapWindow), "GetLocationNameInCurrentRegion");
        static readonly MethodInfo zoomMethod = AccessTools.Method(typeof(DaggerfallTravelMapWindow), "ZoomMapTextures");
        static readonly PropertyInfo findingProperty = AccessTools.Property(typeof(DaggerfallTravelMapWindow), "FindingLocation");

        static bool ready = true;
        static bool warned;

        static AccessTools.FieldRef<DaggerfallTravelMapWindow, T> Ref<T>(string name)
        {
            if (AccessTools.Field(typeof(DaggerfallTravelMapWindow), name) == null)
            {
                Debug.LogWarning("TravelMapVR: DaggerfallTravelMapWindow." + name + " not found; VR travel map off");
                ready = false;
                return null;
            }
            return AccessTools.FieldRefAccess<DaggerfallTravelMapWindow, T>(name);
        }

        static bool Ready
        {
            get
            {
                bool ok = ready && betonyField != null && colorIndexMethod != null && discoveredMethod != null && mapScaleMethod != null &&
                    locationNameMethod != null && zoomMethod != null && findingProperty != null;
                if (!ok && !warned)
                {
                    warned = true;
                    Debug.LogWarning("TravelMapVR: a DaggerfallTravelMapWindow member is missing; VR travel map off");
                }
                return ok;
            }
        }

        // Hover state: the selected location (by map pixel ID) and the map pixel it was found at
        static int selectedId = -1;
        static Vector2 selectedPixel;
        // Another place in reach is about as near as the selected one (a fingertip tap zooms in instead)
        static bool tied;
        static readonly Dictionary<int, float> nearest = new Dictionary<int, float>();
        static int hoverFrame = -1;

        // Zoom and pan state
        static int prevLevel = 1;
        static Vector2 clickAnchor, clickView;
        static Vector2 center;
        static bool panning;
        static Vector2 panAnchor;
        static bool pinching;
        static bool pinchByFinger;
        static int pinchStartLevel;
        static float pinchStartDistance;
        static Vector2 pinchAnchor;
        static readonly bool[] fingerContact = new bool[2];
        static readonly bool[] gripContact = new bool[2];

        static bool RegionSelected(DaggerfallTravelMapWindow w) { return selectedRegionRef(w) != -1; }
        static bool Finding(DaggerfallTravelMapWindow w) { return (bool)findingProperty.GetValue(w, null); }

        static int Level(DaggerfallTravelMapWindow w)
        {
            return zoomRef(w) ? Mathf.Max(1, zoomFactorRef(w)) : 1;
        }

        #region Coordinates
        static Panel Native(DaggerfallTravelMapWindow w) { return w.NativePanel; }

        // DFU layout pixels (top-left origin) -> view
        static Vector2 LayoutToView(DaggerfallTravelMapWindow w, Vector2 layout)
        {
            Panel native = Native(w);
            Vector2 scale = native.LocalScale;
            Vector2 n = new Vector2((layout.x - native.Rectangle.x) / scale.x, (layout.y - native.Rectangle.y) / scale.y);
            return new Vector2(n.x, n.y - MapTop);
        }

        static Vector2 ViewToLayout(DaggerfallTravelMapWindow w, Vector2 view)
        {
            Panel native = Native(w);
            Vector2 scale = native.LocalScale;
            return new Vector2(native.Rectangle.x + view.x * scale.x, native.Rectangle.y + (view.y + MapTop) * scale.y);
        }

        // As DFU crops the zoomed map (ZoomMapTextures): zoomOffset is the crop's corner, its Y from the bottom
        static Vector2 ViewToMap(DaggerfallTravelMapWindow w, Vector2 view)
        {
            int level = Level(w);
            if (level <= 1) return view;
            Vector2 offset = zoomOffsetRef(w);
            return new Vector2(offset.x + view.x / level, MapHeight - offset.y - (MapHeight - view.y) / level);
        }

        static Vector2 MapToView(DaggerfallTravelMapWindow w, Vector2 map)
        {
            int level = Level(w);
            if (level <= 1) return map;
            Vector2 offset = zoomOffsetRef(w);
            return new Vector2((map.x - offset.x) * level, MapHeight - (MapHeight - offset.y - map.y) * level);
        }

        static bool InView(Vector2 view)
        {
            return view.x >= 0f && view.x <= MapWidth && view.y >= 0f && view.y <= MapHeight;
        }

        // The shown region map's place on the world map, for MapPixelToWorld
        struct MapFrame
        {
            public Vector2 origin;
            public float scale;
            public int region;
            public bool betony;
        }

        static MapFrame GetFrame(DaggerfallTravelMapWindow w)
        {
            MapFrame f;
            f.origin = offsetLookupRef(w)[mapNamesRef(w)[mapIndexRef(w)]];
            f.region = selectedRegionRef(w);
            f.scale = (float)mapScaleMethod.Invoke(w, new object[] { f.region });
            f.betony = f.region == (int)betonyField.GetValue(null);
            return f;
        }

        // The world map pixel DFU's UpdateMouseOverLocation would look up for this region map pixel
        static void MapPixelToWorld(MapFrame f, int px, int py, out int x, out int y)
        {
            int region = f.region;
            x = (int)((f.origin.x + px) / f.scale);
            y = (int)((f.origin.y + py) / f.scale);
            if (f.betony)
            {
                x += 60;
                y += 212;
            }
            if (region == 61)
            {
                // Cybiades, as DFU corrects it
                x = 440 + (x - 440) / 4;
                y = 340 + (y - 340) / 4;
            }
        }

        // Native pixels per metre of the player's on the panel, for turning reaches into map pixels
        static float NativePerMetre(DaggerfallTravelMapWindow w)
        {
            float metresPerLayout = VRUIInput.MetresPerLayoutPixel;
            if (metresPerLayout <= 0f) return 300f / 1.2f;
            return 1f / (metresPerLayout * Native(w).LocalScale.x);
        }
        #endregion

        #region Hover
        // Replaces DFU's UpdateMouseOverLocation: picks the nearest shown location within reach of the cursor
        // and sets DFU's own fields, so its label, click and travel popup work as before
        internal static bool UpdateHover(DaggerfallTravelMapWindow w)
        {
            if (!Ready) return false;
            if (hoverFrame == Time.frameCount) return true;
            hoverFrame = Time.frameCount;

            int region = selectedRegionRef(w);
            if (region == -1 || Finding(w)) return true;

            locationSelectedRef(w) = false;
            mouseOverRegionRef(w) = region;
            tied = false;
            int previous = selectedId;
            selectedId = -1;

            Panel mapPanel = mapPanelRef(w);
            Vector2 view = mapPanel.ScaledMousePosition;
            if (!InView(view) || pinching || panning)
                return true;

            int level = Level(w);
            float reachMetres = VRUIInput.PokeActive ? PokeReach : LaserReach;
            float reach = Mathf.Clamp(reachMetres * NativePerMetre(w) / level, 0.75f, 16f);
            Vector2 cursor = ViewToMap(w, view);

            ContentReader contentReader = DaggerfallUnity.Instance.ContentReader;
            MapFrame frame = GetFrame(w);
            DFRegion current = currentRegionRef(w);
            float bestDistance = float.MaxValue, previousDistance = float.MaxValue;
            int bestId = -1;
            Vector2 bestPixel = Vector2.zero, previousPixel = Vector2.zero;
            ContentReader.MapSummary bestSummary = default(ContentReader.MapSummary), previousSummary = default(ContentReader.MapSummary);
            nearest.Clear();
            float search = reach * (1f + Stickiness);
            int x0 = Mathf.FloorToInt(cursor.x - search), x1 = Mathf.FloorToInt(cursor.x + search);
            int y0 = Mathf.FloorToInt(cursor.y - search), y1 = Mathf.FloorToInt(cursor.y + search);
            for (int py = Mathf.Max(0, y0); py <= Mathf.Min(MapHeight - 1, y1); py++)
            {
                for (int px = Mathf.Max(0, x0); px <= Mathf.Min(MapWidth - 1, x1); px++)
                {
                    Vector2 pixel = new Vector2(px + 0.5f, py + 0.5f);
                    float distance = (pixel - cursor).magnitude;
                    if (distance > search) continue;
                    int x, y;
                    MapPixelToWorld(frame, px, py, out x, out y);
                    if (contentReader.MapFileReader.GetPoliticIndex(x, y) - 128 != region) continue;
                    ContentReader.MapSummary summary;
                    if (!contentReader.HasLocation(x, y, out summary)) continue;
                    if (summary.MapIndex < 0 || current.MapNames == null || summary.MapIndex >= current.MapNames.Length) continue;
                    if ((int)colorIndexMethod.Invoke(w, new object[] { summary.LocationType }) == -1) continue;
                    if (!(bool)discoveredMethod.Invoke(w, new object[] { summary })) continue;

                    float known;
                    if (distance <= reach && (!nearest.TryGetValue(summary.ID, out known) || distance < known))
                        nearest[summary.ID] = distance;
                    if (distance <= reach && distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestId = summary.ID;
                        bestPixel = pixel;
                        bestSummary = summary;
                    }
                    if (summary.ID == previous && distance < previousDistance)
                    {
                        previousDistance = distance;
                        previousPixel = pixel;
                        previousSummary = summary;
                    }
                }
            }

            // Keep the current selection unless another is clearly nearer
            float chosenDistance = bestDistance;
            if (previous != -1 && previousDistance <= search && previousDistance <= bestDistance + reach * Stickiness)
            {
                chosenDistance = previousDistance;
                bestId = previous;
                bestPixel = previousPixel;
                bestSummary = previousSummary;
            }

            if (bestId == -1)
            {
                // Nothing near: over a neighbouring region, a click switches to it (as in DFU)
                int x, y;
                MapPixelToWorld(frame, Mathf.Clamp((int)cursor.x, 0, MapWidth - 1), Mathf.Clamp((int)cursor.y, 0, MapHeight - 1), out x, out y);
                int sample = contentReader.MapFileReader.GetPoliticIndex(x, y) - 128;
                if (sample != region && sample >= 0 && sample < contentReader.MapFileReader.RegionCount)
                    mouseOverRegionRef(w) = sample;
                return true;
            }

            foreach (KeyValuePair<int, float> other in nearest)
                if (other.Key != bestId && other.Value - chosenDistance < reach * TieShare)
                    tied = true;

            selectedId = bestId;
            selectedPixel = bestPixel;
            locationSummaryRef(w) = bestSummary;
            locationSelectedRef(w) = true;
            if (bestId != previous)
                Tick(PickTickSeconds, PickTickStrength);
            return true;
        }

        static VRHand PointingHand { get { return VRUIInput.PokeActive ? VRUIInput.PokeHand : VRUIInput.ActiveHand; } }

        // Haptics: a faint tick when the pick changes, a little more for a zoom step, and never closer together than
        // TickGap, so sweeping over a crowd of dots is a light patter rather than a buzz
        const float PickTickSeconds = 0.004f, PickTickStrength = 0.08f;
        const float ZoomTickSeconds = 0.008f, ZoomTickStrength = 0.15f;
        const float TickGap = 0.12f;
        static float lastTick = -10f;

        static void Tick(float seconds, float strength)
        {
            float now = Time.unscaledTime;
            if (now - lastTick < TickGap) return;
            lastTick = now;
            VRControls.Haptic(PointingHand, seconds, strength);
        }
        #endregion

        #region Zoom and pan
        // Shows the map at this level with the map point anchor under the view point
        static void SetView(DaggerfallTravelMapWindow w, int level, Vector2 anchor, Vector2 view)
        {
            Vector2 c = new Vector2(anchor.x - view.x / level + MapWidth / 2f / level, anchor.y - view.y / level + MapHeight / 2f / level);
            SetCenter(w, level, c);
        }

        static void SetCenter(DaggerfallTravelMapWindow w, int level, Vector2 c)
        {
            int before = Level(w);
            if (level <= 1)
            {
                zoomRef(w) = false;
                zoomFactorRef(w) = 2;
                center = new Vector2(MapWidth / 2f, MapHeight / 2f);
            }
            else
            {
                float halfW = MapWidth / 2f / level, halfH = MapHeight / 2f / level;
                c.x = Mathf.Clamp(c.x, halfW, MapWidth - halfW);
                c.y = Mathf.Clamp(c.y, halfH, MapHeight - halfH);
                center = c;
                zoomRef(w) = true;
                zoomFactorRef(w) = level;
                zoomPositionRef(w) = new Vector2(c.x, c.y + MapTop);
            }
            zoomMethod.Invoke(w, null);
            if (before != Level(w))
                Tick(ZoomTickSeconds, ZoomTickStrength);
        }

        // The view's centre from DFU's crop, unless the remembered (unrounded) one still matches it
        static Vector2 CurrentCenter(DaggerfallTravelMapWindow w)
        {
            int level = Level(w);
            if (level <= 1) return new Vector2(MapWidth / 2f, MapHeight / 2f);
            Vector2 offset = zoomOffsetRef(w);
            Vector2 fromCrop = new Vector2(offset.x + MapWidth / 2f / level, MapHeight - offset.y - MapHeight / 2f / level);
            return (center - fromCrop).sqrMagnitude <= 2.1f ? center : fromCrop;
        }

        static int StepLevel(int level, float log2Scale)
        {
            float current = Mathf.Log(level, 2f);
            if (Mathf.Abs(log2Scale - current) < 0.6f) return level;
            return Mathf.Clamp(1 << Mathf.Clamp(Mathf.RoundToInt(log2Scale), 0, 3), 1, MaxLevel);
        }

        // Runs before DFU's Update: thumbstick panning, fingertip drags and pinches, then the hover
        internal static void BeforeUpdate(DaggerfallTravelMapWindow w)
        {
            if (!Ready) return;
            prevLevel = Level(w);
            if (!RegionSelected(w))
            {
                panning = pinching = false;
                return;
            }

            // For Menu Info's zoom step after DFU toggles its zoom (AfterUpdate)
            clickView = mapPanelRef(w).ScaledMousePosition;
            clickAnchor = ViewToMap(w, clickView);

            UpdateGestures(w);

            // Thumbstick pans a zoomed map while pointing at the panel
            if (!pinching && !panning && Level(w) > 1 && VRUIInput.Active)
            {
                Vector2 stick = VRControls.MenuScroll;
                if (stick.magnitude > StickDeadzone)
                {
                    int level = Level(w);
                    float speed = PanSpeed * MapWidth / level * Time.unscaledDeltaTime;
                    Vector2 c = CurrentCenter(w) + new Vector2(stick.x, -stick.y) * speed;
                    SetCenter(w, level, c);
                }
            }

            UpdateHover(w);
        }

        // Runs after DFU's Update: DFU toggles its 2x zoom on a right click (Menu Info); turn that into a step
        internal static void AfterUpdate(DaggerfallTravelMapWindow w)
        {
            if (!Ready || !RegionSelected(w)) return;
            if (VRUIInput.Button1Up && Level(w) != prevLevel)
            {
                int next = prevLevel * 2;
                if (next > MaxLevel) next = 1;
                // DFU's toggle moved the crop: put the pre-click view back before stepping from it
                SetView(w, next, clickAnchor, clickView);
                hoverFrame = -1;
                UpdateHover(w);
            }
        }

        // A fingertip that's pressed into the map, or a gripping hand whose laser points at it (not near enough
        // to poke), as a view position
        static bool Contact(DaggerfallTravelMapWindow w, VRHand hand, out Vector2 view, out bool finger)
        {
            int h = (int)hand;
            view = Vector2.zero;
            finger = false;
            Vector2 cursor;
            float depth;
            if (VRUIInput.TryFingertip(hand, out cursor, out depth))
            {
                gripContact[h] = false;
                fingerContact[h] = fingerContact[h] ? depth <= ContactRelease : depth <= 0f;
                view = LayoutToView(w, cursor);
                if (fingerContact[h] && !InView(view)) fingerContact[h] = false;
                finger = true;
                return fingerContact[h];
            }
            fingerContact[h] = false;
            if (!VRControls.Grip(hand) || !VRUIInput.TryLaser(hand, out cursor))
            {
                gripContact[h] = false;
                return false;
            }
            view = LayoutToView(w, cursor);
            // A grip only takes hold when it closes while the laser is on the map
            if (!gripContact[h])
                gripContact[h] = VRControls.GripDown(hand) && InView(view);
            return gripContact[h];
        }

        static void UpdateGestures(DaggerfallTravelMapWindow w)
        {
            Vector2 left, right;
            bool leftFinger, rightFinger;
            bool l = Contact(w, VRHand.Left, out left, out leftFinger);
            bool r = Contact(w, VRHand.Right, out right, out rightFinger);

            // Pinch: both hands the same way (two fingertips, or two grips)
            if (l && r && leftFinger == rightFinger)
            {
                panning = false;
                float distance = (left - right).magnitude;
                Vector2 middle = (left + right) / 2f;
                if (!pinching)
                {
                    pinching = true;
                    pinchByFinger = leftFinger;
                    pinchStartLevel = Level(w);
                    pinchStartDistance = Mathf.Max(distance, 1f);
                    pinchAnchor = ViewToMap(w, middle);
                }
                // The first fingertip's press mustn't click when it lifts
                if (pinchByFinger) VRUIInput.CancelPokeTap();
                float log2 = Mathf.Log(pinchStartLevel * distance / pinchStartDistance, 2f);
                SetView(w, StepLevel(Level(w), log2), pinchAnchor, middle);
                return;
            }
            pinching = false;

            // Drag: the poking fingertip, once DFU's held-back press has become a drag
            bool dragging = VRUIInput.PokeActive && VRUIInput.PokeDragging && Level(w) > 1;
            if (dragging)
            {
                Vector2 view = VRUIInput.PokeHand == VRHand.Left ? left : right;
                if (!panning)
                {
                    panning = true;
                    panAnchor = ViewToMap(w, view);
                }
                SetView(w, Level(w), panAnchor, view);
                return;
            }
            panning = false;
        }

        // A fingertip tap between two places about as near zooms in there instead of guessing; a clear pick (the one
        // framed) is taken
        internal static bool TapZoomsIn(DaggerfallTravelMapWindow w)
        {
            if (!Ready || !RegionSelected(w) || Finding(w) || !VRUIInput.PokeActive) return false;
            int level = Level(w);
            if (!tied || level >= MaxLevel) return false;
            Vector2 view = mapPanelRef(w).ScaledMousePosition;
            if (!InView(view)) return false;
            SetView(w, level * 2, ViewToMap(w, view), view);
            hoverFrame = -1;
            UpdateHover(w);
            return true;
        }

        // Whether a press at this layout position lands on the shown region map (TouchScroll holds it back, so
        // moving the finger pans instead of clicking)
        internal static bool OnMap(DaggerfallTravelMapWindow w, Vector2 cursor)
        {
            return Ready && RegionSelected(w) && InView(LayoutToView(w, cursor));
        }

        internal static void Reset(DaggerfallTravelMapWindow w)
        {
            if (!Ready) return;
            panning = pinching = false;
            selectedId = -1;
            if (!zoomRef(w)) zoomFactorRef(w) = 2;
        }
        #endregion

        #region Drawing
        static readonly Color FrameColor = new Color(1f, 0.85f, 0.2f, 1f);
        static readonly Color FrameShadow = new Color(0f, 0f, 0f, 0.75f);
        static readonly Color TagBack = new Color(0f, 0f, 0f, 0.6f);
        static readonly Rect WholeTexture = new Rect(0, 0, 1, 1);

        // A yellow frame round the selected location and its name beside it, drawn over the map
        internal static void Draw(DaggerfallTravelMapWindow w)
        {
            if (!Ready || !RegionSelected(w) || Finding(w) || selectedId == -1 || !locationSelectedRef(w) || panning || pinching)
                return;
            Vector2 view = MapToView(w, selectedPixel);
            if (!InView(view)) return;

            Vector2 scale = Native(w).LocalScale;
            int level = Level(w);
            float size = Mathf.Max(6f, level + 4f);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            Vector2 c = ViewToLayout(w, view);
            Rect frame = new Rect(c.x - size / 2f * scale.x, c.y - size / 2f * scale.y, size * scale.x, size * scale.y);
            Frame(Grow(frame, scale), scale, FrameShadow);
            Frame(frame, scale, new Color(FrameColor.r, FrameColor.g, FrameColor.b, pulse));
            Frame(Grow(frame, -scale), scale, FrameShadow);

            string name = LocationName(w);
            DaggerfallFont font = DaggerfallUI.DefaultFont;
            if (string.IsNullOrEmpty(name) || font == null) return;
            float textWidth = font.CalculateTextWidth(name, scale, 0, name.Length);
            float textHeight = font.GlyphHeight * scale.y;
            Rect map = new Rect(ViewToLayout(w, Vector2.zero), new Vector2(MapWidth * scale.x, MapHeight * scale.y));
            float pad = 2f * scale.x;
            float x = Mathf.Clamp(c.x - textWidth / 2f, map.xMin + pad, map.xMax - pad - textWidth);
            float y = frame.yMin - 2f * scale.y - textHeight;
            if (y - pad < map.yMin) y = frame.yMax + 2f * scale.y;
            Fill(new Rect(x - pad, y - pad, textWidth + 2f * pad, textHeight + 2f * pad), TagBack);
            font.DrawText(name, new Vector2(x, y), scale, Color.white, Color.black, scale);
        }

        static string LocationName(DaggerfallTravelMapWindow w)
        {
            try { return (string)locationNameMethod.Invoke(w, new object[] { locationSummaryRef(w).MapIndex, true }); }
            catch { return null; }
        }

        static Rect Grow(Rect r, Vector2 by)
        {
            return new Rect(r.x - by.x, r.y - by.y, r.width + 2f * by.x, r.height + 2f * by.y);
        }

        static void Frame(Rect r, Vector2 scale, Color color)
        {
            Fill(new Rect(r.x, r.y, r.width, scale.y), color);
            Fill(new Rect(r.x, r.yMax - scale.y, r.width, scale.y), color);
            Fill(new Rect(r.x, r.y + scale.y, scale.x, r.height - 2f * scale.y), color);
            Fill(new Rect(r.xMax - scale.x, r.y + scale.y, scale.x, r.height - 2f * scale.y), color);
        }

        // Through DFU's own helper (the mod doesn't reference Unity's IMGUI module)
        static void Fill(Rect rect, Color color)
        {
            DaggerfallUI.DrawTextureWithTexCoords(rect, Texture2D.whiteTexture, WholeTexture, true, color);
        }
        #endregion

        #region Larger dots
        // Sub-pixels per map pixel in the larger dots' texture
        const int Sub = 4;
        static Texture2D bigDots;
        static Color32[] bigBuffer;
        static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        static readonly Color32 Outline = new Color32(0, 0, 0, 170);

        // After DFU fills its dots texture: draw each dot as a larger outlined square in a finer texture
        internal static void RebuildDots(DaggerfallTravelMapWindow w)
        {
            if (!Ready || DotSize <= 1) return;
            Color32[] source = dotsBufferRef(w);
            if (source == null || source.Length != MapWidth * MapHeight) return;
            int width = MapWidth * Sub, height = MapHeight * Sub;
            if (bigDots == null)
            {
                bigDots = new Texture2D(width, height, TextureFormat.ARGB32, false);
                bigDots.filterMode = FilterMode.Point;
                bigDots.wrapMode = TextureWrapMode.Clamp;
                bigBuffer = new Color32[width * height];
            }
            for (int i = 0; i < bigBuffer.Length; i++) bigBuffer[i] = Clear;

            int side = DotSize * Sub, border = Sub / 2;
            // Outlines first, so a neighbour's outline never covers a dot
            for (int pass = 0; pass < 2; pass++)
            {
                int grow = pass == 0 ? border : 0;
                for (int y = 0; y < MapHeight; y++)
                {
                    for (int x = 0; x < MapWidth; x++)
                    {
                        Color32 color = source[y * MapWidth + x];
                        if (color.a == 0) continue;
                        int cx = x * Sub + Sub / 2, cy = y * Sub + Sub / 2;
                        int xa = cx - side / 2 - grow, ya = cy - side / 2 - grow;
                        int span = side + 2 * grow;
                        Color32 paint = pass == 0 ? Outline : color;
                        for (int sy = Mathf.Max(0, ya); sy < Mathf.Min(height, ya + span); sy++)
                            for (int sx = Mathf.Max(0, xa); sx < Mathf.Min(width, xa + span); sx++)
                                bigBuffer[sy * width + sx] = paint;
                    }
                }
            }
            bigDots.SetPixels32(bigBuffer);
            bigDots.Apply(false);
            ShowDots(w);
        }

        // The larger dots while the whole region shows; DFU's own pixels when zoomed (they're big enough then)
        // DFU crops the zoomed map at whole map pixels (ZoomMapTextures casts its corner to int), so panning moves
        // in steps of `level` native pixels. After it, shift every cropped layer by the rest of the view's real
        // (unrounded) centre, and keep zoomOffset unrounded too, so the map, dots, crosshair, hover and frame all
        // move smoothly together.
        internal static void SmoothCrop(DaggerfallTravelMapWindow w)
        {
            if (!Ready || !RegionSelected(w) || !zoomRef(w)) return;
            int level = Level(w);
            if (level <= 1) return;
            Vector2 rounded = zoomOffsetRef(w);
            Vector2 exact = new Vector2(center.x - MapWidth / 2f / level, MapHeight - center.y - MapHeight / 2f / level);
            exact.x = Mathf.Clamp(exact.x, 0f, MapWidth - (float)MapWidth / level);
            exact.y = Mathf.Clamp(exact.y, 0f, MapHeight - (float)MapHeight / level);
            Vector2 shift = exact - rounded;
            // Only when DFU's crop is this centre rounded (not after a desktop right click elsewhere)
            if (Mathf.Abs(shift.x) >= 1.01f || Mathf.Abs(shift.y) >= 1.01f) return;
            zoomOffsetRef(w) = exact;
            float cropWidth = (float)(MapWidth / level);
            Shift(mapPanelRef(w), shift, cropWidth);
            Shift(dotsPanelRef(w), shift, cropWidth);
            Shift(identifyPanelRef(w), shift, cropWidth);
            Panel[] outlines = outlinePanelsRef(w);
            if (outlines != null)
                foreach (Panel outline in outlines)
                    Shift(outline, shift, cropWidth);
        }

        // Moves a cropped layer by a shift in map pixels, in its own texture's pixels (the map can be a larger replacement)
        static void Shift(Panel panel, Vector2 shift, float cropWidth)
        {
            if (panel == null || panel.BackgroundTextureLayout != BackgroundLayout.Cropped) return;
            Rect r = panel.BackgroundCroppedRect;
            float ratio = r.width / cropWidth;
            r.x += shift.x * ratio;
            r.y += shift.y * ratio;
            panel.BackgroundCroppedRect = r;
        }

        internal static void ShowDots(DaggerfallTravelMapWindow w)
        {
            if (!Ready) return;
            Panel dots = dotsPanelRef(w);
            Panel[] outlines = outlinePanelsRef(w);
            bool big = DotSize > 1 && bigDots != null && !zoomRef(w);
            if (dots != null)
                dots.BackgroundTexture = big ? bigDots : dotsTextureRef(w);
            bool dfuOutline = DaggerfallUnity.Settings.TravelMapLocationsOutline;
            if (outlines != null)
                foreach (Panel outline in outlines)
                    if (outline != null)
                        outline.BackgroundTexture = big || !dfuOutline ? null : outlineTextureRef(w);
        }

        public static string DotSizeName
        {
            get { return DotSize <= 1 ? "Daggerfall" : DotSize == 2 ? "Large" : "Larger"; }
        }

        public static void StepDotSize(int step)
        {
            DotSize = (DotSize - 1 + step + MaxDotSize) % MaxDotSize + 1;
            Var.SaveOptions();
        }
        #endregion
    }

    [HarmonyPatch(typeof(DaggerfallTravelMapWindow), "UpdateMouseOverLocation")]
    static class TravelMapHoverPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallTravelMapWindow __instance)
        {
            return !TravelMapVR.UpdateHover(__instance);
        }
    }

    [HarmonyPatch(typeof(DaggerfallTravelMapWindow), nameof(DaggerfallTravelMapWindow.Update))]
    static class TravelMapUpdatePatch
    {
        [HarmonyPrefix]
        static void Prefix(DaggerfallTravelMapWindow __instance)
        {
            TravelMapVR.BeforeUpdate(__instance);
        }

        [HarmonyPostfix]
        static void Postfix(DaggerfallTravelMapWindow __instance)
        {
            TravelMapVR.AfterUpdate(__instance);
        }
    }

    [HarmonyPatch(typeof(DaggerfallTravelMapWindow), "ClickHandler")]
    static class TravelMapClickPatch
    {
        [HarmonyPrefix]
        static bool Prefix(DaggerfallTravelMapWindow __instance)
        {
            return !TravelMapVR.TapZoomsIn(__instance);
        }
    }

    [HarmonyPatch(typeof(DaggerfallTravelMapWindow), "UpdateMapLocationDotsTexture")]
    static class TravelMapDotsPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallTravelMapWindow __instance)
        {
            TravelMapVR.RebuildDots(__instance);
        }
    }

    [HarmonyPatch(typeof(DaggerfallTravelMapWindow), "ZoomMapTextures")]
    static class TravelMapZoomPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallTravelMapWindow __instance)
        {
            TravelMapVR.SmoothCrop(__instance);
            TravelMapVR.ShowDots(__instance);
        }
    }

    [HarmonyPatch]
    static class TravelMapRegionPatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(DaggerfallTravelMapWindow), "OpenRegionPanel");
            yield return AccessTools.Method(typeof(DaggerfallTravelMapWindow), "CloseRegionPanel");
        }

        [HarmonyPostfix]
        static void Postfix(DaggerfallTravelMapWindow __instance)
        {
            TravelMapVR.Reset(__instance);
        }
    }

    // DaggerfallPopupWindow.Draw draws the window (after the ones under it); the frame and name go on top
    [HarmonyPatch(typeof(DaggerfallPopupWindow), nameof(DaggerfallPopupWindow.Draw))]
    static class TravelMapDrawPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallPopupWindow __instance)
        {
            DaggerfallTravelMapWindow map = __instance as DaggerfallTravelMapWindow;
            if (map != null)
                TravelMapVR.Draw(map);
        }
    }
}
