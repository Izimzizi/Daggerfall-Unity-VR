using System.Collections.Generic;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using UnityEngine;

namespace DFUVR
{
    // The altar while a spell is given an effect (SpellEffects). Choose: the schools of magic to the orb's left, the chosen
    // one's effects to its right, the chosen effect's kinds over it, and what it does on the book's left page.
    // Set: to either side a card with the numbers of a part of the effect (how long it lasts, its chance, its strength),
    // the chosen number gold, over a dial that sets it: a hand closed on it turns it, with its wrist or round it, and the
    // laser or a fingertip presses its left or right half or drags it round. Over the orb is what the effect comes to.
    partial class SpellAltar
    {
        // The step that's on, the pages the book is to be open at (the step's, or those the spell's name is written on), and
        // what changes with them besides the spell (SpellMakerState)
        int step, spread;
        int stepHash;
        const float EmergeTime = 0.3f, ReturnTime = 0.16f;

        protected override bool Here(Stone s) { return s.step == (s.front ? spread : step); }

        // It can be pointed at and pressed now
        protected override bool Usable(Stone s)
        {
            if (!s.there || !Here(s) || s.home != null && s.emerged < 1f) return false;
            if (s.front && (frontShown != s.step || frontAngle != 0f)) return false;
            return s.on == null || Usable(s.on);
        }

        DaggerfallListPickerWindow picker;
        DaggerfallEffectSettingsEditorWindow editor;

        void ReadStep()
        {
            object window = VRUIInput.TrackedUI.UserInterfaceManager.TopWindow;
            int now = (int)SpellEffects.StepOf(window);
            if (now != step) pending = null;
            step = now;
            spread = step == (int)SpellEffects.Step.None && SpellName.On ? (int)SpellEffects.Step.Name : step;
            stepHash = spread;
            if (step == (int)SpellEffects.Step.Choose)
            {
                picker = (DaggerfallListPickerWindow)window;
                SpellEffects.Load();
                PlaceChoices();
                unchecked { stepHash = SpellEffects.ChoosingHash * 7 + 1 + (PointedAt() != null ? 100003 * (1 + SpellEffects.Chosen.kinds.IndexOf(PointedAt())) : 0); }
            }
            else if (step == (int)SpellEffects.Step.Set)
            {
                editor = (DaggerfallEffectSettingsEditorWindow)window;
                if (!SpellEffects.Read(editor)) return;
                unchecked
                {
                    int h = (SpellEffects.effect.Key ?? "").GetHashCode() * 2 + (SpellEffects.IsNew ? 1 : 0);
                    if (h != settingShown)
                    {
                        settingShown = h;
                        PlaceDials();
                    }
                    foreach (int v in SpellEffects.values) h = h * 31 + v;
                    foreach (Dial d in dials) h = h * 31 + d.sets;
                    stepHash = h * 31 + SpellEffects.cost.GetHashCode();
                }
            }
            else if (step == (int)SpellEffects.Step.Icon)
                ReadIcons((SpellIconPickerWindow)window);
        }

        // ---- Writing in the air ----

        class Saying
        {
            public int step;
            public Transform t;
            public MeshFilter filter;
            public Color32 colour;
            public System.Func<string> text;
            public System.Func<Vector3> at;
            public string shown = "";
            public float grown;
        }

        readonly List<Saying> sayings = new List<Saying>();

        void Say(SpellEffects.Step of, Color32 colour, System.Func<string> text, System.Func<Vector3> at)
        {
            Transform t = AutomapHologram.MeshChild("Writing", altar, null, floatingLetters).transform;
            t.localScale = Vector3.one * 0.001f;
            sayings.Add(new Saying { step = (int)of, t = t, filter = t.GetComponent<MeshFilter>(), colour = colour, text = text, at = at });
        }

