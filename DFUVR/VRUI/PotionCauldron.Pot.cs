using DaggerfallWorkshop;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // The pot: its iron, the brew that takes its colour from what's in it, bubbles, splashes, smoke, sparks, the fire under
    // it, and carrying it by its rings.
    partial class PotionCauldron
    {
        static readonly Color Iron = new Color(0.46f, 0.46f, 0.52f), Murk = new Color(0.27f, 0.36f, 0.10f), Spent = new Color(0.36f, 0.35f, 0.33f), Amber = new Color(1f, 0.52f, 0.14f), Golden = new Color(1f, 0.8f, 0.3f);

        // Where the pot belongs, in the space it shares with `room` (upright, turned by its own yaw)
        Vector3 potAt;
        float potYaw;
        // The brew's face, from the pot
        Transform brew, brewHalo, fireHalo, ladle;
        Material ladleWood, brewMaterial, bubbleMaterial, dropMaterial, smokeMaterial, sparkMaterial, emberMaterial, brewHaloMaterial, fireHaloMaterial, shaftMaterial;
        Color colour = Murk;
        // How far it has gone round, how fast (degrees a second), and how much brighter it is for a recipe that's ready
        float brewTurn, brewSpeed, readyLight, spentFor;

        void MakePot()
        {
            iron = NewMaterial("Iron", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            iron.mainTexture = stoneMaterial.mainTexture;
            iron.color = Iron;
            AutomapHologram.MeshChild("Iron", pot, Keep(CauldronModel.Pot()), iron);

            brewMaterial = NewMaterial("Brew", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            brewMaterial.mainTexture = Keep(CauldronModel.Swirl());
            brew = Child("Brew", pot);
            brew.localPosition = Vector3.down * CauldronModel.BrewDown;
            brewDisc = AutomapHologram.MeshChild("Face", brew, Keep(CauldronModel.Brew()), brewMaterial).transform;
            bubbleMaterial = Plain("Bubbles", false);
            bubbles = new CauldronModel.Balls(Bubbles, true);
            AutomapHologram.MeshChild("Bubbles", brew, Keep(bubbles.mesh), bubbleMaterial);
            dropMaterial = Plain("Drops", false);
            drops = new AltarModel.Sparks(Drops);
            AutomapHologram.MeshChild("Drops", brew, Keep(drops.mesh), dropMaterial);
            smokeMaterial = Plain("Smoke", false);
            smokeMaterial.mainTexture = brewMaterial.mainTexture;
            smoke = new CauldronModel.Balls(Puffs, false);
            smokeThing = AutomapHologram.MeshChild("Smoke", brew, Keep(smoke.mesh), smokeMaterial);
            smokeThing.SetActive(false);
            sparkMaterial = Plain("Sparks", true);
            sparks = new AltarModel.Sparks(Sparks);
            AutomapHologram.MeshChild("Sparks", brew, Keep(sparks.mesh), sparkMaterial);

            Mesh halo = Keep(AltarModel.Halo());
            brewHaloMaterial = Light("Brew Halo", 2997, 0.1f);
            brewHalo = AutomapHologram.MeshChild("Halo", pot, halo, brewHaloMaterial).transform;
            shaftMaterial = Light("Shaft", 2999, 0.28f);
            var shaft = new ConsoleModel.Light();
            shaft.Reach(Vector3.up * 0.012f, Vector3.right * CauldronModel.Rim * 0.95f, Vector3.forward * CauldronModel.Rim * 0.95f, Vector3.up * 0.24f, Vector3.right * 0.09f, Vector3.forward * 0.09f);
            AutomapHologram.MeshChild("Shaft", brew, Keep(shaft.mesh), shaftMaterial);
            fireHaloMaterial = Light("Fire Halo", 2989, 0.1f);
            fireHalo = AutomapHologram.MeshChild("Fire Halo", pot, halo, fireHaloMaterial).transform;
            MakeFire();

            ladleWood = NewMaterial("Ladle", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            ladleWood.mainTexture = wood.mainTexture;
            ladle = AutomapHologram.MeshChild("Ladle", pot, Keep(CauldronModel.Ladle()), ladleWood).transform;
            RestLadle(out ladleWasAt, out ladleWasTurned);
            ladle.localPosition = ladleWasAt;
            ladle.localRotation = ladleWasTurned;
        }

        Material Plain(string name, bool bright)
        {
            Material m = NewMaterial(name, VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            m.mainTexture = Texture2D.whiteTexture;
            if (bright) m.SetFloat("_Bright", 1f);
            return m;
        }

        Material Light(string name, int queue, float streaks)
        {
            Material m = NewMaterial(name, VRShaders.HologramBeam, queue);
            m.SetFloat("_Streaks", streaks);
            return m;
        }

        // ---- Fire ----

        const int FlameArchive = 210, FlameRecord = 1, Embers = 46, Fires = 6;
        const float FlameSpeed = 9f;
        CauldronModel.Art[] flames;
        Material[] flameMaterials;
        readonly MeshFilter[] fires = new MeshFilter[Fires];
        readonly int[] flameShown = new int[Fires];
        AltarModel.Sparks embers;

        void MakeFire()
        {
            flames = new CauldronModel.Art[Mathf.Min(8, CauldronModel.Frames(FlameArchive, FlameRecord))];
            flameMaterials = new Material[flames.Length];
            for (int i = 0; i < flames.Length; i++)
            {
                flames[i] = CauldronModel.Flame(FlameArchive, FlameRecord, i);
                flameMaterials[i] = Keep(new Material(flames[i].material) { color = Color.white * 1.95f });
            }
            // A ring of them within one of stones, licking up the pot's belly
            for (int i = 0; i < Fires; i++)
            {
                fires[i] = AutomapHologram.MeshChild("Flame", pot, null, flameMaterials[0]).GetComponent<MeshFilter>();
                fires[i].transform.localRotation = Quaternion.Euler(0f, i * 360f / Fires + 180f, 0f) * Quaternion.Euler(-14f, 0f, 0f);
                flameShown[i] = -1;
            }
            Material stones = NewMaterial("Hearth", VRShaders.ConsoleStone, StoneBlock.OpaqueQueue);
            stones.mainTexture = stoneMaterial.mainTexture;
            stones.color = new Color(0.62f, 0.55f, 0.5f);
            AutomapHologram.MeshChild("Hearth", pot, Keep(CauldronModel.Hearth()), stones).transform.localPosition = Vector3.down * CauldronModel.FireDown;
            emberMaterial = Plain("Embers", true);
            embers = new AltarModel.Sparks(Embers);
            AutomapHologram.MeshChild("Embers", pot, Keep(embers.mesh), emberMaterial);
        }

        void UpdateFire()
        {
            float scale = CauldronModel.FireHigh / Mathf.Max(1, flames[0].h);
            for (int i = 0; i < Fires; i++)
            {
                // (each at a time of its own)
                int frame = (int)(clock * FlameSpeed + i * 1.7f) % flames.Length;
                if (frame == flameShown[i]) continue;
                flameShown[i] = frame;
                CauldronModel.Art a = flames[frame];
                fires[i].sharedMesh = a.mesh;
                fires[i].GetComponent<MeshRenderer>().sharedMaterial = flameMaterials[frame];
                fires[i].transform.localScale = Vector3.one * scale;
                fires[i].transform.localPosition = CauldronModel.Around(i * 360f / Fires, CauldronModel.FireRing, a.h * scale / 2f - CauldronModel.FireDown);
            }
            float flicker = 0.85f + 0.3f * Mathf.PerlinNoise(clock * 5f, 3f);
            SetLight(fireHaloMaterial, Amber, 0.62f * flicker);
            Behind(fireHalo, Vector3.down * (CauldronModel.FireDown - 0.08f), 0.32f * (0.95f + 0.1f * flicker));
            emberMaterial.color = Color.Lerp(Amber, Color.white, 0.25f) * 1.15f;
            for (int i = 0; i < Embers; i++)
            {
                float own = Mathf.Repeat(i * 0.618f, 1f), up = Mathf.Repeat(clock * (0.35f + 0.3f * own) + i * 0.377f, 1f), angle = own * 6.28f + i * 1.7f + up * 1.4f, out1 = 0.05f + 0.13f * up * (0.6f + 0.6f * own);
                embers.Set(i, new Vector3(Mathf.Sin(angle) * out1, 0.05f - CauldronModel.FireDown + up * 0.19f, Mathf.Cos(angle) * out1), 0.0026f * (1.05f - up) * (0.6f + 0.6f * own));
            }
            embers.Done();
        }

        // ---- Brew ----

        const int Bubbles = 30, Drops = 48, Puffs = 16, Sparks = 60;
        Transform brewDisc;
        CauldronModel.Balls bubbles, smoke;
        AltarModel.Sparks drops, sparks;
        GameObject smokeThing;
        // Drops thrown up by what falls in (the brew's space)
        readonly Vector3[] dropAt = new Vector3[Drops], dropSpeed = new Vector3[Drops];
        readonly float[] dropSize = new float[Drops];
        int nextDrop;
        bool dropsFly;
        // How long ago it came to nothing
        float smoked = 10f;

        void Splash(Vector3 at, float much)
        {
            int count = Mathf.Min(Drops / 2, (int)(14 * much));
            for (int i = 0; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f, out1 = 0.15f + 0.35f * Random.value;
                dropAt[nextDrop] = new Vector3(at.x, 0.002f, at.z);
                dropSpeed[nextDrop] = new Vector3(Mathf.Sin(a) * out1, (0.55f + 0.75f * Random.value) * Mathf.Sqrt(much), Mathf.Cos(a) * out1) * 0.9f;
                dropSize[nextDrop] = 0.0018f + 0.0022f * Random.value;
                nextDrop = (nextDrop + 1) % Drops;
            }
            dropsFly = true;
        }

        void UpdateDrops(float dt)
        {
            if (!dropsFly) return;
            dropsFly = false;
            for (int i = 0; i < Drops; i++)
            {
                if (dropSize[i] > 0f)
                {
                    dropSpeed[i] += Vector3.down * 5.5f * dt;
                    dropAt[i] += dropSpeed[i] * dt;
                    // (back into the brew, or past the rim and gone)
                    if (dropAt[i].y < 0f && dropSpeed[i].y < 0f) dropSize[i] = 0f;
                    else dropsFly = true;
                }
                drops.Set(i, dropAt[i], dropSize[i]);
            }
            drops.Done();
        }

        static float Own(int i, float cycle) { return Mathf.Repeat(Mathf.Sin(i * 12.9898f + cycle * 78.233f) * 43758.55f, 1f); }

        // What the brew's colour comes to: what's in it, over a murky green
        Color Mixed()
        {
            if (spentFor > 0f) return Spent;
            Vector3 sum = new Vector3(Murk.r, Murk.g, Murk.b) * (state.pot.Count == 0 ? 1f : 0.35f);
            float weight = state.pot.Count == 0 ? 1f : 0.35f;
            foreach (Afloat f in floating)
            {
                if (f.gone > 0f) continue;
                Color c = f.kind.Art.colour;
                sum += new Vector3(c.r, c.g, c.b);
                weight += 1f;
            }
            sum /= weight;
            // As strong a colour as it has in it, at one brightness
            float h, s, v;
            Color.RGBToHSV(new Color(sum.x, sum.y, sum.z), out h, out s, out v);
            return Color.HSVToRGB(h, Mathf.Clamp(s * 1.5f, 0.25f, 0.9f), Mathf.Clamp(v * 1.1f, 0.42f, 0.72f));
        }

        void UpdatePot(float dt)
        {
            Clock();
            float e = Ease(grown), up = Ease((grown - 0.35f) / 0.65f);
            Quaternion turn = Quaternion.Euler(0f, potYaw, 0f);
            pot.localPosition = Vector3.Lerp(room.localPosition + room.localRotation * new Vector3(0f, -0.55f, 0.1f), potAt, e);
            pot.localRotation = turn;
            pot.localScale = Vector3.one * Mathf.Lerp(0.12f, 1f, e);

            spentFor = Mathf.Max(0f, spentFor - dt);
            readyLight = Mathf.MoveTowards(readyLight, state.ready != null || bottle == Bottle.Rising || bottle == Bottle.There ? 1f : 0f, dt * 2f);
            colour = Color.Lerp(colour, Mixed(), 1f - Mathf.Exp(-dt * 3.2f));
            float pulse = readyLight * (0.75f + 0.25f * Mathf.Sin(clock * 3.4f));
            brewSpeed = Mathf.Lerp(brewSpeed, 9f, 1f - Mathf.Exp(-dt * 0.9f));
            brewTurn = Mathf.Repeat(brewTurn + brewSpeed * dt, 360f);
            brewDisc.localRotation = Quaternion.Euler(0f, brewTurn, 0f);
            brewMaterial.color = colour * CauldronModel.Lightest * (0.95f + 0.25f * pulse);
            brewMaterial.SetColor("_Glow", colour * (0.32f + 0.35f * pulse));
            iron.SetColor("_Glow", colour * (0.5f + 0.5f * pulse));
            bubbleMaterial.color = Color.Lerp(colour, Color.white, 0.25f) * 0.95f;
            bubbleMaterial.SetColor("_Glow", colour * 0.35f);
            dropMaterial.color = Color.Lerp(colour, Color.white, 0.25f) * 1.1f;
            Color shine = Color.Lerp(colour * 1.35f, Golden, 0.35f * pulse);
            SetLight(brewHaloMaterial, shine, (0.30f + 0.28f * pulse) * up);
            Behind(brewHalo, Vector3.up * 0.02f, 0.30f);
            SetLight(shaftMaterial, shine, (0.13f + 0.2f * pulse) * up);

            // They come up in the brew here and there, swell and burst, more of them while it's stirred
            float lively = 1f + Mathf.Clamp01(Mathf.Abs(brewSpeed) / 200f);
            bubbled += dt * lively;
            for (int i = 0; i < Bubbles; i++)
            {
                float rate = 0.45f + 0.5f * Own(i, 0f), at = bubbled * rate + i * 0.37f, cycle = Mathf.Floor(at), share = at - cycle;
                float a = Own(i, cycle) * Mathf.PI * 2f + brewTurn * Mathf.Deg2Rad, r = Mathf.Sqrt(Own(i + 40, cycle)) * CauldronModel.Rim * 0.9f, size = 0.0035f + 0.0125f * Own(i + 80, cycle) * Own(i + 120, cycle);
                float grows = Mathf.Sin(Mathf.Clamp01(share / 0.86f) * Mathf.PI / 2f), burst = share > 0.86f ? 1f - (share - 0.86f) / 0.05f : 1f;
                bubbles.Set(i, new Vector3(Mathf.Sin(a) * r, -0.002f, Mathf.Cos(a) * r), Mathf.Max(0f, size * grows * burst), 0.75f);
            }
            bubbles.Done();
            sparkMaterial.color = Color.Lerp(Color.Lerp(colour * 1.4f, Golden, readyLight), Color.white, 0.25f) * 1.15f;
            for (int i = 0; i < Sparks; i++)
            {
                float own = Own(i, 1f), rise = Mathf.Repeat(clock * (0.13f + 0.12f * own) + i * 0.377f, 1f), a = own * 6.28f + rise * 1.6f + i, r = CauldronModel.Rim * 0.85f * Mathf.Sqrt(Own(i, 2f)) * Mathf.Lerp(1f, 0.6f, rise);
                bool shows = i % 2 == 0 || readyLight > 0f;
                sparks.Set(i, new Vector3(Mathf.Sin(a) * r, 0.01f + rise * 0.24f, Mathf.Cos(a) * r), shows ? 0.0017f * (1.1f - rise) * up * (i % 2 == 0 ? 1f : readyLight) * Mathf.Clamp01(rise * 8f) : 0f);
            }
            sparks.Done();
            UpdateDrops(dt);
            UpdateSmoke(dt);
            UpdateFire();
        }

        float bubbled;

        // The streaks in the light move by themselves (the automap's shaders share them)
        void Clock() { Shader.SetGlobalVector("_DFUVRHoloSlice", new Vector4(0f, clock, 0f, 0f)); }

        static void SetLight(Material m, Color c, float alpha)
        {
            c.a = alpha;
            m.color = c;
        }

        void FaceEyes(Transform t, float size)
        {
            t.rotation = Quaternion.LookRotation(t.position - Var.VRCamera.transform.position, transform.up);
            t.localScale = Vector3.one * size;
        }

        // A glow round something of the pot's, behind all of it as the eyes see it, so it isn't cut by it
        void Behind(Transform t, Vector3 at, float size)
        {
            Vector3 eye = pot.InverseTransformPoint(Var.VRCamera.transform.position);
            t.localPosition = at + (at - eye).normalized * 0.19f;
            FaceEyes(t, size);
        }

        // A mix that comes to nothing goes up in grey smoke, and leaves the brew grey for a while
        void Smoke()
        {
            smoked = 0f;
            spentFor = 2.2f;
        }

        void UpdateSmoke(float dt)
        {
            smoked += dt;
            bool on = smoked < 2.4f;
            if (smokeThing.activeSelf != on) smokeThing.SetActive(on);
            if (!on) return;
            smokeMaterial.color = new Color(0.80f, 0.78f, 0.75f);
            for (int i = 0; i < Puffs; i++)
            {
                float own = Own(i, 5f), at = Mathf.Clamp01((smoked - i * 0.045f) / (1.1f + 0.7f * own)), a = own * 6.28f + i, r = CauldronModel.Rim * (0.25f + 0.45f * Own(i, 6f)) * (0.6f + 0.8f * at);
                float size = (0.018f + 0.022f * Own(i, 7f)) * Mathf.Sin(Mathf.Sqrt(at) * Mathf.PI);
                smoke.Set(i, new Vector3(Mathf.Sin(a) * r, 0.01f + 0.30f * (1f - (1f - at) * (1f - at)), Mathf.Cos(a) * r), Mathf.Max(0f, size));
            }
            smoke.Done();
        }

        // ---- Carrying it ----

        Vector3 carriedFrom;
        float carriedYaw, carrySince = 1f;
        readonly float[] handYaw = new float[2];
        readonly Quaternion[] handTurn = new Quaternion[2];
        readonly PanelGrip.Steady steady = new PanelGrip.Steady();
        bool carrying;

        // A ring as a flat box (the pot's space)
        static Bounds RingBox(int side) { return new Bounds(new Vector3(side * CauldronModel.Ring.x, CauldronModel.Ring.y, CauldronModel.Ring.z), new Vector3(0.012f, 0.068f, 0.084f)); }

        // Before the eyes: where they are (the space it shares with the room), and which way they look
        void PlacePot(Vector3 eye, Quaternion turn, float yaw)
        {
            room.localPosition = roomAt = eye;
            room.localRotation = turn;
            potAt = eye + turn * PotAt;
            potYaw = roomYaw = yaw;
            carrying = false;
            for (int h = 0; h < 2; h++) if (fists[h].what == Hold.Ring) LetGo(h, false);
        }

        // Whenever a hand takes a ring or lets go, it goes on from where it is
        void Rehold()
        {
            carriedFrom = potAt;
            carriedYaw = potYaw;
            carrySince = 0f;
            steady.Reset();
            for (int h = 0; h < 2; h++)
            {
                Transform tracked = HandSkeleton.Tracked((VRHand)h);
                handTurn[h] = tracked != null ? Quaternion.Inverse(transform.rotation) * tracked.rotation : Quaternion.identity;
                handYaw[h] = 0f;
            }
        }

        void CarryPot(bool use, float dt)
        {
            bool left = fists[0].what == Hold.Ring, right = fists[1].what == Hold.Ring;
            if (left || right)
            {
                if (!carrying) steady.Reset();
                carrying = true;
                carrySince += dt / 0.18f;
                Vector3 at;
                float yaw = carriedYaw;
                if (left && right)
                {
                    // Between both, along the line from one to the other
                    int l = fists[0].ring < 0 ? 0 : 1;
                    Vector3 a = transform.InverseTransformPoint(PhysicalClimbing.PalmPoint((VRHand)l)), b = transform.InverseTransformPoint(PhysicalClimbing.PalmPoint((VRHand)(1 - l))), along = b - a;
                    if (new Vector2(along.x, along.z).magnitude > 0.08f) yaw = Mathf.Atan2(-along.z, along.x) * Mathf.Rad2Deg;
                    at = (a + b) / 2f - Vector3.up * CauldronModel.Ring.y;
                }
                else
                {
                    // By its ring, always upright, turned as the hand is turned about the upright
                    int h = left ? 0 : 1;
                    Transform tracked = HandSkeleton.Tracked((VRHand)h);
                    if (tracked == null) return;
                    Quaternion now = Quaternion.Inverse(transform.rotation) * tracked.rotation, by = now * Quaternion.Inverse(handTurn[h]);
                    handTurn[h] = now;
                    handYaw[h] += Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(by.y, by.w) * Mathf.Rad2Deg);
                    yaw = carriedYaw + handYaw[h];
                    at = transform.InverseTransformPoint(PhysicalClimbing.PalmPoint((VRHand)h)) - Quaternion.Euler(0f, yaw, 0f) * new Vector3(fists[h].ring * CauldronModel.Ring.x, CauldronModel.Ring.y, CauldronModel.Ring.z);
                }
                float e = Ease(carrySince);
                Vector3 world = transform.TransformPoint(Vector3.Lerp(carriedFrom, at, e));
                Quaternion turn = transform.rotation * Quaternion.Euler(0f, Mathf.LerpAngle(carriedYaw, yaw, e), 0f);
                steady.Follow(transform.parent, ref world, ref turn, dt);
                potAt = transform.InverseTransformPoint(world);
                potYaw = (Quaternion.Inverse(transform.rotation) * turn).eulerAngles.y;
            }
            else carrying = false;
            if (!shown) return;
            // Everything else comes after it, still round the player: behind the pot as they see it
            if (carrying)
            {
                Vector3 way = potAt - transform.InverseTransformPoint(Var.VRCamera.transform.position);
                way.y = 0f;
                if (way.magnitude > 0.2f) roomYaw = Quaternion.LookRotation(way).eulerAngles.y;
                roomAt = potAt - Quaternion.Euler(0f, roomYaw, 0f) * PotAt;
            }
            float much = 1f - Mathf.Exp(-dt * 6f);
            room.localPosition = Vector3.Lerp(room.localPosition, roomAt, much);
            room.localRotation = Quaternion.Slerp(room.localRotation, Quaternion.Euler(0f, roomYaw, 0f), much);
        }

        // Where the room is on its way to
        Vector3 roomAt;
        float roomYaw;

        // ---- Its iron is solid ----

        // The hand is out beside the pot, not over its rim or in it; pushed through its side it's let go
        readonly bool[] beside = new bool[2], through = new bool[2];

        void RestOnPot(VRHand hand, ref Vector3 front, ref float past)
        {
            int h = (int)hand;
            Transform tracked = HandSkeleton.Tracked(hand);
            if (tracked == null || fists[h].what == Hold.Ring) return;
            Vector3 palm = pot.InverseTransformPoint(PhysicalClimbing.PalmPoint(hand));
            float out1 = new Vector2(palm.x, palm.z).magnitude;
            if (palm.y > 0.03f || palm.y < -0.3f || out1 > 0.4f)
            {
                beside[h] = through[h] = false;
                if (palm.y > 0.03f || palm.y < -0.3f) return;
            }
            if (out1 < CauldronModel.Rim && palm.y > 0f) beside[h] = false;
            if (out1 > CauldronModel.SideAt(palm.y) + 0.03f && palm.y < 0f)
            {
                beside[h] = true;
                through[h] = false;
            }
            if (!beside[h] || through[h] || out1 < 0.005f || out1 > 0.4f) return;
            Vector3 position;
            Quaternion rotation;
            HandShape shape;
            if (!HandSkeleton.TryGetShape(hand, out position, out rotation, out shape)) return;
            Vector2 way = new Vector2(palm.x, palm.z) / out1;
            Matrix4x4 toPot = pot.worldToLocalMatrix * tracked.localToWorldMatrix * Matrix4x4.TRS(position, rotation, Vector3.one);
            float most = 0f;
            foreach (Vector3 point in shape.points)
            {
                Vector3 p = toPot.MultiplyPoint3x4(point);
                if (p.y > 0.002f || p.y < -0.17f) continue;
                // How far out along the hand's way it has to go to be past the side
                float side = CauldronModel.SideAt(p.y), along = p.x * way.x + p.z * way.y, off = p.x * p.x + p.z * p.z - along * along;
                if (off >= side * side) continue;
                most = Mathf.Max(most, Mathf.Sqrt(side * side - off) - along);
            }
            if (most <= 0f) return;
            if (most > HandContact.PanelMaxBehind) { through[h] = true; return; }
            float world = most * pot.lossyScale.x;
            if (world <= past) return;
            past = world;
            front = pot.TransformDirection(new Vector3(way.x, 0f, way.y));
        }
    }
}
