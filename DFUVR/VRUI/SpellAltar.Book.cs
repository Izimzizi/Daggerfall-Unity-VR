using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DFUVR
{
    // The altar's spellbook: a book floating open, the light rising from a circle of runes over its middle. The left page has
    // the spell's name, its icon and in words what it does, the right one what it costs, and Buy, New and Exit as wax seals.
    // Each step has two pages of its own, and a page turns from one step to the next: on when it goes further into making the
    // spell, back when it's done. All of it is painted as parchment (BookArt): what floats round the light is torn cards
    // written on in ink, the chosen ones framed in gold leaf, what's pressed on a page a slip or a seal, the dials are brass.
    partial class SpellAltar
    {
        const int PageWidth = 138, PageHeight = 158;
        const float PageWide = PageWidth * Pixel, PageHigh = PageHeight * Pixel;
        static readonly Vector3 BookAt = new Vector3(0f, -0.425f, 0.455f);
        const float BookTilt = 46f;
        // The circle over the book's middle: how far down the pages its own is, and how far it reaches
        const int CircleDown = 41;
        const float CircleRadius = 0.0535f;
        // How far a card, a slip and a seal stand out, and go in
        const float CardDepth = 0.0022f, SlipRise = 0.0018f, SlipTravel = 0.0016f, SealRise = 0.0042f, SealTravel = 0.0032f;
        const int SealWidth = 40;
        static readonly Color Gilt = new Color(2.25f, 1.55f, 0.42f), Brass = new Color(1.95f, 1.35f, 0.5f), Leather = new Color(0.78f, 0.28f, 0.17f), Vellum = new Color(2f, 1.62f, 1.08f);
        static readonly Color GoldWax = new Color(1.85f, 1.12f, 0.2f), BlueWax = new Color(0.5f, 0.75f, 1.25f), RedWax = new Color(1.5f, 0.24f, 0.14f), GreenWax = new Color(0.55f, 1.05f, 0.42f);

        Material ringMaterial, shineMaterial;
        Transform circle;

        // How far a page's face is behind the book's plane, so far from its middle (metres): it rises from the fold and falls
        // off a little to its outer edge
        static float PageZ(float from)
        {
            float u = Mathf.Abs(from) / PageWide;
            return 0.008f - 0.014f * Mathf.Sin(Mathf.Clamp01(u * 2.1f) * Mathf.PI / 2f) + 0.005f * Mathf.Max(0f, u - 0.35f) / 0.65f;
        }

        // A name's own number, the same each time: what's torn off its card
        static int Seed(string name)
        {
            int h = 7;
            foreach (char c in name) h = (h * 31 + c) % 997;
            return h;
        }

        // A card bends towards the player at its ends
        static System.Func<float, float> Curl(int w, int seed)
        {
            float half = w * Pixel / 2f, much = 0.0026f + 0.0016f * (seed % 7) / 7f;
            return x => -much * Mathf.Pow(Mathf.Abs(x) / half, 2.4f);
        }

        Stone Card(string name, int w, int h, System.Func<PixelCanvas> paint)
        {
            int seed = Seed(name);
            System.Func<float, float> curl = Curl(w, seed);
            Stone s = Make(name, altar, w, h, AltarModel.Sheet(w, h, Pixel, CardDepth, BookArt.Depths(w, h, seed), curl), paint);
            s.surface = curl;
            s.inked = true;
            return s;
        }

        // ---- Pages ----

        // A step's left or right page
        Stone Page(SpellEffects.Step of, bool left, System.Action<PixelCanvas> paint, System.Func<int> key)
        {
            int side = left ? -1 : 1;
            System.Func<float, float> rise = x => PageZ(side * x + PageWide / 2f);
            Stone s = Make((left ? "Left " : "Right ") + of, book, PageWidth, PageHeight,
                AltarModel.Page(PageWidth, PageHeight, Pixel, side, rise, new Vector2(-side * PageWide / 2f, (PageHeight / 2f - CircleDown) * Pixel), CircleRadius * 2.3f), () =>
                {
                    var c = new PixelCanvas(PageWidth, PageHeight);
                    if (blank == null)
                    {
                        blank = new PixelCanvas(PageWidth, PageHeight);
                        blank.Parchment(new RectInt(0, 0, PageWidth, PageHeight));
                    }
                    c.Copy(blank);
                    paint(c);
                    return c;
                });
            s.holder.localPosition = new Vector3(side * PageWide / 2f, 0f, 0f);
            s.material.color = Color.white * 1.1f;
            s.surface = rise;
            s.inked = s.front = true;
            s.step = (int)of;
            s.key = key;
            pages[(int)of, left ? 0 : 1] = s;
            // (painted before the rest: the page turns once they are)
            stones.Remove(s);
            stones.Insert(0, s);
            Warm(s.material, 0.32f);
            return s;
        }

        const int Spreads = 5;
        readonly Stone[,] pages = new Stone[Spreads, 2];
        static PixelCanvas blank;

        // A page's picture as DFArt.SmoothCopy makes one, but on the graphics card: a page is large, and written anew while
        // the laser goes from one choice to the next
        void Enlarge(Stone s, PixelCanvas c)
        {
            if (s.small == null) s.small = Keep(new Texture2D(c.width, c.height, TextureFormat.ARGB32, false) { name = "DFUVR Altar Page", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
            s.small.SetPixels32(c.flat);
            s.small.Apply(false, false);
            s.material.mainTexture = s.small;
            if (!DFArt.SmoothOn) return;
            if (s.large == null)
                s.large = Keep(new RenderTexture(c.width * DFArt.SmoothScale, c.height * DFArt.SmoothScale, 0, RenderTextureFormat.ARGB32)
                {
                    name = "DFUVR Altar Page (smooth)", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
                });
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(s.small, s.large);
            RenderTexture.active = before;
            s.large.GenerateMips();
            s.material.mainTexture = s.large;
        }

        // Something on a page or a card
        Stone On(Stone on, string name, RectInt r, float rise, Mesh mesh, System.Func<PixelCanvas> paint, System.Action press, bool later, float travel)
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
        Stone Slip(Stone on, string name, RectInt r, System.Action<PixelCanvas, RectInt> paint, System.Action press, bool later)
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
        void Seal(Stone page, string name, int x, int y, System.Func<string> word, Color wax, System.Action press, bool later)
        {
            var r = new RectInt(x - SealWidth / 2, y - SealWidth / 2, SealWidth, SealWidth);
            Stone s = On(page, name, r, SealRise, AltarModel.Seal(SealWidth / 2f * Pixel, Seed(name)), () =>
            {
                var c = new PixelCanvas(SealWidth, 7);
                c.WriteCentred(SealWidth / 2, 1, word(), PixelCanvas.Pale, PixelCanvas.Shadow);
                return c;
            }, press, later, SealTravel);
            float at = On(page.w, page.h, r, 0f).x, slope = (page.surface(at + 0.01f) - page.surface(at - 0.01f)) / 0.02f;
            s.holder.localRotation = Quaternion.LookRotation(new Vector3(-slope, 0f, 1f), Vector3.up);
            s.material.mainTexture = stoneMaterial.mainTexture;
            s.material.color = wax;
            s.round = s.plain = true;
            s.key = () => word().GetHashCode() | 1;
        }

        // How wide the writing can be at a line of a page: beside the circle, and under it
        static Vector2Int LeftLine(int y) { return new Vector2Int(12, y < CircleDown + 38 ? 97 : 126); }
        static Vector2Int RightLine(int y) { return new Vector2Int(y < CircleDown + 38 ? 43 : 12, 127); }

        static KeyValuePair<string, Color32> Words(string text, Color32 ink) { return new KeyValuePair<string, Color32>(text, ink); }

        static List<KeyValuePair<string, Color32>> InInk(List<KeyValuePair<string, bool>> said)
        {
            return said.ConvertAll(p => Words(p.Value ? BookArt.Said(p.Key) : p.Key, p.Value ? BookArt.Red : BookArt.Ink));
        }

        const int SealsAt = 121;

        void MakeBook()
        {
            MakeBinding();
            MakeCircle();
            MakeNamePages();

            Stone left = Page(SpellEffects.Step.None, true, c =>
            {
                BookArt.Rule(c, 12, 26, 84, BookArt.Ink);
                BookArt.Flow(c, Tale(), 60, 152, LeftLine);
            }, () => { unchecked { return state.hash * 31 + SpellEffects.CasterLevel; } });
            Slip(left, "Name", new RectInt(10, 9, 88, 16), (c, r) =>
            {
                BookArt.Slip(c, r, 2);
                bool named = state.name.Length > 0;
                c.Inscribe(7, 5, named ? PixelCanvas.Fit(state.name, r.width - 13) : "Name this spell", named ? BookArt.Red : BookArt.Faint);
            }, () => Click("nameSpell"), true).key = () => state.name.GetHashCode();
            Slip(left, "Previous Icon", new RectInt(12, 34, 12, 16), (c, r) => BookArt.Arrow(c, r, true), () => Click("previousIcon"), false).key = () => 1;
            Slip(left, "Next Icon", new RectInt(54, 34, 12, 16), (c, r) => BookArt.Arrow(c, r, false), () => Click("nextIcon"), false).key = () => 1;
            Stone picture = Slip(left, "Icon", new RectInt(28, 31, 22, 22), (c, r) => { BookArt.Slip(c, r, 4); BookArt.Frame(c, new RectInt(2, 2, 18, 18), BookArt.Ink); }, PressIcon, true);
            picture.key = () => 1;
            float x = On(PageWidth, PageHeight, new RectInt(28, 31, 22, 22), 0f).x, slope = (left.surface(x + 0.01f) - left.surface(x - 0.01f)) / 0.02f;
            MakeIcon(picture.body, Vector3.back * 0.0005f, Quaternion.LookRotation(new Vector3(-slope, 0f, 1f), Vector3.up));

            Stone right = Page(SpellEffects.Step.None, false, c =>
            {
                for (int i = 0; i < 2; i++)
                {
                    string cost = i == 0 ? state.goldCost : state.pointCost, have = i == 0 ? state.gold : state.points;
                    bool dear = SpellMakerState.Exceeds(cost, have);
                    int y = 12 + 34 * i;
                    c.Inscribe(43, y, i == 0 ? "To buy" : "To cast", BookArt.Soft);
                    c.Inscribe(43, y + 9, cost + (i == 0 ? " gold" : " spell points"), dear ? BookArt.Red : BookArt.Ink);
                    c.Inscribe(43, y + 18, dear ? "but you have " + have : "you have " + have, dear ? BookArt.Red : BookArt.Soft);
                }
                BookArt.Rule(c, 43, 39, 83, BookArt.Faint);
                BookArt.Rule(c, 12, 90, 114, BookArt.Faint);
            }, () => { unchecked { return ((state.goldCost.GetHashCode() * 31 + state.gold.GetHashCode()) * 31 + state.pointCost.GetHashCode()) * 31 + state.points.GetHashCode(); } });
            Color[] wax = { GoldWax, BlueWax, RedWax };
            string[] word = { "BUY", "NEW", "EXIT" };
            for (int i = 0; i < 3; i++)
            {
                int which = i;
                Seal(right, SpellMakerState.ActionTags[i], 28 + 41 * i, SealsAt, () => word[which], wax[i], () => Click(SpellMakerState.ActionTags[which]), which != 1);
            }
        }

        // What the spell does, in words
        List<KeyValuePair<string, Color32>> Tale()
        {
            var said = new List<KeyValuePair<string, Color32>>();
            string[] reach = { "on yourself", "by touch", "at one target in range", "all around you", "on an area in range" };
            for (int i = 0; i < SpellMakerState.Slots; i++)
                if (state.Filled(i)) said.Add(Words(state.effects[i] + ": " + state.Comes(i, SpellEffects.CasterLevel), BookArt.Ink));
            if (said.Count == 0)
            {
                said.Add(Words("An empty page.", BookArt.Red));
                said.Add(Words("Add an effect to the light, and what the spell does is written here.", BookArt.Ink));
                return said;
            }
            string opening = "A spell" + (state.element >= 0 ? " of " + SpellMakerState.ElementNames[state.element].ToLowerInvariant() : "") + (state.target >= 0 ? ", cast " + reach[state.target] : "") + ".";
            said.Insert(0, Words(opening, BookArt.Red));
            if (said.Count < 4) said.Add(Words("At your level, " + SpellEffects.CasterLevel + ".", BookArt.Soft));
            return said;
        }

        // Its covers, the pages' edges and a ribbon
        void MakeBinding()
        {
            Material leather = NewMaterial("Leather", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue), gilt = NewMaterial("Gilt", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue),
                edges = NewMaterial("Page Edges", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue), ribbon = NewMaterial("Ribbon", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leather.mainTexture = gilt.mainTexture = ribbon.mainTexture = stoneMaterial.mainTexture;
            leather.color = Leather;
            gilt.color = Gilt * 0.9f;
            ribbon.color = new Color(1.25f, 0.16f, 0.12f);
            edges.mainTexture = Texture2D.whiteTexture;
            edges.color = new Color(0.86f, 0.74f, 0.54f);
            const float Pages = 0.013f, Cover = 0.0135f;
            float high = PageHigh / 2f;
            for (int k = -1; k <= 1; k += 2)
            {
                int side = k;
                Quaternion lies = Quaternion.Euler(0f, side * -3f, 0f);
                AutomapHologram.MeshChild("Pages", book, Keep(AltarModel.Pages(PageWidth, PageHeight, Pixel, side, x => PageZ(side * x + PageWide / 2f) + 0.0004f, Pages)), edges).transform.localPosition = new Vector3(side * PageWide / 2f, 0f, 0f);
                Transform cover = AutomapHologram.MeshChild("Cover", book, Keep(AltarModel.Block(PageWide + 9f * Pixel, PageHigh + 12f * Pixel, 0.007f, 0.0015f)), leather).transform;
                cover.localPosition = new Vector3(side * (PageWide / 2f + 4.5f * Pixel), 0f, Cover);
                cover.localRotation = lies;
                for (int up = -1; up <= 1; up += 2)
                {
                    Transform corner = AutomapHologram.MeshChild("Corner", book, Keep(AltarModel.Block(0.022f, 0.022f, 0.0095f, 0.0018f)), gilt).transform;
                    corner.localPosition = new Vector3(side * (PageWide + 3.5f * Pixel), up * (high + 0.0005f), Cover - 0.0032f);
                    corner.localRotation = lies;
                }
            }
            AutomapHologram.MeshChild("Spine", book, Keep(AltarModel.Block(0.032f, PageHigh + 12f * Pixel, 0.011f, 0.002f)), leather).transform.localPosition = Vector3.forward * (Cover + 0.003f);
            // (its end hangs loose, UpdateRibbon)
            AutomapHologram.MeshChild("Ribbon", book, Keep(AltarModel.Block(0.009f, 0.028f, 0.001f, 0.0003f)), ribbon).transform.localPosition = TailFrom + new Vector3(0f, 0.0138f, -0.0005f);
            Mesh end = Keep(AltarModel.Block(0.009f, TailLength + 0.0006f, 0.001f, 0.0003f));
            for (int i = 0; i < 2; i++) tail[i] = AutomapHologram.MeshChild("Ribbon", carried, end, ribbon).transform;
        }

        // The circle: two rings and runes drawn in light over the fold, and the light in it
        void MakeCircle()
        {
            circle = Child("Circle", book);
            circle.localPosition = new Vector3(0f, (PageHeight / 2f - CircleDown) * Pixel, -0.0082f);
            source = Child("Light Source", circle);
            ringMaterial = NewMaterial("Runes", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            ringMaterial.mainTexture = Texture2D.whiteTexture;
            ringMaterial.SetFloat("_Bright", 1f);
            shineMaterial = NewMaterial("Shine", VRShaders.HologramBeam, 2997);
            shineMaterial.SetFloat("_Streaks", 0.1f);
            System.Action<string, Mesh, Material, float> part = (name, mesh, material, z) => AutomapHologram.MeshChild(name, circle, Keep(mesh), material).transform.localPosition = Vector3.back * z;
            part("Ring", AltarModel.Round(48, new[] { new Vector2(CircleRadius - 0.0018f, 0f), new Vector2(CircleRadius, 0f) }, new[] { 1f, 1f }), ringMaterial, 0f);
            part("Runes", AltarModel.Runes((CircleRadius + BowlRadius) / 2f, 12, 0.0017f), ringMaterial, 0.0002f);
            part("Light", AltarModel.Round(28, new[] { new Vector2(0f, 0f), new Vector2(BowlRadius, 0f) }, new[] { 1f, 1f }), bowlMaterial, 0.0004f);
            Transform shine = AutomapHologram.MeshChild("Shine", circle, Keep(AltarModel.Halo()), shineMaterial).transform;
            shine.localPosition = Vector3.back * 0.0008f;
            shine.localScale = Vector3.one * CircleRadius * 1.8f;
        }

        void ShineBook(float strength)
        {
            // (against pale parchment it's drawn dark, like a glowing brand)
            ringMaterial.color = new Color(glow.r * glow.r, glow.g * glow.g, glow.b * glow.b) * (0.3f + 0.35f * strength);
            shineMaterial.color = new Color(glow.r, glow.g, glow.b, 0.4f * strength);
            circle.localRotation = Quaternion.Euler(0f, 0f, Motion == 2 ? 0f : -clock * 4f);
        }

        // ---- The steps' pages ----

        void MakeChoosePages()
        {
            Page(SpellEffects.Step.Choose, true, c => BookArt.Flow(c, InInk(SpellEffects.Told(PointedAt())), 12, 152, LeftLine), () => stepHash);
            Stone right = Page(SpellEffects.Step.Choose, false, c =>
            {
                string[] steps = { "Choose a school of magic, to the left of the light.", "One of its effects, to the right.", "Then which kind, over it." };
                int now = SpellEffects.Chosen == null ? 1 : 2;
                var said = new List<KeyValuePair<string, Color32>> { Words("A new effect", BookArt.Red) };
                for (int i = 0; i < steps.Length; i++) said.Add(Words(steps[i], i == now ? BookArt.Ink : BookArt.Soft));
                BookArt.Flow(c, said, 12, SealsAt - 22, RightLine);
            }, () => SpellEffects.Chosen == null ? 1 : 2);
            Seal(right, "Cancel", 69, SealsAt, () => "CANCEL", RedWax, () => SpellEffects.Cancel(picker), true);
        }

        void MakeSetPages()
        {
            Page(SpellEffects.Step.Set, true, c =>
            {
                var said = new List<KeyValuePair<string, Color32>> { Words(SpellEffects.effect.DisplayName ?? SpellEffects.effect.Key, BookArt.Red), Words(SpellEffects.About(SpellEffects.effect), BookArt.Ink) };
                if (SpellEffects.has[0] || SpellEffects.has[1] || SpellEffects.has[2]) said.Add(Words("Turn a dial by its rim, or press its sides.", BookArt.Soft));
                BookArt.Flow(c, said, 12, 152, LeftLine);
            }, () => (SpellEffects.effect.Key ?? "").GetHashCode());
            Stone right = Page(SpellEffects.Step.Set, false, c => BookArt.Rule(c, 12, 90, 114, BookArt.Faint), () => 1);
            Slip(right, "Sum", new RectInt(43, 11, 84, 62), (c, r) =>
            {
                BookArt.Slip(c, r, 6);
                c.Inscribe(6, 6, "This effect", BookArt.Red);
                c.Inscribe(6, 15, SpellEffects.cost + " spell points", BookArt.Ink);
                BookArt.Rule(c, 6, 26, r.width - 12, BookArt.Faint);
                c.Inscribe(6, 31, "The whole spell", BookArt.Red);
                c.Inscribe(6, 40, state.pointCost + " spell points", BookArt.Ink);
                c.Inscribe(6, 49, state.goldCost + " gold", BookArt.Ink);
            }, null, false).key = () => { unchecked { return (SpellEffects.cost.GetHashCode() * 31 + state.pointCost.GetHashCode()) * 31 + state.goldCost.GetHashCode(); } };
            Seal(right, "Done", 28, SealsAt, () => "DONE", GreenWax, () => SpellEffects.Done(editor), true);
            Seal(right, "Back", 69, SealsAt, () => SpellEffects.IsNew ? "BACK" : "UNDO", BlueWax, () => SpellEffects.Back(window, editor), true);
            Seal(right, "Remove", 110, SealsAt, () => "REMOVE", RedWax, () => SpellEffects.Remove(window, editor), true);
        }

        // The icon's: the one pointed at, larger, and the packs
        void MakeIconPages()
        {
            Stone left = Page(SpellEffects.Step.Icon, true, c => BookArt.Flow(c, new List<KeyValuePair<string, Color32>>
            {
                Words("The spell's icon", BookArt.Red), Words("Swipe the wheel with your open hand.", BookArt.Ink), Words("Poke an icon to use it.", BookArt.Ink),
            }, 80, 152, LeftLine), () => 1);
            var box = new RectInt(12, 10, 46, 56);
            shownBox = Slip(left, "Shown", box, (c, r) =>
            {
                BookArt.Slip(c, r, 7);
                BookArt.Frame(c, new RectInt(6, 5, 34, 34), BookArt.Ink);
                BookArt.Centred(c, r.width / 2, 45, PointedIcon >= 0 ? "This one" : "Yours", BookArt.Soft);
            }, null, false);
            shownBox.key = () => PointedIcon >= 0 ? 1 : 2;
            float x = On(PageWidth, PageHeight, box, 0f).x, slope = (left.surface(x + 0.01f) - left.surface(x - 0.01f)) / 0.02f;
            MakeLarge(new Vector3(0f, 6f * Pixel, -0.0007f), Quaternion.LookRotation(new Vector3(-slope, 0f, 1f), Vector3.up));

            Stone right = Page(SpellEffects.Step.Icon, false, c =>
            {
                if (SpellIcons.packs.Count < 2) BookArt.Flow(c, new List<KeyValuePair<string, Color32>> { Words("Daggerfall's own icons.", BookArt.Soft) }, 12, 80, RightLine);
                BookArt.Rule(c, 12, 90, 114, BookArt.Faint);
            }, () => 1);
            int tabs = SpellIcons.packs.Count > 1 ? Mathf.Min(SpellIcons.packs.Count, SpellIcons.PackPlaces) : 0;
            for (int k = 0; k < tabs; k++)
            {
                int i = k;
                PackKey(i, press => Slip(right, "Pack " + i, new RectInt(43, 10 + 18 * i, 84, 15), (c, r) => BookArt.SlipChoice(c, r, PackName(i), PackAt(i) == SpellIcons.pack, true), press, false));
            }
            Seal(right, "Back Icon", 69, SealsAt, () => "BACK", BlueWax, () => SpellIcons.Back(iconList), true);
        }

        // ---- Turning ----

        // What's pressed on a page goes, the leaf turns over, and the new pages' come out
        const float LeafTime = 0.46f, InkTime = 0.1f;
        AltarModel.Leaf leaf;
        Transform leafFront, leafBack;
        Material leafFrontMaterial, leafBackMaterial;
        int leafTo;
        // How far the leaf has turned (below 0: none does), and how far what's pressed on the pages is out
        float leafAt = -1f, inked = 1f;

        void MakeLeaf()
        {
            leaf = new AltarModel.Leaf(PageWide, PageHigh, PageZ);
            Keep(leaf.front);
            Keep(leaf.back);
            leafFrontMaterial = NewMaterial("Leaf", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leafBackMaterial = NewMaterial("Leaf", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            leafFrontMaterial.color = leafBackMaterial.color = Color.white * 1.1f;
            leafFront = AutomapHologram.MeshChild("Leaf", book, leaf.front, leafFrontMaterial).transform;
            leafBack = AutomapHologram.MeshChild("Leaf", book, leaf.back, leafBackMaterial).transform;
        }

        // Its picture is ready to be shown
        static bool Painted(Stone s) { return s != null && !s.dirty && s.there && s.material.mainTexture != null; }

        // What the book is open at (a step), and whether that's changing: 0 while it lies still
        int frontShown;
        float frontAngle;

        // How far into making the spell a step is
        static int Order(int of) { return of == (int)SpellEffects.Step.Name ? 1 : of * 2; }

        void TurnPages(float dt)
        {
            if (leaf == null) MakeLeaf();
            bool turning = leafAt >= 0f;
            if (!turning && frontShown != spread)
            {
                frontAngle = 1f;
                inked = Mathf.MoveTowards(inked, 0f, dt / InkTime);
                if (inked <= 0f && Painted(pages[spread, 0]) && Painted(pages[spread, 1]))
                {
                    leafTo = spread;
                    leafAt = 0f;
                    turning = true;
                    bool on = Order(leafTo) > Order(frontShown);
                    leafFrontMaterial.mainTexture = pages[on ? frontShown : leafTo, 1].material.mainTexture;
                    leafBackMaterial.mainTexture = pages[on ? leafTo : frontShown, 0].material.mainTexture;
                    DaggerfallUI.Instance.PlayOneShot(SoundClips.PageTurn);
                }
            }
            else if (turning)
            {
                leafAt += dt / LeafTime;
                if (leafAt >= 1f)
                {
                    leafAt = -1f;
                    frontShown = leafTo;
                    turning = false;
                }
            }
            else
            {
                inked = Mathf.MoveTowards(inked, 1f, dt / InkTime);
                frontAngle = inked < 1f ? 1f : 0f;
            }
            if (leafFront.gameObject.activeSelf != turning)
            {
                leafFront.gameObject.SetActive(turning);
                leafBack.gameObject.SetActive(turning);
            }
            bool further = Order(leafTo) > Order(frontShown);
            if (turning) leaf.Turn(further ? Ease(leafAt) : 1f - Ease(leafAt));
            for (int of = 0; of < Spreads; of++)
                for (int side = 0; side < 2; side++)
                {
                    if (pages[of, side] == null) continue;
                    // (the graphics card can lose it)
                    if (pages[of, side].large != null && !pages[of, side].large.IsCreated())
                    {
                        pages[of, side].dirty = true;
                        pages[of, side].painted = 0;
                    }
                    // (while one goes over, the new page lies where it came from, the old one where it's going)
                    int shows = turning && side == (further ? 1 : 0) ? leafTo : frontShown;
                    pages[of, side].holder.localScale = Vector3.one * (of == shows ? 1f : 0f);
                }
            float out1 = Mathf.Max(0.001f, Ease(inked));
            foreach (Stone s in stones) if (s.front && s.on != null) s.holder.localScale = Vector3.one * out1;
        }
    }
}