        void UpdateSayings(float dt)
        {
            foreach (Saying s in sayings)
            {
                bool here = s.step == step;
                if (here)
                {
                    string text = s.text();
                    if (text != s.shown)
                    {
                        s.shown = text;
                        if (s.filter.sharedMesh != null) Destroy(s.filter.sharedMesh);
                        s.filter.sharedMesh = null;
                        if (text.Length > 0)
                        {
                            var c = new PixelCanvas(PixelCanvas.Width(text) + 2, 9);
                            c.Write(1, 1, text, s.colour, PixelCanvas.Shadow);
                            s.filter.sharedMesh = AltarModel.Letters(c, HeadingPixel, 0.002f);
                        }
                    }
                    s.t.localPosition = s.at();
                    s.t.localRotation = Quaternion.LookRotation(s.t.localPosition, Vector3.up);
                }
                s.grown = Mathf.MoveTowards(s.grown, here ? 1f : 0f, dt / (here ? EmergeTime : ReturnTime));
                float size = Mathf.Min(Ease((grown - 0.75f) / 0.25f), Ease(s.grown));
                s.t.localScale = Vector3.one * Mathf.Max(0.001f, size);
                if (s.t.gameObject.activeSelf != size > 0f) s.t.gameObject.SetActive(size > 0f);
            }
        }

        void MakeSteps()
        {
            MakeChoices();
            MakeDials();
        }

        // ---- Choose ----

        const int ChoiceHeight = 17, SchoolPlaces = 7, GroupPlaces = 8, KindPlaces = 12, SchoolWidth = 88, GroupWidth = 112, KindWidth = 70, KindsAcross = 3;
        const float KindGap = 0.036f, GroupGap = 0.034f;

        readonly Stone[] schoolStones = new Stone[SchoolPlaces], groupStones = new Stone[GroupPlaces], kindStones = new Stone[KindPlaces];
        readonly int[] groupOf = new int[GroupPlaces], kindOf = new int[KindPlaces];
        Stone onlyKind;
        int groupCount, kindCount;

        void MakeChoices()
        {
            const int Choose = (int)SpellEffects.Step.Choose;
            for (int k = 0; k < SchoolPlaces; k++)
            {
                int i = k;
                schoolStones[i] = Choice("School " + i, SchoolWidth, true, () => i < SpellEffects.schools.Count ? SpellEffects.schools[i].name : null, () => i == SpellEffects.school, () => SpellEffects.ChooseSchool(i));
            }
            for (int k = 0; k < GroupPlaces; k++)
            {
                int i = k;
                groupStones[i] = Choice("Kind of Effect " + i, GroupWidth, false,
                    () => i >= groupCount ? null : groupOf[i] < 0 ? "MORE..." : SpellEffects.ChosenSchool.groups[groupOf[i]].name,
                    () => i < groupCount && groupOf[i] >= 0 && groupOf[i] == SpellEffects.group,
                    () => { if (groupOf[i] < 0) SpellEffects.MoreGroups(GroupPlaces); else SpellEffects.ChooseGroup(groupOf[i]); });
                groupStones[i].anew = () => SpellEffects.school * 100 + groupOf[i] + 1;
            }
            for (int k = 0; k < KindPlaces; k++)
            {
                int i = k;
                kindStones[i] = Choice("Choice " + i, KindWidth, true,
                    () => i >= kindCount || SpellEffects.Chosen.Single ? null : kindOf[i] < 0 ? "MORE..." : SpellEffects.Chosen.kinds[kindOf[i]].name, null,
                    () => { if (kindOf[i] < 0) SpellEffects.MoreKinds(KindPlaces); else SpellEffects.Take(window, picker, SpellEffects.Chosen.kinds[kindOf[i]].effect); });
                kindStones[i].anew = () => SpellEffects.ChoosingHash;
            }
            onlyKind = Choice("Only Choice", 100, true, () => SpellEffects.Chosen != null && SpellEffects.Chosen.Single ? "ADD THIS EFFECT" : null, null,
                () => SpellEffects.Take(window, picker, SpellEffects.Chosen.kinds[0].effect));
            onlyKind.anew = () => SpellEffects.ChoosingHash;

            Say(SpellEffects.Step.Choose, PixelCanvas.Yellow, () => "SCHOOL", () => Over(schoolStones[0]));
            Say(SpellEffects.Step.Choose, PixelCanvas.Yellow, () => "EFFECT", () => Over(groupStones[0]));
            Say(SpellEffects.Step.Choose, PixelCanvas.Yellow, () => SpellEffects.Chosen == null ? "ADD AN EFFECT" : SpellEffects.Chosen.name.ToUpperInvariant() + (SpellEffects.Chosen.Single ? "" : ": WHICH ONE?"),
                () => SpellEffects.Chosen == null ? OnCylinder(0f, OrbAt.y + 0.12f, EffectsAround) : Over(SpellEffects.Chosen.Single ? onlyKind : kindStones[0], 0f));

            MakeChoosePages();
            foreach (Stone s in stones)
                if (s.step == Choose && s.home != null) s.home = OrbAt;
        }

