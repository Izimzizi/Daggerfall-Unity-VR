using System;
using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // Builds a held weapon from the game's own pixel art: every opaque pixel becomes a small block
    // (a voxel extrusion, like held items in block games).
    //
    // The art is the weapon's paper-doll image (the same picture the inventory shows), dyed the way DFU
    // dyes it, so material (iron, daedric...) and dye variants come out right. Those images are drawn
    // as held by the paper doll, with the hand's pixels left out and the ends cut off by the paper-doll
    // window, so a touched-up copy in BepInEx/plugins/SpriteWeapons (SpriteArt) is used when there is one.
    //
    // Local frame of the built object, held in the hand, with the grip at the origin:
    //   melee: +Z runs from the grip to the tip, the side the weapon sticks out to (an axe head) faces -Y,
    //          the flat of the sprite is the Y-Z plane (thickness along X).
    //   bows:  the bow runs along Y, its back faces +Z (where arrows fly), the flat is the Y-Z plane.
    public static class SpriteWeapon
    {
        class Built
        {
            public Mesh mesh;
            public Material material;
            public bool isBow;
            // Flails: the chain's links and head, each relative to its joint, and the joints' rest positions
            public Mesh[] links;
            public Mesh head;
            public Vector3[] nodes;
            // Bows: the limbs (around the grip at the origin), the string's tips at rest and its colour, how far it draws
            public Mesh upperLimb, lowerLimb;
            public Vector3 tipTop, tipBottom;
            public Color stringColour;
            public float drawLength;
            // Shields: the back slab and the leather straps (null when there are none)
            public Mesh backMesh, strapMesh;
            public Material backMaterial, strapMaterial;
        }

        struct Shape
        {
            public float length;    // metres along the handle's axis, end to end
            public float grip;      // fraction of the length from the hilt end, used only when no hand gap is found
            public bool isBow;
            public bool hiltHeavy;  // without a hand gap: the hilt is the heavier end, not the narrower one

            public Shape(float length, float grip, bool isBow = false, bool hiltHeavy = false)
            {
                this.length = length;
                this.grip = grip;
                this.isBow = isBow;
                this.hiltHeavy = hiltHeavy;
            }
        }

        // Real-world sizes per weapon. The images themselves aren't drawn to a common scale.
        static readonly Dictionary<Weapons, Shape> shapes = new Dictionary<Weapons, Shape>
        {
            { Weapons.Dagger,     new Shape(0.35f, 0.15f) },
            { Weapons.Tanto,      new Shape(0.35f, 0.15f) },
            { Weapons.Shortsword, new Shape(0.65f, 0.10f) },
            { Weapons.Wakazashi,  new Shape(0.65f, 0.10f) },
            { Weapons.Broadsword, new Shape(0.90f, 0.08f) },
            // The saber's hand is entirely inside its basket guard, so its image has no gap
            { Weapons.Saber,      new Shape(0.90f, 0.08f, false, true) },
            { Weapons.Longsword,  new Shape(1.00f, 0.08f) },
            { Weapons.Katana,     new Shape(1.00f, 0.10f) },
            { Weapons.Claymore,   new Shape(1.35f, 0.10f) },
            { Weapons.Dai_Katana, new Shape(1.30f, 0.12f) },
            { Weapons.Staff,      new Shape(1.60f, 0.40f) },
            { Weapons.Mace,       new Shape(0.70f, 0.15f) },
            { Weapons.Flail,      new Shape(0.80f, 0.15f) },
            { Weapons.Warhammer,  new Shape(0.90f, 0.15f) },
            { Weapons.Battle_Axe, new Shape(0.90f, 0.15f) },
            { Weapons.War_Axe,    new Shape(0.80f, 0.15f) },
            { Weapons.Short_Bow,  new Shape(1.10f, 0.50f, true) },
            { Weapons.Long_Bow,   new Shape(1.50f, 0.50f, true) },
        };

        // Thickest a blade may get, so long weapons with big pixels don't turn into planks
        const float MaxThickness = 0.015f;
        const byte AlphaCutoff = 128;

        // Keyed by weapon, material and dye
        static readonly Dictionary<int, Built> cache = new Dictionary<int, Built>();

        public static bool Supports(DaggerfallUnityItem item)
        {
            return item != null && item.ItemGroup == ItemGroups.Weapons && shapes.ContainsKey((Weapons)item.TemplateIndex);
        }

        public static bool IsShield(DaggerfallUnityItem item)
        {
            return item != null && item.ItemGroup == ItemGroups.Armor && SpriteArt.IsShield(item.TemplateIndex);
        }

        // Real heights of the shields, top to bottom of the picture's shield
        public static float ShieldHeight(int template)
        {
            switch ((Armor)template)
            {
                case Armor.Buckler: return 0.45f;
                case Armor.Round_Shield: return 0.85f;   // spike to spike; the disc is about 0.6 m
                case Armor.Kite_Shield: return 0.95f;
                default: return 1.2f;   // tower
            }
        }

        const float ShieldThickness = 0.025f, StrapThickness = 0.012f;

        // A shield from its face-on paper-doll picture, centred on its grip (no collider: it only adds armour).
        // Local frame: the face looks along -X (outward from a left hand), the picture's up is +Y and its
        // width runs along Z, so the shield lies along a forward-held forearm.
        public static GameObject CreateShield(DaggerfallUnityItem item)
        {
            if (!IsShield(item))
                return null;
            Built built;
            try
            {
                built = BuildShield(item);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Sprite shield for '" + item.LongName + "' failed: " + e);
                return null;
            }
            if (built == null)
                return null;
            GameObject go = new GameObject("SpriteShield " + item.LongName);
            go.AddComponent<MeshFilter>().sharedMesh = built.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = built.material;
            if (built.backMesh != null)
                AddPart(go, "Back", built.backMesh, built.backMaterial);
            if (built.strapMesh != null)
                AddPart(go, "Straps", built.strapMesh, built.strapMaterial);
            return go;
        }

        static Built BuildShield(DaggerfallUnityItem item)
        {
            int template = item.TemplateIndex;
            int key = Key(item);
            Built built;
            if (cache.TryGetValue(key, out built) && built.mesh != null)
                return built;

            // Undyed, so the shape work and the generated back are dyed together at the end
            DFBitmap front;
            string source;
            bool edited = SpriteArt.TryLoad(template, item.dyeColor, true, out front);
            if (edited)
                source = "edited art in " + SpriteArt.Folder;
            else
            {
                front = SpriteArt.LoadGameImage(template);
                if (front == null)
                {
                    Plugin.LoggerInstance.LogWarning("No paper-doll image for '" + item.LongName + "'");
                    return null;
                }
                int archive, record;
                SpriteArt.SourceImage(template, out archive, out record);
                source = "TEXTURE." + archive.ToString("000") + " record " + record;
            }

            // The game's pictures are drawn at an angle: straighten them into the shield's outline (edited art
            // is used as drawn unless its .txt asks for a shape), optionally mirrored
            SpriteArt.Sidecar sidecar = SpriteArt.ReadSidecar(template);
            string shape = sidecar.Text("shape", edited ? "none" : ShieldArt.DefaultShape(template));
            if (shape != "none")
                front = ShieldArt.Straighten(front, shape, (int)sidecar.Number("trim", edited ? 0 : ShieldArt.DefaultTrim(template)),
                    sidecar.Number("mirrorat", edited ? -1f : ShieldArt.DefaultMirrorAt(template)));
            ShieldArt.Mirror(front, sidecar.Text("mirror", "none"));

            int w = front.Width, h = front.Height, top, bottom;
            ShieldArt.OpaqueRows(front, out top, out bottom);
            if (top < 0)
            {
                Plugin.LoggerInstance.LogWarning("Image for '" + item.LongName + "' is empty");
                return null;
            }
            float scale = sidecar.Number("height", ShieldHeight(template)) / (bottom - top + 1);

            // Grip in top-down pixel coordinates (the .txt's), by default the middle of the shield
            Vector2 gripPoint = sidecar.Point("grip");
            Vector2 gripTopDown = float.IsNaN(gripPoint.x) ? new Vector2(w * 0.5f, (top + bottom + 1) * 0.5f) : gripPoint;

            // The back: the player's own <name>_back.png if it fits, else generated
            DFBitmap back;
            if (!SpriteArt.TryLoad(template, item.dyeColor, true, out back, "_back") || back.Width != w || back.Height != h)
            {
                if (back != null)
                    Plugin.LoggerInstance.LogWarning("The back picture for '" + item.LongName + "' isn't the size of its front (" + w + "x" + h + "); a back is generated instead");
                back = ShieldArt.Back(front, scale);
            }
            DFBitmap straps = ShieldArt.Straps(front, gripTopDown, scale, template == (int)Armor.Buckler);
            if (!item.IsArtifact)
            {
                front = ImageProcessing.ChangeDye(front, item.dyeColor, DyeTargets.WeaponsAndArmor);
                back = ImageProcessing.ChangeDye(back, item.dyeColor, DyeTargets.WeaponsAndArmor);
            }

            // Bottom-up pixel rows from here (GetColor32 flips them)
            Color32[] frontPixels = front.GetColor32(0), backPixels = back.GetColor32(0), strapPixels = straps.GetColor32(0);
            Vector2 grip = new Vector2(gripTopDown.x, h - gripTopDown.y);

            // Picture (x right, y up, depth d towards the viewer = -X, in pixels) to the shield's local frame.
            // The front slab is the outer half of the thickness, the back slab the inner half, the straps behind it.
            // A curved shield wraps around the arm: across its width it follows an arc (centre on the arm's
            // side, +X), so its edges come back towards the body
            float thickness = ShieldThickness / scale, strap = StrapThickness / scale;
            float curve = Mathf.Clamp(sidecar.Number("curve", ShieldArt.DefaultCurve(template)), 0f, 180f) * Mathf.Deg2Rad;
            float radius = curve > 0.01f ? w * scale / curve : 0f;
            Func<float, Func<float, float, float, Vector3>> shifted = offset => (x, y, d) =>
            {
                float across = (x - grip.x) * scale, depth = (d + offset) * scale;
                if (radius <= 0f)
                    return new Vector3(-depth, (y - grip.y) * scale, -across);
                float angle = across / radius;
                return new Vector3(radius - (radius + depth) * Mathf.Cos(angle), (y - grip.y) * scale, -(radius + depth) * Mathf.Sin(angle));
            };
            Func<Vector3, Vector3> dirToLocal = n => new Vector3(-n.z, n.y, -n.x).normalized;
            int[] part = new int[w * h];

            built = new Built();
            built.mesh = PartMesh(frontPixels, w, h, part, 0, Vector3.zero, thickness * 0.25f, shifted(thickness * 0.25f), dirToLocal, item.LongName);
            built.material = MakeMaterial(frontPixels, w, h, item.LongName);
            built.backMesh = PartMesh(backPixels, w, h, part, 0, Vector3.zero, thickness * 0.25f, shifted(-thickness * 0.25f), dirToLocal, item.LongName + " back");
            built.backMaterial = MakeMaterial(backPixels, w, h, item.LongName + " back");
            Mesh strapMesh = PartMesh(strapPixels, w, h, part, 0, Vector3.zero, strap * 0.5f, shifted(-thickness * 0.5f - strap * 0.5f), dirToLocal, item.LongName + " straps");
            if (radius > 0f)
            {
                // Each face's normal turns with the curve
                built.mesh.RecalculateNormals();
                built.backMesh.RecalculateNormals();
                strapMesh.RecalculateNormals();
            }
            if (strapMesh.vertexCount > 0)
            {
                built.strapMesh = strapMesh;
                built.strapMaterial = MakeMaterial(strapPixels, w, h, item.LongName + " straps");
            }
            cache[key] = built;
            Plugin.LoggerInstance.LogInfo("Sprite shield '" + item.LongName + "': " + source + ", shape " + shape + (radius > 0f ? ", curved " + (curve * Mathf.Rad2Deg).ToString("0") + " degrees" : "") + ", " + w + "x" + h + " px, " +
                (built.mesh.vertexCount + built.backMesh.vertexCount) + " vertices, " + (scale * 100f).ToString("0.0") + " cm per pixel");
            return built;
        }

        // Returns a new, active GameObject with a trigger collider (plus WeaponCollision for melee), or null
        // when the item has no usable image (the caller then shows the controllers).
        public static GameObject Create(DaggerfallUnityItem item)
        {
            if (!Supports(item))
                return null;

            Built built;
            try
            {
                built = Build(item);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Sprite weapon for '" + item.LongName + "' failed: " + e);
                return null;
            }
            if (built == null)
                return null;

            GameObject go = new GameObject("SpriteWeapon " + item.LongName);
            go.AddComponent<MeshFilter>().sharedMesh = built.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = built.material;

            BoxCollider collider = go.AddComponent<BoxCollider>();
            collider.center = built.mesh.bounds.center;
            // A blade one pixel thick is too thin to hit reliably while swinging
            Vector3 size = built.mesh.bounds.size;
            size.x = Mathf.Max(size.x, 0.04f);
            collider.size = size;
            collider.isTrigger = true;
            // Bows shoot; they don't hit things. Their collider stays off so arrows can't catch on it.
            if (built.isBow)
                collider.enabled = false;
            else
                go.AddComponent<WeaponCollision>();

            if (built.links != null)
                AddChain(go, built);
            if (built.upperLimb != null)
            {
                Transform upper = AddPart(go, "Upper limb", built.upperLimb, built.material);
                Transform lower = AddPart(go, "Lower limb", built.lowerLimb, built.material);
                go.AddComponent<BowDraw>().Configure(item.TemplateIndex, upper, lower, built.tipTop, built.tipBottom, built.stringColour, built.drawLength);
            }
            return go;
        }

        static Transform AddPart(GameObject go, string name, Mesh mesh, Material material)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(go.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            return child.transform;
        }

        // A flail's links and head as children that FlailChain swings. The head has its own hit collider
        // (with a kinematic rigidbody so its trigger reports hits on its own).
        static void AddChain(GameObject go, Built built)
        {
            int n = built.links.Length;
            var parts = new Transform[n + 1];
            for (int k = 0; k <= n; k++)
            {
                Mesh mesh = k < n ? built.links[k] : built.head;
                GameObject child = new GameObject(k < n ? "Link " + k : "Head");
                child.transform.SetParent(go.transform, false);
                child.transform.localPosition = built.nodes[k];
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>().sharedMaterial = built.material;
                parts[k] = child.transform;
            }

            GameObject head = parts[n].gameObject;
            BoxCollider headCollider = head.AddComponent<BoxCollider>();
            headCollider.center = built.head.bounds.center;
            Vector3 size = built.head.bounds.size;
            size.x = Mathf.Max(size.x, 0.06f);
            headCollider.size = size;
            headCollider.isTrigger = true;
            Rigidbody body = head.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            head.AddComponent<WeaponCollision>();

            go.AddComponent<FlailChain>().Setup(parts, built.nodes);
        }

        static Built Build(DaggerfallUnityItem item)
        {
            Weapons weapon = (Weapons)item.TemplateIndex;
            Shape shape = shapes[weapon];
            int key = Key(item);
            Built built;
            if (cache.TryGetValue(key, out built) && built.mesh != null)
                return built;

            string source;
            DFBitmap bitmap = LoadBitmap(item, out source);
            if (bitmap == null)
                return null;
            int h = bitmap.Height;
            // The .txt's points are top-down picture coordinates; flip them to Unity's bottom-up rows
            Func<Vector2, Vector2> flip = p => new Vector2(p.x, h - p.y);

            SpriteArt.Sidecar sidecar = SpriteArt.ReadSidecar((int)weapon);
            Vector2 gripPoint = sidecar.Point("grip"), towards = sidecar.Point("point");
            bool hasGrip = !float.IsNaN(gripPoint.x), axisFixed = false;
            Vector2 grip = hasGrip ? flip(gripPoint) : Vector2.zero, gripDir = Vector2.zero;
            if (hasGrip && !float.IsNaN(towards.x))
            {
                gripDir = flip(towards) - grip;
                axisFixed = gripDir.sqrMagnitude > 0.01f;
            }
            float length = sidecar.Number("length", 0f);

            // Flails: where the chain hangs from and where its head starts
            FlailSetup flail = null;
            Vector2 chain = sidecar.Point("chain"), head = sidecar.Point("head");
            if (weapon == Weapons.Flail && !float.IsNaN(chain.x) && !float.IsNaN(head.x))
                flail = new FlailSetup { anchor = flip(chain), head = flip(head), links = (int)sidecar.Number("links", 0f) };

            // Bows: the limb tips the string is tied to (found from the picture's ends when not given)
            BowSetup bow = null;
            if (shape.isBow)
            {
                Vector2 top = sidecar.Point("top"), bottom = sidecar.Point("bottom");
                bow = new BowSetup
                {
                    top = float.IsNaN(top.x) ? top : flip(top),
                    bottom = float.IsNaN(bottom.x) ? bottom : flip(bottom),
                    drawLength = sidecar.Number("draw", weapon == Weapons.Long_Bow ? 0.65f : 0.5f),
                };
            }

            // GetColor32 flips the rows into Unity's bottom-up order
            built = Extrude(bitmap.GetColor32(0), bitmap.Width, h, shape, hasGrip, grip, gripDir, axisFixed, length, item.LongName, source, flail, bow);
            if (built != null)
                cache[key] = built;
            return built;
        }

        // The touched-up picture in SpriteWeapons/ if there is one, else the game's own picture as it is
        static DFBitmap LoadBitmap(DaggerfallUnityItem item, out string source)
        {
            Weapons weapon = (Weapons)item.TemplateIndex;
            DFBitmap bitmap;
            if (SpriteArt.TryLoad((int)weapon, item.dyeColor, item.IsArtifact, out bitmap))
            {
                source = "edited art in " + SpriteArt.Folder;
                return bitmap;
            }
            source = null;
            bitmap = SpriteArt.LoadGameImage(weapon);
            if (bitmap == null)
            {
                Plugin.LoggerInstance.LogWarning("No paper-doll image for '" + item.LongName + "'");
                return null;
            }
            if (!item.IsArtifact)
                bitmap = ImageProcessing.ChangeDye(bitmap, item.dyeColor, DyeTargets.WeaponsAndArmor);
            int archive, record;
            SpriteArt.SourceImage(weapon, out archive, out record);
            source = "TEXTURE." + archive.ToString("000") + " record " + record;
            return bitmap;
        }

        // The held weapon's mesh (grip at the origin, tip along +Z), or null
        public static Mesh WeaponMesh(DaggerfallUnityItem item)
        {
            if (!Supports(item)) return null;
            try { Built built = Build(item); return built != null ? built.mesh : null; }
            catch (Exception) { return null; }
        }

        #region Scabbards and belt loops

        // Blades get a scabbard; everything else (maces, flails, hammers, axes, staves) a belt loop
        public static bool IsBlade(DaggerfallUnityItem item)
        {
            return item != null && Supports(item) && IsBlade((Weapons)item.TemplateIndex);
        }

        // Leather, darkest to lightest, in Daggerfall's browns
        static readonly Color32[] Leather = { new Color32(52, 32, 18, 255), new Color32(78, 49, 27, 255), new Color32(97, 62, 34, 255), new Color32(120, 79, 44, 255) };
        static readonly Dictionary<int, Built> scabbards = new Dictionary<int, Built>();

        // A scabbard for the weapon, in the held weapon's frame (grip at the origin, tip along +Z), so it
        // goes where the weapon hangs and the sheathed blade sits inside it. Its shape is the blade's own
        // pixels from the weapon's picture, one pixel wider all round: leather, with a band of the blade's
        // metal at the mouth and a metal tip. Null for weapons that aren't blades.
        public static GameObject CreateScabbard(DaggerfallUnityItem item)
        {
            if (!IsBlade(item)) return null;
            Built built;
            int key = Key(item);
            try
            {
                if (!scabbards.TryGetValue(key, out built) || built.mesh == null)
                {
                    built = BuildScabbard(item);
                    if (built == null) return null;
                    scabbards[key] = built;
                }
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Scabbard for '" + item.LongName + "' failed: " + e);
                return null;
            }
            GameObject go = new GameObject("Scabbard " + item.LongName);
            go.AddComponent<MeshFilter>().sharedMesh = built.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = built.material;
            return go;
        }

        static Built BuildScabbard(DaggerfallUnityItem item)
        {
            Weapons weapon = (Weapons)item.TemplateIndex;
            string source;
            DFBitmap bitmap = LoadBitmap(item, out source);
            if (bitmap == null) return null;
            int w = bitmap.Width, h = bitmap.Height;
            Color32[] pixels = bitmap.GetColor32(0);
            Vector2 grip, axis, side;
            float scale;
            if (!ScabbardFrame(weapon, pixels, w, h, out grip, out axis, out side, out scale))
                return null;

            // An edited <Weapon>_scabbard.png (same size as the weapon's picture, dyed like it) wins
            Color32[] art = null;
            DFBitmap edited;
            if (SpriteArt.TryLoad((int)weapon, item.dyeColor, item.IsArtifact, out edited, SpriteArt.ScabbardSuffix))
            {
                if (edited.Width == w && edited.Height == h)
                    art = edited.GetColor32(0);
                else
                    Plugin.LoggerInstance.LogWarning(SpriteArt.ArtName((int)weapon) + SpriteArt.ScabbardSuffix + ".png is " + edited.Width + "x" + edited.Height +
                        " but the weapon's picture is " + w + "x" + h + ": it has to be the same size (the scabbard lies over the weapon). Using the generated one.");
            }
            if (art == null)
                art = ScabbardArt(weapon, pixels, w, h, grip, axis);
            if (art == null) return null;

            // A little thicker than the blade, so the blade stays inside it
            float bladeHalf = 0.5f * Mathf.Min(1f, MaxThickness / scale);
            float halfDepth = bladeHalf + 0.5f * Mathf.Min(1f, 0.008f / scale);
            Func<Vector2, Vector3> planeToLocal = p => new Vector3(0, -Vector2.Dot(p, side), Vector2.Dot(p, axis));
            Func<float, float, float, Vector3> toLocal = (x, y, d) => (planeToLocal(new Vector2(x, y) - grip) + new Vector3(d, 0, 0)) * scale;
            Func<Vector3, Vector3> dirToLocal = n => (planeToLocal(new Vector2(n.x, n.y)) + new Vector3(n.z, 0, 0)).normalized;
            Built built = new Built();
            built.mesh = PartMesh(art, w, h, new int[w * h], 0, Vector3.zero, halfDepth, toLocal, dirToLocal, item.LongName + " scabbard");
            built.material = MakeMaterial(art, w, h, item.LongName + " scabbard");
            return built;
        }

        // The weapon's grip, axis (towards the tip), side and metres per pixel, as Build works them out
        static bool ScabbardFrame(Weapons weapon, Color32[] pixels, int w, int h, out Vector2 grip, out Vector2 axis, out Vector2 side, out float scale)
        {
            Shape shape = shapes[weapon];
            SpriteArt.Sidecar sidecar = SpriteArt.ReadSidecar((int)weapon);
            Vector2 gripPoint = sidecar.Point("grip"), towards = sidecar.Point("point");
            bool hasGrip = !float.IsNaN(gripPoint.x), axisFixed = false;
            grip = hasGrip ? new Vector2(gripPoint.x, h - gripPoint.y) : Vector2.zero;
            Vector2 gripDir = Vector2.zero;
            if (hasGrip && !float.IsNaN(towards.x))
            {
                gripDir = new Vector2(towards.x, h - towards.y) - grip;
                axisFixed = gripDir.sqrMagnitude > 0.01f;
            }
            float length = sidecar.Number("length", 0f);
            float extent;
            scale = 0f;
            if (!Analyse(pixels, w, h, shape, hasGrip, ref grip, gripDir, axisFixed, out axis, out side, out extent))
                return false;
            scale = (length > 0f ? length : shape.length) / extent;
            return true;
        }

        // The generated scabbard picture (bottom-up rows, transparent elsewhere), the size of the weapon's:
        // how wide the weapon is along its axis, a pixel step at a time from the grip, gives the guard (the
        // widest step near the grip) and the blade (from where it narrows after that); the blade's pixels one
        // pixel wider all round are the scabbard, leather with a darker edge and a little grain, with the
        // blade's metal at the mouth and the tip
        static Color32[] ScabbardArt(Weapons weapon, Color32[] pixels, int w, int h, Vector2 grip, Vector2 axis)
        {
            Func<int, int, bool> solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && pixels[y * w + x].a >= AlphaCutoff;
            Func<int, int, float> along = (x, y) => Vector2.Dot(new Vector2(x + 0.5f, y + 0.5f) - grip, axis);
            float tip = 0f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (solid(x, y)) tip = Mathf.Max(tip, along(x, y));
            int steps = Mathf.CeilToInt(tip) + 2;
            int[] width = new int[steps];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!solid(x, y)) continue;
                    int s = Mathf.FloorToInt(along(x, y));
                    if (s >= 0 && s < steps) width[s]++;
                }
            int peak = 0;
            int guardSearch = Mathf.Max(2, Mathf.CeilToInt(tip * 0.35f));
            for (int s = 0; s < guardSearch && s < steps; s++)
                if (width[s] > width[peak]) peak = s;
            int bladeStart = peak + 1;
            while (bladeStart < steps - 1 && width[bladeStart] > Mathf.Max(2f, width[peak] * 0.6f)) bladeStart++;

            bool[] blade = new bool[w * h];
            Color sum = Color.black;
            int count = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (solid(x, y) && along(x, y) >= bladeStart)
                    {
                        blade[y * w + x] = true;
                        sum += (Color)pixels[y * w + x];
                        count++;
                    }
            if (count == 0) return null;
            Color metal = sum / count * 0.85f;
            metal.a = 1f;
            bool[] cover = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (along(x, y) < bladeStart - 0.5f) continue;
                    for (int dy = -1; dy <= 1 && !cover[y * w + x]; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < w && ny < h && blade[ny * w + nx]) { cover[y * w + x] = true; break; }
                        }
                }

            Color32[] art = new Color32[w * h];
            Func<int, int, bool> covered = (x, y) => x >= 0 && y >= 0 && x < w && y < h && cover[y * w + x];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!cover[y * w + x]) { art[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    float a = along(x, y);
                    if (a < bladeStart + 2f || a > tip - 2.5f)
                    {
                        art[y * w + x] = metal;
                        continue;
                    }
                    bool edge = !covered(x - 1, y) || !covered(x + 1, y) || !covered(x, y - 1) || !covered(x, y + 1);
                    int grain = ((x * 7 + y * 13) ^ (x * y)) & 3;
                    art[y * w + x] = edge ? Leather[0] : Leather[grain == 0 ? 3 : grain == 1 ? 1 : 2];
                }
            Plugin.LoggerInstance.LogInfo("Scabbard for " + weapon + ": blade from pixel " + bladeStart + " of " + tip.ToString("0") + " along the weapon");
            return art;
        }

        // For the art export: the generated scabbard of an undyed weapon picture (bottom-up rows), or null
        public static Color32[] ExportScabbard(Weapons weapon, Color32[] pixels, int w, int h)
        {
            Vector2 grip, axis, side;
            float scale;
            if (!ScabbardFrame(weapon, pixels, w, h, out grip, out axis, out side, out scale))
                return null;
            return ScabbardArt(weapon, pixels, w, h, grip, axis);
        }

        public static bool IsBlade(Weapons weapon)
        {
            switch (weapon)
            {
                case Weapons.Dagger: case Weapons.Tanto: case Weapons.Shortsword: case Weapons.Wakazashi:
                case Weapons.Broadsword: case Weapons.Saber: case Weapons.Longsword: case Weapons.Katana:
                case Weapons.Claymore: case Weapons.Dai_Katana:
                    return true;
            }
            return false;
        }

        static Built beltLoop;

        // A leather belt loop round a handle at the grip (the origin, the handle along Z), for weapons that
        // aren't blades, and to show where the sheath is when nothing hangs there
        public static GameObject CreateBeltLoop()
        {
            if (beltLoop == null || beltLoop.mesh == null)
            {
                // A square ring of 1.2 cm leather pixels round the handle, two pixels deep, as a 7 x 7 picture
                // standing across the handle (extruded along Z)
                const int n = 7;
                const float pixel = 0.012f;
                Color32[] art = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        bool ring = x == 0 || y == 0 || x == n - 1 || y == n - 1;
                        bool corner = (x == 0 || x == n - 1) && (y == 0 || y == n - 1);
                        art[y * n + x] = !ring || corner ? new Color32(0, 0, 0, 0) : (x + y) % 3 == 0 ? Leather[1] : Leather[2];
                    }
                // Picture x, y across the handle (local X, Y); depth along it (local Z), at 3 cm below the grip
                Func<float, float, float, Vector3> toLocal = (x, y, d) => new Vector3((x - n / 2f) * pixel, (y - n / 2f) * pixel, 0.03f + d * pixel);
                Func<Vector3, Vector3> dirToLocal = v => v.normalized;
                beltLoop = new Built();
                beltLoop.mesh = PartMesh(art, n, n, new int[n * n], 0, Vector3.zero, 1f, toLocal, dirToLocal, "belt loop");
                beltLoop.material = MakeMaterial(art, n, n, "belt loop");
            }
            GameObject go = new GameObject("Belt loop");
            go.AddComponent<MeshFilter>().sharedMesh = beltLoop.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = beltLoop.material;
            return go;
        }

        #endregion

        // Forget built weapons so edited art is read again
        public static void ClearCache()
        {
            cache.Clear();
            scabbards.Clear();
        }

        // For the art export: a starting grip (from the length table), a point further along towards the tip
        // (or the upper limb of a bow) and the length, in top-down pixel coordinates of the given (bottom-up) image
        public static void Describe(Weapons weapon, Color32[] pixels, int w, int h, out Vector2 grip, out Vector2 point, out float length)
        {
            Shape shape = shapes[weapon];
            length = shape.length;
            Vector2 g = Vector2.zero, axis, side;
            float extent;
            Analyse(pixels, w, h, shape, false, ref g, Vector2.zero, false, out axis, out side, out extent);
            Vector2 p = g + axis * Mathf.Max(4f, extent * 0.3f);
            grip = new Vector2(g.x, h - g.y);
            point = new Vector2(p.x, h - p.y);
        }

        static int Key(DaggerfallUnityItem item)
        {
            return ((item.TemplateIndex * 1000 + item.nativeMaterialValue) * 100 + (int)item.dyeColor) * 2 + (item.IsArtifact ? 1 : 0);
        }

        // Works out how the weapon is held, in Unity's bottom-up pixel coordinates: the grip point, the axis
        // from the grip towards the tip (or along a bow), the side the weapon sticks out to, and its extent
        // in pixels along the axis. With axisFixed the given direction already points to the tip.
        static bool Analyse(Color32[] pixels, int w, int h, Shape shape, bool hasGrip, ref Vector2 grip, Vector2 gripDir, bool axisFixed,
            out Vector2 axis, out Vector2 side, out float extent)
        {
            axis = Vector2.up;
            side = Vector2.right;
            extent = 1f;
            int drawnCount = 0;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a >= AlphaCutoff)
                    drawnCount++;
            if (drawnCount < 4)
                return false;
            Func<int, Vector2> centreOf = i => new Vector2(i % w + 0.5f, i / w + 0.5f);

            Vector2 centre = Vector2.zero;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a >= AlphaCutoff)
                    centre += centreOf(i);
            centre /= drawnCount;

            // Axis: the handle's direction at the hand, else the principal direction of all pixels
            if (hasGrip && gripDir.sqrMagnitude > 0.01f)
                axis = gripDir.normalized;
            else
            {
                double sxx = 0, syy = 0, sxy = 0;
                for (int i = 0; i < pixels.Length; i++)
                    if (pixels[i].a >= AlphaCutoff)
                    {
                        Vector2 d = centreOf(i) - centre;
                        sxx += d.x * d.x; syy += d.y * d.y; sxy += d.x * d.y;
                    }
                double angle = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
                axis = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                axisFixed = false;
            }

            float tMin = float.MaxValue, tMax = float.MinValue;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a >= AlphaCutoff)
                {
                    float t = Vector2.Dot(centreOf(i) - centre, axis);
                    tMin = Mathf.Min(tMin, t);
                    tMax = Mathf.Max(tMax, t);
                }
            extent = tMax - tMin + 1f;

            if (!hasGrip)
            {
                // No hand gap found: the narrower end is the hilt (the heavier one for a basket hilt),
                // and the grip comes from the table
                int lowN = 0, highN = 0;
                for (int i = 0; i < pixels.Length; i++)
                    if (pixels[i].a >= AlphaCutoff)
                    {
                        float t = Vector2.Dot(centreOf(i) - centre, axis);
                        if (t < tMin + 0.2f * extent) lowN++;
                        if (t > tMax - 0.2f * extent) highN++;
                    }
                if (shape.hiltHeavy ? highN > lowN : highN < lowN)
                {
                    axis = -axis;
                    float t = tMin;
                    tMin = -tMax;
                    tMax = -t;
                }
                grip = centre + axis * (tMin - 0.5f + shape.grip * extent);
            }

            // Point the axis from the grip towards the bulk of the weapon (the blade, the head)
            Vector2 perp = new Vector2(-axis.y, axis.x);
            double along = 0, across = 0;
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a >= AlphaCutoff)
                {
                    Vector2 d = centreOf(i) - grip;
                    along += Vector2.Dot(d, axis);
                    across += Vector2.Dot(d, perp);
                }
            if (!shape.isBow && !axisFixed && along < 0)
            {
                axis = -axis;
                perp = -perp;
                across = -across;
            }
            // Melee: the side the weapon sticks out to (an axe head, a flail's chain) faces down (-Y).
            // Bows: the limbs and string lie on the string side of the grip; the bow's back faces forward (+Z).
            side = across >= 0 ? perp : -perp;
            if (shape.isBow)
                side = -side;
            return true;
        }

        // A flail's chain and head, in Unity's bottom-up pixel coordinates: the chain hangs from anchor to
        // head, and the head is everything past the head point
        public class FlailSetup
        {
            public Vector2 anchor, head;
            public int links;
        }

        static Built Extrude(Color32[] pixels, int w, int h, Shape shape, bool hasGrip, Vector2 grip, Vector2 gripDir, bool axisFixed, float length, string name, string source, FlailSetup flail, BowSetup bow)
        {
            Vector2 axis, side;
            float extent;
            if (!Analyse(pixels, w, h, shape, hasGrip, ref grip, gripDir, axisFixed, out axis, out side, out extent))
            {
                Plugin.LoggerInstance.LogWarning("Image for '" + name + "' is empty");
                return null;
            }

            float scale = (length > 0f ? length : shape.length) / extent;
            float halfDepth = 0.5f * Mathf.Min(1f, MaxThickness / scale);

            // Sprite plane (pixel x, pixel y) and depth to the held local frame
            Func<Vector2, Vector3> planeToLocal;
            if (shape.isBow)
                planeToLocal = p => new Vector3(0, Vector2.Dot(p, axis), Vector2.Dot(p, side));
            else
                planeToLocal = p => new Vector3(0, -Vector2.Dot(p, side), Vector2.Dot(p, axis));
            Func<float, float, float, Vector3> toLocal = (x, y, d) =>
                (planeToLocal(new Vector2(x, y) - grip) + new Vector3(d, 0, 0)) * scale;
            Func<Vector3, Vector3> dirToLocal = n => (planeToLocal(new Vector2(n.x, n.y)) + new Vector3(n.z, 0, 0)).normalized;

            // Which part every pixel belongs to: 0 the rigid weapon, 1..links the chain's links, links + 1 the head
            int[] part = new int[w * h];
            int linkCount = 0;
            Vector3[] nodes = null;
            if (flail != null)
                linkCount = SplitFlail(pixels, w, h, flail, part, toLocal, out nodes);

            Built built = new Built { isBow = shape.isBow };
            if (bow != null)
            {
                Vector2 top, bottom;
                built.stringColour = SplitBow(pixels, w, h, bow, grip, axis, part, out top, out bottom);
                built.tipTop = toLocal(top.x, top.y, 0f);
                built.tipBottom = toLocal(bottom.x, bottom.y, 0f);
                built.drawLength = bow.drawLength;
                built.upperLimb = PartMesh(pixels, w, h, part, 1, Vector3.zero, halfDepth, toLocal, dirToLocal, name + " upper limb");
                built.lowerLimb = PartMesh(pixels, w, h, part, 2, Vector3.zero, halfDepth, toLocal, dirToLocal, name + " lower limb");
            }
            built.mesh = PartMesh(pixels, w, h, part, 0, Vector3.zero, halfDepth, toLocal, dirToLocal, name);
            if (linkCount > 0)
            {
                built.links = new Mesh[linkCount];
                for (int k = 0; k < linkCount; k++)
                    built.links[k] = PartMesh(pixels, w, h, part, k + 1, nodes[k], halfDepth, toLocal, dirToLocal, name + " link " + k);
                built.head = PartMesh(pixels, w, h, part, linkCount + 1, nodes[linkCount], halfDepth, toLocal, dirToLocal, name + " head");
                built.nodes = nodes;
            }

            built.material = MakeMaterial(pixels, w, h, name);

            Plugin.LoggerInstance.LogInfo("Sprite weapon '" + name + "': " + source + ", " + w + "x" + h + " px, grip " +
                (hasGrip ? "given" : "from table") + ", " + built.mesh.vertexCount + " vertices, " +
                (scale * 100f).ToString("0.0") + " cm per pixel" + (linkCount > 0 ? ", chain of " + linkCount + " links" : ""));
            return built;
        }

        // Unlit-looking material showing the picture's pixels flat (point filtered)
        static Material MakeMaterial(Color32[] pixels, int w, int h, string name)
        {
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, DFArt.Mipmapped);
            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(DFArt.Mipmapped, true);
            DFArt.Register(texture);

            Shader shader = Shader.Find("Standard");
            if (shader == null && HandSkeleton.Template != null)
                shader = HandSkeleton.Template.shader;
            Material material = new Material(shader) { name = "SpriteWeapon " + name, mainTexture = texture };
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness", 0f);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            return material;
        }

        // A bow's string ends, in Unity's bottom-up pixel coordinates (NaN when not given), and how far it draws in metres
        public class BowSetup
        {
            public Vector2 top, bottom;
            public float drawLength;
        }

        // Cuts a bow into its grip (part 0), upper limb (1) and lower limb (2) across the line between the tips,
        // and takes out the string's pixels (part -1, drawn live by BowDraw). Returns the string's colour.
        static Color SplitBow(Color32[] pixels, int w, int h, BowSetup bow, Vector2 grip, Vector2 axis, int[] part, out Vector2 top, out Vector2 bottom)
        {
            Func<int, Vector2> centreOf = i => new Vector2(i % w + 0.5f, i / w + 0.5f);
            top = bow.top;
            bottom = bow.bottom;
            if (float.IsNaN(top.x) || float.IsNaN(bottom.x))
            {
                // The picture's two ends along the bow
                float most = float.MinValue, least = float.MaxValue;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a < AlphaCutoff)
                        continue;
                    float t = Vector2.Dot(centreOf(i) - grip, axis);
                    if (float.IsNaN(bow.top.x) && t > most) { most = t; top = centreOf(i); }
                    if (float.IsNaN(bow.bottom.x) && t < least) { least = t; bottom = centreOf(i); }
                }
            }

            Vector2 line = top - bottom;
            float length = line.magnitude;
            Color sum = Color.clear;
            int stringCount = 0;
            if (length < 2f)
                return new Color(0.25f, 0.2f, 0.15f);
            Vector2 u = line / length;
            float gripAt = Vector2.Dot(grip - bottom, u), band = 0.06f * length;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < AlphaCutoff)
                    continue;
                Vector2 p = centreOf(i);
                float t = Vector2.Dot(p - bottom, u);
                float off = Mathf.Abs(Vector2.Dot(p - bottom, new Vector2(-u.y, u.x)));
                if (off < 1.6f && t > 2.5f && t < length - 2.5f)
                {
                    part[i] = -1;
                    sum += (Color)pixels[i];
                    stringCount++;
                }
                else
                    part[i] = t > gripAt + band ? 1 : t < gripAt - band ? 2 : 0;
            }
            return stringCount > 0 ? sum / stringCount : new Color(0.25f, 0.2f, 0.15f);
        }

        // Cuts a flail into handle, links and head along the line from the chain's anchor to the head point.
        // Pixels past the head point's perpendicular are the head; pixels between the two, connected to the
        // chain, are links in order along the line; everything else stays rigid with the handle.
        // nodes: the joints in the held local frame, 0 the anchor .. links the head point, links + 1 the head's centre.
        static int SplitFlail(Color32[] pixels, int w, int h, FlailSetup flail, int[] part, Func<float, float, float, Vector3> toLocal, out Vector3[] nodes)
        {
            nodes = null;
            Vector2 a = flail.anchor, line = flail.head - flail.anchor;
            float lengthSq = line.sqrMagnitude;
            if (lengthSq < 4f)
                return 0;
            int links = flail.links > 0 ? flail.links : Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(lengthSq) / 14f), 2, 8);
            Func<int, Vector2> centreOf = i => new Vector2(i % w + 0.5f, i / w + 0.5f);
            Func<int, float> along = i => Vector2.Dot(centreOf(i) - a, line) / lengthSq;

            // Flood from the pixels next to the anchor through everything past it
            var reached = new bool[w * h];
            var queue = new Queue<int>();
            for (int i = 0; i < w * h; i++)
                if (pixels[i].a >= AlphaCutoff && along(i) > 0f && (centreOf(i) - a).sqrMagnitude <= 9f)
                {
                    reached[i] = true;
                    queue.Enqueue(i);
                }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h)
                            continue;
                        int n = ny * w + nx;
                        if (!reached[n] && pixels[n].a >= AlphaCutoff && along(n) > 0f)
                        {
                            reached[n] = true;
                            queue.Enqueue(n);
                        }
                    }
            }

            Vector2 headCentre = Vector2.zero;
            int headCount = 0;
            for (int i = 0; i < w * h; i++)
            {
                if (!reached[i])
                    continue;
                float t = along(i);
                if (t >= 1f)
                {
                    part[i] = links + 1;
                    headCentre += centreOf(i);
                    headCount++;
                }
                else
                    part[i] = 1 + Mathf.Min(links - 1, (int)(t * links));
            }
            if (headCount == 0)
            {
                Array.Clear(part, 0, part.Length);
                return 0;
            }
            headCentre /= headCount;

            nodes = new Vector3[links + 2];
            for (int k = 0; k <= links; k++)
            {
                Vector2 p = a + line * ((float)k / links);
                nodes[k] = toLocal(p.x, p.y, 0f);
            }
            nodes[links + 1] = toLocal(headCentre.x, headCentre.y, 0f);
            return links;
        }

        // Voxel mesh of one part, relative to its pivot (in the held local frame)
        static Mesh PartMesh(Color32[] pixels, int w, int h, int[] part, int id, Vector3 pivot, float halfDepth,
            Func<float, float, float, Vector3> toLocal, Func<Vector3, Vector3> dirToLocal, string name)
        {
            Func<int, int, bool> solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && pixels[y * w + x].a >= AlphaCutoff && part[y * w + x] == id;
            Func<float, float, float, Vector3> at = (x, y, d) => toLocal(x, y, d) - pivot;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            Action<Vector3, Vector3, Vector3, Vector3, Vector3, Vector2> addQuad = (a, b, c, d, normal, uv) =>
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (int k = 0; k < 4; k++) { normals.Add(normal); uvs.Add(uv); }
                // Unity's front face is the one Cross(b - a, c - a) points out of
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0)
                    triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else
                    triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            };

            float z0 = -halfDepth, z1 = halfDepth;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!solid(x, y))
                        continue;
                    // Each face is the flat colour of its pixel (UV at the pixel centre, point filtered)
                    Vector2 uv = new Vector2((x + 0.5f) / w, (y + 0.5f) / h);
                    float x0 = x, x1 = x + 1, y0 = y, y1 = y + 1;

                    addQuad(at(x0, y0, z0), at(x1, y0, z0), at(x1, y1, z0), at(x0, y1, z0), dirToLocal(new Vector3(0, 0, -1)), uv);
                    addQuad(at(x0, y0, z1), at(x1, y0, z1), at(x1, y1, z1), at(x0, y1, z1), dirToLocal(new Vector3(0, 0, 1)), uv);
                    if (!solid(x - 1, y))
                        addQuad(at(x0, y0, z0), at(x0, y1, z0), at(x0, y1, z1), at(x0, y0, z1), dirToLocal(new Vector3(-1, 0, 0)), uv);
                    if (!solid(x + 1, y))
                        addQuad(at(x1, y0, z0), at(x1, y1, z0), at(x1, y1, z1), at(x1, y0, z1), dirToLocal(new Vector3(1, 0, 0)), uv);
                    if (!solid(x, y - 1))
                        addQuad(at(x0, y0, z0), at(x1, y0, z0), at(x1, y0, z1), at(x0, y0, z1), dirToLocal(new Vector3(0, -1, 0)), uv);
                    if (!solid(x, y + 1))
                        addQuad(at(x0, y1, z0), at(x1, y1, z0), at(x1, y1, z1), at(x0, y1, z1), dirToLocal(new Vector3(0, 1, 0)), uv);
                }

            Mesh mesh = new Mesh { name = "SpriteWeapon " + name };
            if (vertices.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
