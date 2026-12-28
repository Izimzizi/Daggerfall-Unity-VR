using System.Collections.Generic;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // The altar while the spell's icon is chosen (SpellIcons): a wheel of them round the orb, three high, the spell's own in
    // front as it opens. It's spun like the automaps' globe: an open hand that comes to it takes it along, and it runs on as
    // the hand leaves; also by closing a hand on it, dragging it with the laser, or with a thumbstick. A fingertip that
    // pushes an icon in takes it, and so does the laser, let go without moving. The packs and Back are on
    // the book's pages.
    //
    // Its places are fixed ones round the wheel, a column each, that go round with it. A pack with more columns than places
    // goes on: a place gets its next column at the back.
    partial class SpellAltar
    {
        const int WheelPlaces = 23, WheelHigh = 3;
        // Fewer columns than this don't close the ring: it's then an arc that stops at its ends
        const int WheelCloses = 20;
        const float WheelRadius = 0.178f, WheelRow = 0.047f, WheelTravel = 0.005f;
        // How large its keys are beside the altar's others, the spell's own and the one the laser is on, which comes out
        const float KeyScale = 1.2f, ChosenScale = 1.38f, PointedScale = 1.42f, PointedOut = 0.012f;
        // How near a hand closed is on the wheel; how near an open one touches it and how far off it leaves it (as on the
        // globe); how far the laser's press moves before it's a drag
        const float WheelReach = 0.075f, TouchReach = 0.008f, TouchLeave = 0.03f, DragFrom = 0.011f;
        // How long it runs on, in how long a hand's speed is measured, the fastest (degrees a second)
        const float SpinTime = 0.85f, FlickTime = 0.05f, SpinMost = 540f;

        class IconPlace
        {
            public Stone stone;
            public Mesh mesh;
            public MeshRenderer renderer;
            // The icon it has now, and how the wheel's sheet and its size last were
            public int icon = -1, sheet = -1;
            public float size = KeyScale, away;
        }

        SpellIconPickerWindow iconList;
        IconPlace[] wheel;
        Vector2[] wheelUV, largeUV;
        Material wheelMaterial;
        MaterialPropertyBlock shade;
        // The column in front (it counts on, going round), where it's going, and how fast it runs on (columns a second)
        float wheelAt, wheelSpeed;
        float? wheelTo;
        int wheelPack = -1, wheelChosen = -1, wheelTick;
        // What's on it: a fingertip of hand 0 or 1, 2 the laser, a closed hand 3 or 4, an open one 5 or 6; -1: nothing
        int wheelBy = -1;
        int wheelIcon = -1;
        float wheelLast, wheelMoved, wheelPush;
        bool wheelDragged;
        VRHand wheelHand;
        readonly float[] wheelDepth = { 1f, 1f };
        // An open hand has to come to it from outside; the part of it that touched it, in the hand's own space
        readonly bool[] touching = { true, true };
        Vector3 touchedWith;

        int IconColumns { get { return (SpellIcons.Shown.count + WheelHigh - 1) / WheelHigh; } }
        bool WheelRound { get { return IconColumns >= WheelCloses; } }
        int WheelUsed { get { return Mathf.Min(IconColumns, WheelPlaces); } }
        float ColumnAngle { get { return 360f / (WheelRound ? WheelUsed : WheelPlaces); } }

        // ---- The sheet: every icon of the pack on its key ----

        RenderTexture sheet;
        int sheetHash, sheetAcross, sheetDown, sheetMade;
        Material sheetMaterial;
        readonly Texture2D[] sheetKeys = new Texture2D[2];

        void MakeSheet()
        {
            int hash, count = SpellIcons.Shown.count, chosen = SpellIcons.Chosen;
            unchecked { hash = (SpellIcons.pack * 7919 + chosen) * 31 + count; }
            if (sheet != null && sheet.IsCreated() && hash == sheetHash) return;
            sheetHash = hash;
            sheetMade++;
            sheetAcross = Mathf.CeilToInt(Mathf.Sqrt(count));
            sheetDown = (count + sheetAcross - 1) / sheetAcross;
            // (8 of its pixels to one of Daggerfall's: the packs' icons are 128 across)
            int cell = SpellIcons.KeySize * Mathf.Clamp(4096 / (sheetAcross * SpellIcons.KeySize), 1, 8);
            if (sheet == null || sheet.width != cell * sheetAcross || sheet.height != cell * sheetDown)
            {
                FreeSheet();
                sheet = new RenderTexture(cell * sheetAcross, cell * sheetDown, 0, RenderTextureFormat.ARGB32)
                {
                    name = "DFUVR Altar Icons", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
                };
            }
            if (sheetMaterial == null) sheetMaterial = NewMaterial("Sheet", Shader.Find("UI/Default"), 3000);
            for (int i = 0; i < 2; i++)
            {
                if (sheetKeys[i] != null) continue;
                var c = new PixelCanvas(SpellIcons.KeySize, SpellIcons.KeySize, 40, 90);
                BookArt.IconKey(c, new RectInt(0, 0, SpellIcons.KeySize, SpellIcons.KeySize), i == 1);
                sheetKeys[i] = Keep(new Texture2D(c.width, c.height, TextureFormat.ARGB32, false) { name = "DFUVR Altar Icon Key", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
                sheetKeys[i].SetPixels32(c.flat);
                sheetKeys[i].Apply(false, true);
            }
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = sheet;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, sheet.width, sheet.height, 0f);
            GL.Clear(false, true, Color.black);
            float edge = cell * (SpellIcons.KeySize - SpellIcons.IconSize) / 2f / SpellIcons.KeySize;
            for (int i = 0; i < count; i++)
            {
                float x = i % sheetAcross * cell, y = i / sheetAcross * cell;
                Draw(sheetKeys[i == chosen ? 1 : 0], x, y, cell);
                Texture2D picture = SpellIcons.Picture(i);
                if (picture != null) Draw(picture, x + edge, y + edge, cell - 2f * edge);
            }
            GL.PopMatrix();
            RenderTexture.active = before;
            sheet.GenerateMips();
            wheelMaterial.mainTexture = sheet;
        }

        void Draw(Texture2D picture, float x, float y, float size)
        {
            sheetMaterial.mainTexture = picture;
            if (!sheetMaterial.SetPass(0)) return;
            GL.Begin(GL.QUADS);
            GL.Color(Color.white);
            GL.TexCoord2(0f, 1f); GL.Vertex3(x, y, 0f);
            GL.TexCoord2(1f, 1f); GL.Vertex3(x + size, y, 0f);
            GL.TexCoord2(1f, 0f); GL.Vertex3(x + size, y + size, 0f);
            GL.TexCoord2(0f, 0f); GL.Vertex3(x, y + size, 0f);
            GL.End();
        }

        void FreeSheet()
        {
            if (sheet == null) return;
            sheet.Release();
            Destroy(sheet);
            sheet = null;
        }

        // A mesh's picture, from a part of the sheet
        static Vector2[] Within(Rect part, Vector2[] whole)
        {
            var uv = new Vector2[whole.Length];
            for (int k = 0; k < uv.Length; k++) uv[k] = new Vector2(part.x + whole[k].x * part.width, part.y + whole[k].y * part.height);
            return uv;
        }

        // An icon's key on the sheet
        Rect CellOf(int icon) { return new Rect(icon % sheetAcross / (float)sheetAcross, 1f - (icon / sheetAcross + 1f) / sheetDown, 1f / sheetAcross, 1f / sheetDown); }

        // ---- Making it (the first time it's wanted) ----

        Stone shownBox;
        Mesh largeMesh;
        Material largeMaterial;
        int largeShown = -2, largeSheet;

        void MakeWheel()
        {
            wheelMaterial = NewMaterial("Icons", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            shade = new MaterialPropertyBlock();
            Mesh one = Keep(AltarModel.Sheet(SpellIcons.KeySize, SpellIcons.KeySize, Pixel, CardDepth, null, x => 0f));
            wheelUV = one.uv;
            var places = new IconPlace[WheelPlaces * WheelHigh];
            for (int i = 0; i < places.Length; i++)
            {
                var p = new IconPlace { mesh = Keep(Instantiate(one)) };
                var s = new Stone { w = SpellIcons.KeySize, h = SpellIcons.KeySize, step = (int)SpellEffects.Step.Icon, travel = WheelTravel, home = OrbAt, size = KeyScale, painted = 1, airy = true };
                s.holder = Child("Icon " + i, altar);
                GameObject body = AutomapHologram.MeshChild("Stone", s.holder, p.mesh, wheelMaterial);
                s.body = body.transform;
                p.renderer = body.GetComponent<MeshRenderer>();
                p.stone = s;
                stones.Add(s);
                places[i] = p;
            }

            wheel = places;
            Say(SpellEffects.Step.Icon, PixelCanvas.Yellow, () => "CHOOSE THE SPELL'S ICON", () => OnCylinder(0f, OrbAt.y + 0.118f, EffectsAround));
            MakeIconPages();
        }

        // The larger icon in its box
        void MakeLarge(Vector3 at, Quaternion turn)
        {
            largeMaterial = VRShaders.MenuMaterial("DFUVR Altar Large Icon", 2995);
            if (largeMaterial == null) return;
            Keep(largeMaterial);
            largeMesh = Keep(AltarModel.Picture(32f * Pixel));
            largeUV = largeMesh.uv;
            Transform large = AutomapHologram.MeshChild("Picture", shownBox.body, largeMesh, largeMaterial).transform;
            large.localPosition = at;
            large.localRotation = turn;
        }

        // The pack at a place among the keys for them: -1: More, -2: none
        static int PackAt(int i)
        {
            List<int> shown = SpellIcons.Packs();
            return i < shown.Count ? shown[i] : -2;
        }

        static string PackName(int i)
        {
            int pack = PackAt(i);
            return pack == -2 ? "" : pack < 0 ? "MORE..." : SpellIcons.packs[pack].name;
        }

        static void PackKey(int i, System.Func<System.Action, Stone> make)
        {
            Stone t = make(() => { if (PackAt(i) != -2) SpellIcons.ShowPack(PackAt(i)); });
            t.live = () => PackAt(i) != -2;
            t.key = () => PackAt(i) * 2 + (PackAt(i) == SpellIcons.pack ? 1 : 0) + 10;
        }

        // The icon on a place's stone that the laser is on or a fingertip is before; -1: none
        int pointedIcon = -1;
        int PointedIcon { get { return step == (int)SpellEffects.Step.Icon ? pointedIcon : -1; } }

        void ReadIcons(SpellIconPickerWindow window)
        {
            iconList = window;
            SpellIcons.Read(this.window, window);
            if (wheel == null) MakeWheel();
            MakeSheet();
            int chosen = SpellIcons.Chosen;
            bool other = wheelPack != SpellIcons.pack || frontShown != step && frontAngle == 0f;
            if (other)
            {
                // Another pack's icons, or it has just opened: the spell's own in front (a short pack's middle), and they
                // come out of the orb
                wheelPack = SpellIcons.pack;
                wheelAt = chosen >= 0 ? chosen / WheelHigh : WheelRound ? 0 : (IconColumns - 1) / 2;
                wheelTo = null;
                wheelSpeed = 0f;
                wheelBy = -1;
                foreach (IconPlace p in wheel) { p.stone.emerged = 0f; p.stone.wanted = false; p.size = KeyScale; p.away = 0f; }
            }
            else if (chosen != wheelChosen && chosen >= 0)
            {
                // (stepped with the arrows on the tablet)
                float column = chosen / WheelHigh;
                wheelTo = WheelRound ? column + IconColumns * Mathf.Round((wheelAt - column) / IconColumns) : column;
            }
            wheelChosen = chosen;
            unchecked { stepHash = (SpellIcons.Hash * 31 + pointedIcon) * 7 + 2; }
        }

        // ---- Where its stones are ----

        // Straight out from the wheel's middle, so many degrees to the right of the front
        static Vector3 WheelWay(float angle) { return new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0f, -Mathf.Cos(angle * Mathf.Deg2Rad)); }

        void PlaceWheel(float dt)
        {
            int columns = IconColumns, used = WheelUsed;
            float each = ColumnAngle;
            for (int i = 0; i < wheel.Length; i++)
            {
                IconPlace p = wheel[i];
                int place = i / WheelHigh, tier = i % WheelHigh, icon = -1;
                float from = 0f;
                if (place < used)
                {
                    int column = WheelRound ? place + used * Mathf.RoundToInt((wheelAt - place) / used) : place;
                    from = column - wheelAt;
                    icon = (int)Mathf.Repeat(column, columns) * WheelHigh + tier;
                    if (icon >= SpellIcons.Shown.count) icon = -1;
                }
                p.stone.there = icon >= 0;
                if (icon < 0) { p.icon = -1; continue; }
                if (icon != p.icon || p.sheet != sheetMade)
                {
                    p.icon = icon;
                    p.sheet = sheetMade;
                    p.mesh.uv = Within(CellOf(icon), wheelUV);
                }
                bool pointed = laserStone == p.stone && wheelBy < 0 || wheelBy == 2 && !wheelDragged && wheelIcon == icon;
                float quick = 1f - Mathf.Exp(-dt * 16f);
                p.size = Mathf.Lerp(p.size, pointed ? PointedScale : icon == SpellIcons.Chosen ? ChosenScale : KeyScale, quick);
                p.away = Mathf.Lerp(p.away, pointed ? PointedOut : 0f, quick);
                Vector3 way = WheelWay(from * each);
                p.stone.home = OrbAt + way * (WheelRadius + p.away) + Vector3.up * (1 - tier) * WheelRow;
                p.stone.facing = Quaternion.LookRotation(-way, Vector3.up);
                // (a longer pack's columns change at the very back)
                p.stone.size = p.size * (columns > used ? Mathf.Clamp01((used / 2f - Mathf.Abs(from)) * 1.5f) : 1f);
                p.stone.wait = Mathf.Abs(from) / used * 1.6f + 0.05f * tier;
                // The far side is darker, seen through the gaps from behind
                float light = Mathf.Lerp(0.5f, 1.35f, (0.3f - way.z) / 1.3f);
                shade.SetColor("_Color", new Color(light, light, light));
                p.renderer.SetPropertyBlock(shade);
            }
        }

        // ---- Spinning it ----

        // How many degrees right of the front something is, seen from the wheel's middle, and how far out
        static float AngleOf(Vector3 at, out float out1)
        {
            Vector3 from = at - OrbAt;
            out1 = new Vector2(from.x, from.z).magnitude;
            return Mathf.Atan2(from.x, -from.z) * Mathf.Rad2Deg;
        }

        // Where the laser meets the wheel's near side; beside it: its edge there
        bool LaserOnWheel(out float angle, out float height)
        {
            angle = height = 0f;
            Transform aim = VRUIInput.Aim;
            if (aim == null) return false;
            Vector3 o = altar.InverseTransformPoint(aim.position) - OrbAt, d = altar.InverseTransformDirection(aim.forward);
            float a = d.x * d.x + d.z * d.z, b = o.x * d.x + o.z * d.z, c = o.x * o.x + o.z * o.z - WheelRadius * WheelRadius;
            if (a < 1e-5f) return false;
            float under = b * b - a * c, t = under > 0f ? (-b - Mathf.Sqrt(under)) / a : -b / a;
            if (t <= 0f) return false;
            Vector3 p = o + d * t;
            angle = Mathf.Atan2(p.x, -p.z) * Mathf.Rad2Deg;
            height = p.y;
            return under > 0f;
        }

        // The palm is by its stones
        bool NearWheel(VRHand hand)
        {
            if (step != (int)SpellEffects.Step.Icon || wheel == null || frontShown != step) return false;
            Vector3 palm = altar.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand));
            float out1, angle = AngleOf(palm, out out1);
            return Mathf.Abs(out1 - WheelRadius) < WheelReach && Mathf.Abs(palm.y - OrbAt.y) < 1.5f * WheelRow + WheelReach * 0.7f && (WheelRound || Mathf.Abs(angle) < 120f);
        }

        // An open hand's palm or fingers touch its stones or are inside it, and which part is furthest in (as AutomapVR.LiesOn)
        bool LiesOnWheel(VRHand hand, float reach, out Vector3 on)
        {
            on = Vector3.zero;
            Transform tracked = HandSkeleton.Tracked(hand);
            Vector3 tip;
            if (tracked == null || !HandSkeleton.TryGetFingertip(hand, out tip)) return false;
            Vector3 palm = PhysicalClimbing.PalmPoint(hand);
            float nearest = WheelRadius + reach;
            bool any = false;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = Vector3.Lerp(palm, tip, i / 2f), at = altar.InverseTransformPoint(p);
                float out1, angle = AngleOf(at, out out1), column = wheelAt + angle / ColumnAngle;
                if (out1 >= nearest || Mathf.Abs(at.y - OrbAt.y) > WheelHigh / 2f * WheelRow + reach) continue;
                if (!WheelRound && (column < -1f || column > IconColumns)) continue;
                nearest = out1;
                on = tracked.InverseTransformPoint(p);
                any = true;
            }
            return any;
        }

        // It goes round with a hand's place, but not one so near its middle that this has no direction
        void DragBy(Vector3 world, float dt)
        {
            float out1, angle = AngleOf(altar.InverseTransformPoint(world), out out1);
            if (out1 > 0.05f) DragTo(angle, dt);
            else wheelLast = angle;
        }

        bool OnBand(float height) { return Mathf.Abs(height) < (WheelHigh / 2f) * WheelRow; }

        // The icon at a place on its near side
        int IconAt(float angle, float height)
        {
            foreach (IconPlace p in wheel)
            {
                if (!p.stone.there || p.stone.emerged < 1f) continue;
                Vector3 from = p.stone.home.Value - OrbAt;
                float half = SpellIcons.KeySize * Pixel * p.size / 2f + 0.001f;
                if (from.z < 0f && Mathf.Abs(from.y - height) < half && Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(from.x, -from.z) * Mathf.Rad2Deg, angle)) * Mathf.Deg2Rad * WheelRadius < half) return p.icon;
            }
            return -1;
        }

        void Hold(int by, VRHand hand, float angle, float height)
        {
            wheelBy = by;
            wheelHand = hand;
            wheelLast = angle;
            wheelMoved = wheelPush = 0f;
            wheelDragged = by >= 3;
            wheelIcon = by < 3 ? IconAt(angle, height) : -1;
            wheelTo = null;
            wheelSpeed = 0f;
            VRControls.Haptic(hand, by >= 3 ? 0.02f : 0.015f, by >= 5 ? 0.2f : 0.4f);
        }

        // The finger that pushes an icon in stops with it (TryRest)
        void RestOnWheel(VRHand hand, ref Vector3 front, ref float past)
        {
            Vector3 tip;
            if (wheel == null || wheelBy != (int)hand || wheelIcon < 0 || !HandSkeleton.TryGetPokePoint(hand, -altar.forward, out tip)) return;
            float out1;
            Vector3 way = altar.TransformDirection(WheelWay(AngleOf(altar.InverseTransformPoint(tip), out out1)));
            if (!HandSkeleton.TryGetPokePoint(hand, way, out tip)) return;
            AngleOf(altar.InverseTransformPoint(tip), out out1);
            float depth = (WheelRadius - out1 - WheelTravel) * altar.lossyScale.x;
            if (depth <= past) return;
            past = depth;
            front = way;
        }

        // It's pressed: taken once that has shown
        void TakeIcon()
        {
            int icon = wheelIcon;
            wheelBy = -1;
            if (icon < 0 || pending != null) return;
            VRControls.Haptic(wheelHand, 0.02f, 0.5f);
            SpellIconPickerWindow list = iconList;
            pending = () => SpellIcons.Take(list, icon);
            pendingAt = Time.unscaledTime + 0.1f;
        }

        void UpdateWheel(bool use, float dt)
        {
            if (wheel == null) return;
            bool here = step == (int)SpellEffects.Step.Icon, usable = use && here && frontShown == step && frontAngle == 0f && pending == null;
            pointedIcon = -1;
            if (!usable)
            {
                wheelBy = -1;
                touching[0] = touching[1] = true;
            }
            if (usable)
            {
                VRHand active = VRUIInput.ActiveHand;
                // A fingertip going in between its stones or on one of them
                for (int h = 0; h < 2; h++)
                {
                    Vector3 tip = Vector3.zero;
                    float depth = -1f, angle = 0f, out1, height = 0f;
                    bool pointing = VRUIInput.Pointing((VRHand)h) && HandSkeleton.TryGetPokePoint((VRHand)h, -altar.forward, out tip);
                    if (pointing)
                    {
                        // (the skin's lowest point towards the wheel's middle, now it's known which way that is)
                        angle = AngleOf(altar.InverseTransformPoint(tip), out out1);
                        if (HandSkeleton.TryGetPokePoint((VRHand)h, altar.TransformDirection(WheelWay(angle)), out tip)) angle = AngleOf(altar.InverseTransformPoint(tip), out out1);
                        height = altar.InverseTransformPoint(tip).y - OrbAt.y;
                        depth = WheelRadius - out1;
                        pointing = Mathf.Abs(angle) < 85f;
                    }
                    if (wheelBy == h)
                    {
                        // The stone goes in with it, and is taken where the menus' keys click
                        pointedIcon = wheelIcon;
                        if (!pointing || depth < -0.002f || depth > WheelRadius * 0.9f) wheelBy = -1;
                        else if (wheelIcon >= 0)
                        {
                            wheelPush = Mathf.Clamp(depth, 0f, WheelTravel);
                            if (depth >= WheelTravel * 0.65f) TakeIcon();
                        }
                    }
                    else if (pointing && OnBand(height))
                    {
                        if (wheelBy < 0 && wheelDepth[h] < 0f && depth >= 0f && depth < 0.05f)
                        {
                            // (while it runs on, a finger only stops it)
                            bool spinning = Mathf.Abs(wheelSpeed) * ColumnAngle > 40f;
                            Hold(h, (VRHand)h, angle, height);
                            if (spinning) wheelIcon = -1;
                            wheelPush = Mathf.Min(depth, WheelTravel);
                        }
                        if (wheelBy < 0 && depth > -0.04f && depth < 0f) pointedIcon = IconAt(angle, height);
                    }
                    wheelDepth[h] = pointing ? depth : 1f;
                }
                // The laser
                bool held = MenuLaser.PressHeld(active), down = MenuLaser.PressDown(active);
                float at, up;
                if (wheelBy == 2)
                {
                    LaserOnWheel(out at, out up);
                    pointedIcon = wheelDragged ? -1 : wheelIcon;
                    if (held) DragTo(at, dt);
                    else if (!wheelDragged) TakeIcon();
                    else wheelBy = -1;
                }
                else if (wheelBy < 0)
                {
                    IconPlace on = laserStone != null ? System.Array.Find(wheel, p => p.stone == laserStone) : null;
                    if (on != null) pointedIcon = on.icon;
                    if (down && (on != null || laserStone == null) && !WorldMenu.Hovering && !HandOn(active) && !Reaching(active) && LaserOnWheel(out at, out up) && (on != null || OnBand(up)))
                    {
                        Hold(2, active, at, up);
                        if (on != null) wheelIcon = on.icon;
                    }
                }
                // An open hand on it takes it along; of two, the one that came last
                for (int h = 0; h < 2; h++)
                {
                    Vector3 on;
                    bool lies = LiesOnWheel((VRHand)h, wheelBy == 5 + h ? TouchLeave : TouchReach, out on), open = !VRControls.Grip((VRHand)h) && !PanelGrip.Holding((VRHand)h);
                    if (wheelBy == 5 + h)
                    {
                        if (lies && open) DragBy(HandSkeleton.Tracked((VRHand)h).TransformPoint(touchedWith), dt);
                        else wheelBy = -1;
                    }
                    else if (lies && open && !touching[h] && wheelBy != 3 && wheelBy != 4)
                    {
                        float out1;
                        touchedWith = on;
                        Hold(5 + h, (VRHand)h, AngleOf(altar.InverseTransformPoint(HandSkeleton.Tracked((VRHand)h).TransformPoint(on)), out out1), 0f);
                    }
                    touching[h] = lies;
                }
                // A hand closed on it
                for (int h = 0; h < 2; h++)
                {
                    bool fist = AutomapVR.FistClosed((VRHand)h);
                    if (wheelBy == 3 + h && !fist) wheelBy = -1;
                    if (wheelBy != 4 - h && fist && !fistWas[h] && HandSkeleton.Tracked((VRHand)h) != null && NearWheel((VRHand)h)) Hold(3 + h, (VRHand)h, PalmAngle((VRHand)h), 0f);
                    if (wheelBy == 3 + h) DragBy(PhysicalClimbing.PalmPoint((VRHand)h), dt);
                }
                // The sticks
                Vector2 left = VRControls.Stick(VRHand.Left), right = VRControls.Stick(VRHand.Right);
                VRHand pushing = Mathf.Abs(left.x) > Mathf.Abs(right.x) ? VRHand.Left : VRHand.Right;
                float push = pushing == VRHand.Left ? left.x : right.x;
                if (wheelBy < 0 && Mathf.Abs(push) > 0.35f)
                {
                    wheelHand = pushing;
                    wheelSpeed = Mathf.MoveTowards(wheelSpeed, Mathf.Sign(push) * Mathf.Lerp(3f, 13f, Mathf.InverseLerp(0.35f, 1f, Mathf.Abs(push))), dt * 60f);
                    // (let go, it goes on to the next column)
                    wheelTo = null;
                    wheelAt += wheelSpeed * dt;
                    stickPushed = true;
                }
                else if (stickPushed)
                {
                    stickPushed = false;
                    if (wheelBy < 0) wheelTo = wheelSpeed > 0f ? Mathf.Ceil(wheelAt) : Mathf.Floor(wheelAt);
                    wheelSpeed = 0f;
                }
            }
            if (wheelBy < 0 && !stickPushed) RunOn(dt);
            if (!WheelRound && here) wheelAt = Mathf.Clamp(wheelAt, 0f, Mathf.Max(0, IconColumns - 1));
            int tick = Mathf.RoundToInt(wheelAt);
            if (tick != wheelTick && usable && (wheelBy >= 0 || stickPushed)) VRControls.Haptic(wheelHand, 0.006f, 0.25f);
            wheelTick = tick;
            if (here) PlaceWheel(dt);
            UpdateIconPresses(dt);
            UpdateLarge();
        }

        bool stickPushed;

        float PalmAngle(VRHand hand)
        {
            float out1;
            return AngleOf(altar.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand)), out out1);
        }

        // The wheel goes with what holds it, once that has moved far enough to be no press
        void DragTo(float angle, float dt)
        {
            float by = Mathf.DeltaAngle(wheelLast, angle);
            wheelLast = angle;
            wheelMoved += by;
            if (!wheelDragged && Mathf.Abs(wheelMoved) * Mathf.Deg2Rad * WheelRadius < DragFrom) return;
            wheelDragged = true;
            float columns = -by / ColumnAngle;
            wheelAt += columns;
            wheelSpeed = Mathf.Lerp(wheelSpeed, Mathf.Clamp(columns / Mathf.Max(dt, 0.001f), -SpinMost / ColumnAngle, SpinMost / ColumnAngle), 1f - Mathf.Exp(-dt / FlickTime));
        }

        // Let go: it runs on, slower and slower, and stops with a column in front
        void RunOn(float dt)
        {
            if (!wheelTo.HasValue)
            {
                if (Mathf.Abs(wheelSpeed) > 2f)
                {
                    wheelAt += wheelSpeed * dt;
                    wheelSpeed *= Mathf.Exp(-dt / SpinTime);
                    // (a short pack stops at its ends)
                    if (!WheelRound && (wheelAt < 0f || wheelAt > IconColumns - 1)) wheelSpeed = 0f;
                    return;
                }
                wheelTo = Mathf.Round(wheelAt + wheelSpeed * 0.3f);
            }
            float to = WheelRound ? wheelTo.Value : Mathf.Clamp(wheelTo.Value, 0f, Mathf.Max(0, IconColumns - 1));
            wheelAt = Mathf.SmoothDamp(wheelAt, to, ref wheelSpeed, 0.16f, Mathf.Infinity, dt);
        }

        // The stone that's pressed goes in
        void UpdateIconPresses(float dt)
        {
            foreach (IconPlace p in wheel)
            {
                bool here = p.icon >= 0 && p.icon == wheelIcon, finger = here && pending == null && (wheelBy == 0 || wheelBy == 1);
                float to = finger ? wheelPush : here && (pending != null || wheelBy == 2 && !wheelDragged) ? WheelTravel : 0f;
                if (p.stone.depth == to) continue;
                p.stone.depth = finger ? to : Mathf.MoveTowards(p.stone.depth, to, dt * 0.09f);
                p.stone.body.localPosition = Vector3.forward * p.stone.depth;
            }
        }

        // The one pointed at, or the spell's, in its box
        void UpdateLarge()
        {
            if (largeMaterial == null || step != (int)SpellEffects.Step.Icon) return;
            int icon = PointedIcon;
            if (icon >= 0)
            {
                if (icon == largeShown && largeSheet == sheetMade) return;
                Rect cell = CellOf(icon);
                float edge = (SpellIcons.KeySize - SpellIcons.IconSize) / 2f / SpellIcons.KeySize;
                largeMesh.uv = Within(new Rect(cell.x + cell.width * edge, cell.y + cell.height * edge, cell.width * (1f - 2f * edge), cell.height * (1f - 2f * edge)), largeUV);
                largeMaterial.mainTexture = sheet;
                largeShown = icon;
                largeSheet = sheetMade;
                return;
            }
            Texture2D source = SpellIcons.ChosenPicture, picture = source != null ? Panel3D.IconPicture(source) : null;
            if (largeShown == -1 && largeMaterial.mainTexture == picture) return;
            largeShown = -1;
            largeMesh.uv = largeUV;
            largeMaterial.mainTexture = picture;
        }
    }
}