        // A choice in the air, there while it has a name
        Stone Choice(string id, int width, bool centred, System.Func<string> text, System.Func<bool> chosen, System.Action press)
        {
            Stone s = Floating(id, width, ChoiceHeight, OrbAt, () =>
            {
                string says = text();
                if (says == null) return null;
                var c = new PixelCanvas(width, ChoiceHeight, 41 * stones.Count, 23 * width);
                BookArt.Choice(c, says, chosen != null && chosen(), centred, Seed(id));
                return c;
            }, press, false);
            s.step = (int)SpellEffects.Step.Choose;
            s.swing = 0.25f;
            s.chosen = chosen;
            s.key = () =>
            {
                string says = text();
                return says == null ? 0 : says.GetHashCode() * 2 + (chosen != null && chosen() ? 1 : 0);
            };
            return s;
        }

        // Just over a stone in the air, or over the middle of the top row at another azimuth
        static Vector3 Over(Stone s, float? azimuth = null)
        {
            Vector3 home = s.home.Value;
            if (azimuth.HasValue) home = OnCylinder(azimuth.Value, home.y, new Vector2(home.x, home.z).magnitude);
            return home + Vector3.up * 0.033f;
        }

        // Where the ones there are now go
        void PlaceChoices()
        {
            List<int> groups = SpellEffects.Groups(GroupPlaces), kinds = SpellEffects.Kinds(KindPlaces);
            groupCount = groups.Count;
            kindCount = kinds.Count;
            for (int i = 0; i < groupCount; i++) groupOf[i] = groups[i];
            for (int i = 0; i < kindCount; i++) kindOf[i] = kinds[i];

            float kindAt = Degrees(KindWidth * Pixel + 0.008f, EffectsAround), middle = kindAt * KindsAcross / 2f + Degrees(0.04f);
            float schoolAt = middle + Degrees(SchoolWidth * Pixel) / 2f, groupAt = middle + Degrees(GroupWidth * Pixel) / 2f;
            Column(schoolStones, SpellEffects.schools.Count, -schoolAt, RowGap);
            Column(groupStones, groupCount, groupAt, GroupGap);
            // The kinds in rows over the orb, the last one's in its middle
            int rows = (kindCount + KindsAcross - 1) / KindsAcross;
            float low = OrbAt.y + orbSizes[3] + 0.03f;
            for (int i = 0; i < kindCount; i++)
            {
                int row = i / KindsAcross, across = Mathf.Min(KindsAcross, kindCount - row * KindsAcross);
                kindStones[i].home = OnCylinder((i % KindsAcross - (across - 1) / 2f) * kindAt, low + (rows - 1 - row) * KindGap, EffectsAround);
            }
            onlyKind.home = OnCylinder(0f, low, EffectsAround);
        }

        static void Column(Stone[] of, int count, float azimuth, float gap)
        {
            for (int i = 0; i < of.Length; i++)
            {
                float from = Mathf.Min(i, count) - (count - 1) / 2f;
                of[i].home = OnCylinder(azimuth - Mathf.Sign(azimuth) * Mathf.Min(3.5f, 0.35f * from * from), OrbAt.y - from * gap);
            }
        }

        // The kind whose stone is pointed at, to say what that one does
        SpellEffects.Kind PointedAt()
        {
            if (SpellEffects.Chosen == null || SpellEffects.Chosen.Single) return null;
            for (int i = 0; i < kindCount; i++)
                if (kindStones[i].there && kindOf[i] >= 0 && kindOf[i] < SpellEffects.Chosen.kinds.Count && (laserStone == kindStones[i] || kindStones[i].finger >= 0)) return SpellEffects.Chosen.kinds[kindOf[i]];
            return null;
        }

        // ---- Set ----

        // A part's card: its name and its numbers, on slips that choose which one the dial sets
        const int BoardWidth = 112, BoardHeight = 74, RowAt = 16, RowHeight = 19, NumberHeight = 16;
        // The dial under it: its size, and how far it's turned for one more
        const float DialRadius = 0.058f, FaceRadius = 0.0385f, StepAngle = 12f;
        const float BoardAt = 0.052f, DialGap = 0.012f, BesideOrb = 31f, Beyond = 64f;
        // A hand closed this near its middle takes hold of it
        const float GrabReach = 0.095f, NumberPixel = 0.0026f;

        class Dial
        {
            public int part;
            public Stone board, face;
            public Transform ring;
            // The number in its middle, larger than the rest of the writing
            public MeshFilter number;
            public string numberShown;
            // Which of the effect's numbers it sets
            public int sets;
            public float angle, rest, speed;
            // The hand closed on it: how that was last, and how far it has turned by its wrist and by going round
            public int held = -1;
            public Quaternion lastTurn;
            public Vector2 lastPlace;
            public float byWrist, byWay, taken;
            // What presses it: a hand's fingertip, 2 the laser
            public int presser = -1;
            public Vector2 start, last;
            public bool dragged;
            public int side, repeats;
            public float nextAt, tipped;
            public readonly float[] lastDepth = { 1f, 1f };
        }

        readonly Dial[] dials = new Dial[SpellEffects.Parts];
        int settingShown;
        readonly bool[] fistWas = new bool[2];

        static RectInt NumberKey(int column, int row) { return new RectInt(column == 0 ? 38 : 80, RowAt + RowHeight * row, 26, NumberHeight); }

        // The numbers of a part by where they are on its stone: column, row
        static Vector2Int[] PlacesOf(int part)
        {
            return part < 2 ? new[] { new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(0, 2) }
                : new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1), new Vector2Int(0, 2) };
        }

        void MakeDials()
        {
            for (int k = 0; k < SpellEffects.Parts; k++)
            {
                int part = k, first = SpellEffects.PartFirst[k];
                var d = new Dial { part = part, sets = first };
                dials[k] = d;
                Vector2Int[] places = PlacesOf(part);
                System.Func<PixelCanvas> paint = () =>
                {
                    if (!SpellEffects.has[part]) return null;
                    var c = new PixelCanvas(BoardWidth, BoardHeight, 90 * part, 30);
                    BookArt.Card(c, Seed(SpellEffects.PartNames[part]));
                    BookArt.Centred(c, BoardWidth / 2, 6, BookArt.Said(SpellEffects.PartNames[part]), BookArt.Red);
                    System.Action<int, int, string> write = (x, y, text) => c.Inscribe(x, y, text, BookArt.Ink);
                    int up = (NumberHeight - PixelCanvas.Capital) / 2, every = first + (part == 2 ? 4 : 2);
                    int[] rows = { RowAt + up, RowAt + RowHeight + up, RowAt + 2 * RowHeight + up };
                    write(6, rows[1], "plus");
                    write(6, rows[2], "every");
                    write(70, rows[2], SpellEffects.values[every] == 1 ? "level" : "levels");
                    if (part == 0) write(70, rows[0], SpellEffects.values[first] == 1 ? "round" : "rounds");
                    if (part == 0) write(70, rows[1], SpellEffects.values[first + 1] == 1 ? "round" : "rounds");
                    for (int row = 0; row < 2 && part > 0; row++)
                        if (part == 1) write(70, rows[row], "%");
                        else write(72 - PixelCanvas.Width("to") / 2, rows[row], "to");
                    return c;
                };
                d.board = Card(altar, SpellEffects.PartNames[part], BoardWidth, BoardHeight, paint);
                Fly(d.board);
                d.board.key = () => !SpellEffects.has[part] ? 0 : 1 + (SpellEffects.values[first] == 1 ? 1 : 0) + (SpellEffects.values[first + 1] == 1 ? 2 : 0) + (SpellEffects.values[first + (part == 2 ? 4 : 2)] == 1 ? 4 : 0);
                d.board.chosen = () => true;
                for (int n = 0; n < places.Length; n++)
                {
                    int index = first + n;
                    RectInt at = NumberKey(places[n].x, places[n].y);
                    System.Action set = () => d.sets = index;
                    Stone key = Slip(d.board, "Number " + index, at, (c, r) => BookArt.SlipChoice(c, r, SpellEffects.values[index].ToString(), d.sets == index, true), set, false);
                    key.key = () => SpellEffects.values[index] * 2 + (d.sets == index ? 1 : 0);
                    key.material.color = Color.white * FloatingLight;
                    key.letters.GetComponent<MeshRenderer>().sharedMaterial = floatingLetters;
                }

                int across = Mathf.RoundToInt(2f * DialRadius / Pixel);
                d.face = new Stone { w = across, h = across, round = true, plain = true };
                d.face.holder = Child("Dial " + part, altar);
                d.face.material = NewMaterial("Dial " + part, VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
                d.face.material.mainTexture = stoneMaterial.mainTexture;
                Material rim = NewMaterial("Dial Rim " + part, VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
                rim.mainTexture = stoneMaterial.mainTexture;
                rim.color = Brass;
                const float Under = 0.012f;
                d.face.body = AutomapHologram.MeshChild("Face", d.face.holder, Keep(AltarModel.Round(30, new[]
                {
                    new Vector2(0f, 0f), new Vector2(FaceRadius - 0.0016f, 0f), new Vector2(FaceRadius, -0.0014f), new Vector2(FaceRadius, -Under), new Vector2(0f, -Under),
                }, new[] { 0.1f, 0.1f, 0.1f, 0f, 0f })), d.face.material).transform;
                d.ring = AutomapHologram.MeshChild("Ring", d.face.body, Keep(AltarModel.Ring(FaceRadius + 0.001f, DialRadius, 0.006f, 0.0032f, Under, 15)), rim).transform;
                d.face.letters = AutomapHologram.MeshChild("Writing", d.face.body, null, letterMaterial).GetComponent<MeshFilter>();
                d.face.paint = () =>
                {
                    if (!SpellEffects.has[part]) return null;
                    var c = new PixelCanvas(47, 15);
                    c.Sign(new RectInt(0, 1, 13, 13), false, BookArt.Red, PixelCanvas.Shadow);
                    c.Sign(new RectInt(34, 1, 13, 13), true, BookArt.Red, PixelCanvas.Shadow);
                    return c;
                };
                d.face.key = () => SpellEffects.has[part] ? 1 : 0;
                d.number = AutomapHologram.MeshChild("Number", d.face.body, null, floatingLetters).GetComponent<MeshFilter>();
                stones.Add(d.face);
                Fly(d.face);
                d.face.material.color = Vellum;
            }

            Say(SpellEffects.Step.Set, PixelCanvas.Yellow, () => PixelCanvas.Fit(SpellEffects.Name, 200), () => OnCylinder(0f, OrbAt.y + 0.158f));
            Say(SpellEffects.Step.Set, PixelCanvas.Grey, () => "CAST BY YOU, AT LEVEL " + SpellEffects.CasterLevel + ":", () => OnCylinder(0f, OrbAt.y + 0.132f));
            Say(SpellEffects.Step.Set, PixelCanvas.White, () => Comes(0), () => OnCylinder(0f, OrbAt.y + 0.114f));
            Say(SpellEffects.Step.Set, PixelCanvas.White, () => Comes(1), () => OnCylinder(0f, OrbAt.y + 0.096f));

            MakeSetPages();
        }

        // What it comes to, in two lines when it's long
        static string Comes(int line)
        {
            string[] lines = PixelCanvas.Wrap(SpellEffects.Comes(SpellEffects.CasterLevel).ToUpperInvariant(), 190, 2);
            return line < lines.Length ? lines[line] : "";
        }

        // One of Set's in the air
        void Fly(Stone s)
        {
            s.home = OrbAt;
            s.step = (int)SpellEffects.Step.Set;
            s.material.color = Color.white * FloatingLight;
            if (s.letters != null) s.letters.GetComponent<MeshRenderer>().sharedMaterial = floatingLetters;
        }

        // Those the effect has, one to either side of the orb (a single one on the main hand's side, a third, which only mods'
        // effects have, further round), each at its first number
        void PlaceDials()
        {
            var there = new List<Dial>();
            foreach (Dial d in dials)
            {
                d.sets = SpellEffects.PartFirst[d.part];
                d.angle = d.rest = 0f;
                d.held = d.presser = -1;
                if (SpellEffects.has[d.part]) there.Add(d);
            }
            float main = VRControls.Dominant == VRHand.Left ? -BesideOrb : BesideOrb;
            float[] at = there.Count == 1 ? new[] { main } : new[] { -BesideOrb, BesideOrb, Beyond };
            for (int i = 0; i < there.Count; i++)
            {
                there[i].board.home = OnCylinder(at[i], OrbAt.y + BoardAt);
                there[i].face.home = OnCylinder(at[i], OrbAt.y + BoardAt - BoardHeight * Pixel / 2f - DialGap - DialRadius);
            }
        }

        // ---- Turning them ----

        // This hand has hold of a dial or the wheel of icons, or is writing the spell's name (it has no laser, and doesn't
        // poke with grip held)
        internal static bool HandOn(VRHand hand)
        {
            if (instance == null || instance.grown < 1f) return false;
            foreach (Dial d in instance.dials) if (d != null && d.held == (int)hand) return true;
            Vector3 tip;
            return instance.wheelBy == 3 + (int)hand || instance.wheelBy == 5 + (int)hand
                || instance.spread == (int)SpellEffects.Step.Name && HandSkeleton.TryGetFingertip(hand, out tip) && AutoPoints(hand, tip);
        }

        // It's about to: by the wheel, which an open hand takes too, or by a dial with its grip held
        bool Reaching(VRHand hand)
        {
            if (step == (int)SpellEffects.Step.Icon) return NearWheel(hand);
            if (step != (int)SpellEffects.Step.Set || !VRControls.Grip(hand)) return false;
            foreach (Dial d in dials) if (Usable(d.face) && PalmFrom(d, hand).magnitude < GrabReach) return true;
            return false;
        }

        // The palm in the dial's space
        Vector3 PalmFrom(Dial d, VRHand hand) { return d.face.holder.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand)); }

        void UpdateDials(bool use, float dt)
        {
            foreach (Dial d in dials)
            {
                bool usable = use && step == (int)SpellEffects.Step.Set && Usable(d.face);
                UpdateHold(d, usable, dt);
                UpdatePresser(d, usable && d.held < 0, dt);
                d.ring.localRotation = Quaternion.Euler(0f, 0f, -d.angle);
                string says = step == (int)SpellEffects.Step.Set && d.face.there ? SpellEffects.values[d.sets].ToString() : d.numberShown;
                if (says != d.numberShown)
                {
                    d.numberShown = says;
                    var c = new PixelCanvas(PixelCanvas.Width(says), PixelCanvas.Capital);
                    c.Write(0, 0, says, BookArt.Ink, PixelCanvas.Shadow);
                    if (d.number.sharedMesh != null) Destroy(d.number.sharedMesh);
                    d.number.sharedMesh = AltarModel.Letters(c, NumberPixel, LetterHeight);
                }
                // Pressed, it tips to that side
                d.tipped = Mathf.MoveTowards(d.tipped, d.presser >= 0 && !d.dragged ? d.side : 0f, dt / 0.06f);
                d.face.body.localRotation = Quaternion.Euler(0f, -4f * d.tipped, 0f);
            }
            for (int h = 0; h < 2; h++) fistWas[h] = AutomapVR.FistClosed((VRHand)h);
        }

        void UpdateHold(Dial d, bool usable, float dt)
        {
            if (d.held >= 0 && (!usable || !AutomapVR.FistClosed((VRHand)d.held))) d.held = -1;
            if (!usable) return;
            if (d.held < 0)
            {
                for (int h = 0; h < 2 && d.held < 0; h++)
                {
                    if (fistWas[h] || !AutomapVR.FistClosed((VRHand)h) || HandOn((VRHand)h) || HandSkeleton.Tracked((VRHand)h) == null || PalmFrom(d, (VRHand)h).magnitude > GrabReach) continue;
                    d.held = h;
                    d.presser = -1;
                    d.byWrist = d.byWay = d.taken = 0f;
                    d.speed = 0f;
                    HandAt(d, out d.lastTurn, out d.lastPlace);
                    VRControls.Haptic((VRHand)h, 0.03f, 0.5f);
                }
                return;
            }
            // By the wrist, or by going round the dial, whichever turns it further
            Quaternion turn;
            Vector2 place;
            HandAt(d, out turn, out place);
            Quaternion by = turn * Quaternion.Inverse(d.lastTurn);
            d.byWrist += Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(by.z, by.w) * Mathf.Rad2Deg);
            if (place.magnitude > 0.03f && d.lastPlace.magnitude > 0.03f) d.byWay += Vector2.SignedAngle(d.lastPlace, place);
            d.lastTurn = turn;
            d.lastPlace = place;
            float now = Mathf.Abs(d.byWrist) > Mathf.Abs(d.byWay) ? d.byWrist : d.byWay;
            // (the dial's own z goes away from the player, so clockwise is the other way round)
            Turn(d, d.taken - now, dt, (VRHand)d.held);
            d.taken = now;
        }

        // The hand in the dial's space: how it's turned, and where its palm is beside the dial's middle
        void HandAt(Dial d, out Quaternion turn, out Vector2 place)
        {
            Transform hand = HandSkeleton.Tracked((VRHand)d.held);
            turn = hand != null ? Quaternion.Inverse(d.face.holder.rotation) * hand.rotation : d.lastTurn;
            place = PalmFrom(d, (VRHand)d.held);
        }

        // So many degrees clockwise: a number more for each StepAngle, more of them when it's turned fast
        void Turn(Dial d, float degrees, float dt, VRHand hand)
        {
            d.angle = Mathf.Repeat(d.angle + degrees, 360f);
            d.speed = Mathf.Lerp(d.speed, Mathf.Abs(degrees) / Mathf.Max(dt, 0.001f), 1f - Mathf.Exp(-dt / 0.06f));
            d.rest += degrees * Mathf.Lerp(1f, 4f, Mathf.InverseLerp(160f, 520f, d.speed));
            int steps = (int)(d.rest / StepAngle);
            if (steps == 0) return;
            d.rest -= steps * StepAngle;
            if (SpellEffects.Change(editor, d.sets, steps)) VRControls.Haptic(hand, 0.008f, 0.35f);
        }

        // A fingertip or the laser on it: a press on its right half is one more, on its left one less, held it goes on, and
        // moved round it turns the dial
        void UpdatePresser(Dial d, bool usable, float dt)
        {
            Vector2 at = Vector2.zero;
            bool on = false, wasPressed = d.presser >= 0;
            for (int h = 0; h < 2; h++)
            {
                Vector3 tip;
                if (!usable || !TryGetTip(h, -d.face.holder.forward, out tip))
                {
                    d.lastDepth[h] = 1f;
                    continue;
                }
                tip = d.face.holder.InverseTransformPoint(tip);
                float from = new Vector2(tip.x, tip.y).magnitude;
                if (d.presser == h) on = tip.z >= 0f && tip.z < LetThrough && from < DialRadius + 0.03f;
                else if (d.presser < 0 && d.lastDepth[h] < 0f && tip.z >= 0f && from < DialRadius)
                {
                    d.presser = h;
                    on = true;
                }
                d.lastDepth[h] = tip.z;
                if (d.presser == h) at = tip;
            }
            VRHand active = VRUIInput.ActiveHand;
            bool held = MenuLaser.PressHeld(active);
            if (usable && d.presser < 0 && laserStone == d.face && MenuLaser.PressDown(active)) d.presser = 2;
            if (usable && d.presser == 2 && VRUIInput.Aim != null)
            {
                Transform aim = VRUIInput.Aim;
                Vector3 o = d.face.holder.InverseTransformPoint(aim.position), way = d.face.holder.InverseTransformDirection(aim.forward);
                on = held && way.z > 0.05f;
                if (on) at = o - way * (o.z / way.z);
            }
            if (d.presser < 0) return;
            VRHand hand = d.presser == 2 ? active : (VRHand)d.presser;
            if (!wasPressed)
            {
                d.start = d.last = at;
                d.dragged = false;
                d.side = at.x < 0f ? -1 : 1;
                d.repeats = 0;
                d.nextAt = Time.unscaledTime + 0.4f;
                d.speed = 0f;
                VRControls.Haptic(hand, 0.02f, 0.4f);
                return;
            }
            if (!usable || !on)
            {
                if (usable && !d.dragged && d.repeats == 0) Press(d, hand);
                d.presser = -1;
                return;
            }
            if (!d.dragged && d.repeats == 0 && (at - d.start).magnitude > 0.008f && d.start.magnitude > 0.016f) d.dragged = true;
            if (d.dragged)
            {
                if (at.magnitude > 0.01f && d.last.magnitude > 0.01f) Turn(d, -Vector2.SignedAngle(d.last, at), dt, hand);
            }
            else if (Time.unscaledTime >= d.nextAt)
            {
                d.nextAt = Time.unscaledTime + 0.08f;
                d.repeats++;
                Press(d, hand);
            }
            d.last = at;
        }

        void Press(Dial d, VRHand hand)
        {
            int by = SpellEffects.Stride(SpellEffects.values[d.sets], d.side, d.repeats);
            if (!SpellEffects.Change(editor, d.sets, by)) return;
            SpellEffects.values[d.sets] += by;
            d.angle = Mathf.Repeat(d.angle + d.side * StepAngle, 360f);
            VRControls.Haptic(hand, 0.01f, 0.35f);
            if (d.repeats == 0) SpellEffects.Click();
        }
    }
}
