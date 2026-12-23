using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // What the town's hologram shows (AutomapVR): the town's own buildings, as they stand in the world round the player, on
    // its ground, with the colours DFU's flat town map gives the kinds of building, and its names. Its map space is the
    // town's: metres from the corner of its first block, y from its ground. DFU's flat map ("canvas") has 64 units to a
    // block, its middle at the origin.
    static class HologramTown
    {
        // A block is 102.4 m
        internal const float CanvasPerMetre = 0.625f;

        static readonly FieldInfo layoutField = AccessTools.Field(typeof(ExteriorAutomap), "exteriorLayoutTexture");

        internal static DaggerfallLocation Location
        {
            get
            {
                GameManager game = GameManager.Instance;
                return game != null && game.StreamingWorld != null ? game.StreamingWorld.CurrentPlayerLocationObject : null;
            }
        }

        // ---- Where it is ----

        static DaggerfallLocation found;
        static Vector3 corner;      // of its first block, in the location's space
        static Vector3 origin;      // the same in the world

        internal static void Find()
        {
            DaggerfallLocation location = Location;
            if (location == null) return;
            if (location != found)
            {
                found = location;
                corner = Vector3.zero;
                bool any = false;
                foreach (DaggerfallRMBBlock block in location.GetComponentsInChildren<DaggerfallRMBBlock>())
                {
                    Vector3 p = location.transform.InverseTransformPoint(block.transform.position);
                    corner = any ? Vector3.Min(corner, p) : p;
                    any = true;
                }
            }
            origin = location.transform.TransformPoint(corner);
        }

        static Vector2 HalfCanvas
        {
            get
            {
                ExteriorAutomap map = ExteriorAutomap.instance;
                return map != null ? new Vector2(map.LocationWidth, map.LocationHeight) * 32f : Vector2.zero;
            }
        }

        internal static Vector2 FromCanvas(Vector3 canvas) { return (new Vector2(canvas.x, canvas.z) + HalfCanvas) / CanvasPerMetre; }

        internal static Vector3 ToCanvas(Vector2 map)
        {
            Vector2 c = map * CanvasPerMetre - HalfCanvas;
            return new Vector3(c.x, 0f, c.y);
        }

        internal static Vector3 Player { get { return HologramScene.Player - origin; } }

        // ---- Models ----

        struct Building
        {
            public int key;
            // The town's space to the building's box, -1 to 1 along each side
            public Matrix4x4 toBox;
            public Vector3 roof;
        }

        static readonly List<Building> buildings = new List<Building>();

        // The town's buildings, walls and other models as one mesh, its vertices measured from `at` (the town's space)
        internal static HologramMesh Build(out Vector3 at)
        {
            Find();
            at = Player;
            buildings.Clear();
            DaggerfallLocation location = Location;
            if (location == null) return null;
            Matrix4x4 toMap = Matrix4x4.Translate(-origin - at);
            var mesh = new HologramMesh();
            int unreadable = 0;
            foreach (MeshRenderer renderer in location.GetComponentsInChildren<MeshRenderer>())
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (!renderer.enabled || filter == null || filter.sharedMesh == null) continue;
                // Sprites (people, trees, lamps) turn to the player's eyes: not models
                Material[] materials = renderer.sharedMaterials;
                if (materials.Length == 0 || materials[0] == null || materials[0].shader.name.Contains("Billboard") ||
                    renderer.GetComponent<Billboard>() != null || renderer.GetComponent<DaggerfallBillboardBatch>() != null) continue;
                Texture[] textures = new Texture[materials.Length];
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null) textures[i] = materials[i].mainTexture;
                if (!mesh.Add(filter.sharedMesh, toMap * renderer.localToWorldMatrix, textures, null, HologramMesh.NoWater)) unreadable++;
            }
            if (unreadable > 0) Plugin.LoggerInstance.LogWarning("Automap hologram: " + unreadable + " of the town's models can't be read");

            // The buildings' boxes, as DaggerfallStaticBuildings.HasHit has them: standing on their origin
            foreach (DaggerfallStaticBuildings block in location.GetComponentsInChildren<DaggerfallStaticBuildings>())
            {
                if (block.Buildings == null) continue;
                foreach (StaticBuilding b in block.Buildings)
                {
                    Vector3 size = b.size;
                    if (size.x < 0.1f || size.y < 0.1f || size.z < 0.1f) continue;
                    Vector3 foot = (Vector3)b.modelMatrix.GetColumn(3) + block.transform.position - origin;
                    Quaternion turn = Quaternion.LookRotation(b.modelMatrix.GetColumn(2), b.modelMatrix.GetColumn(1));
                    Matrix4x4 box = Matrix4x4.TRS(foot + Vector3.up * size.y / 2f, turn, size / 2f * 1.02f);
                    buildings.Add(new Building { key = b.buildingKey, toBox = box.inverse, roof = foot + Vector3.up * size.y });
                }
            }
            Refresh();
            return mesh;
        }

        // What can change while the town stands (names learned since the map was last open)
        internal static void Refresh()
        {
            MakeTypes();
            FindSigns();
        }

        // The building at a point of the town, or -1
        static int BuildingAt(Vector3 at)
        {
            int nearest = -1;
            float best = 1.05f;
            for (int i = 0; i < buildings.Count; i++)
            {
                Vector3 p = buildings[i].toBox.MultiplyPoint3x4(at);
                float d = Mathf.Max(Mathf.Abs(p.x), Mathf.Max(Mathf.Abs(p.y), Mathf.Abs(p.z)));
                if (d >= best) continue;
                best = d;
                nearest = i;
            }
            return nearest;
        }

        // ---- The colours of DFU's flat map ----

        internal static Texture2D Types { get; private set; }

        // Its footprints a pixel wider, so the walls standing on their edges get their colour; alpha is how strongly it
        // shows: houses hardly, what the player looks for well
        static void MakeTypes()
        {
            Texture2D layout = layoutField != null && ExteriorAutomap.instance != null ? layoutField.GetValue(ExteriorAutomap.instance) as Texture2D : null;
            if (Types != null) Object.Destroy(Types);
            Types = null;
            if (layout == null || !layout.isReadable) return;
            int w = layout.width, h = layout.height;
            Color32[] from = layout.GetPixels32(), to = new Color32[from.Length];
            Color32 house = DaggerfallUnity.Settings.AutomapHouseColor;
            for (int i = 0; i < from.Length; i++)
            {
                Color32 c = from[i];
                if (c.a == 0) continue;
                bool unknown = c.r == 255 && c.g == 0 && c.a == 255 && !Same(c, DaggerfallUnity.Settings.AutomapTempleColor) &&
                    !Same(c, DaggerfallUnity.Settings.AutomapShopColor) && !Same(c, DaggerfallUnity.Settings.AutomapTavernColor);
                c.a = unknown ? (byte)0 : Same(c, house) ? (byte)36 : (byte)185;
                from[i] = c;
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 c = from[y * w + x];
                    for (int dy = -1; c.a == 0 && dy <= 1; dy++)
                        for (int dx = -1; c.a == 0 && dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < w && ny < h) c = from[ny * w + nx];
                        }
                    to[y * w + x] = c;
                }
            Types = new Texture2D(w, h, TextureFormat.ARGB32, false) { name = "DFUVR Town Types", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Types.SetPixels32(to);
            Types.Apply(false, true);
        }

        static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

        // ---- Names ----

        internal struct Sign
        {
            public int plate;       // its place in ExteriorAutomap.buildingNameplates
            public int building;    // in buildings, or -1
            public Vector3 roof;
        }

        // The buildings whose names the player knows
        internal static readonly List<Sign> Signs = new List<Sign>();

        static void FindSigns()
        {
            Signs.Clear();
            ExteriorAutomap map = ExteriorAutomap.instance;
            if (map == null || map.buildingNameplates == null) return;
            var byKey = new Dictionary<int, int>();
            for (int i = 0; i < buildings.Count; i++) byKey[buildings[i].key] = i;
            for (int i = 0; i < map.buildingNameplates.Length; i++)
            {
                ExteriorAutomap.BuildingNameplate plate = map.buildingNameplates[i];
                if (string.IsNullOrEmpty(plate.name)) continue;
                int building = -1;
                if (plate.textLabel != null && plate.textLabel.Tag is BuildingSummary &&
                    !byKey.TryGetValue(((BuildingSummary)plate.textLabel.Tag).buildingKey, out building)) building = -1;
                Vector2 spot = plate.anchorPoint / CanvasPerMetre;
                Signs.Add(new Sign { plate = i, building = building, roof = building >= 0 ? buildings[building].roof : new Vector3(spot.x, 8f, spot.y) });
            }
        }

        // The player's own name for a building if there's one (DFU's renaming)
        internal static string NameOf(Sign sign)
        {
            ExteriorAutomap map = ExteriorAutomap.instance;
            if (map == null || map.buildingNameplates == null || sign.plate >= map.buildingNameplates.Length) return null;
            ExteriorAutomap.BuildingNameplate plate = map.buildingNameplates[sign.plate];
            return string.IsNullOrEmpty(plate.customName) ? plate.name : plate.customName;
        }

        // ---- Pointing ----

        // What the pointer is at: the building's box for the shader (its [3][3] is 0 without one), and its sign, or -1
        internal static Matrix4x4 PointedBox(AutomapVR.Pick pick, bool any, out int sign)
        {
            sign = -1;
            // A little into what's pointed at
            int at = any ? BuildingAt(pick.map - pick.mapNormal * 0.3f) : -1;
            if (at < 0) return Matrix4x4.zero;
            for (int i = 0; i < Signs.Count; i++)
                if (Signs[i].building == at) sign = i;
            return buildings[at].toBox;
        }

        internal static bool Cast(Vector3 a, Vector3 b, out Vector3 at, out Vector3 normal, out RaycastHit? hit)
        {
            at = normal = Vector3.zero;
            hit = null;
            DaggerfallLocation location = Location;
            Vector3 path = b - a;
            float length = path.magnitude;
            if (location == null || length < 1e-4f) return false;
            Vector3 d = path / length;
            float nearest = length;
            bool met = false;
            // The ground
            if (d.y < -1e-5f && a.y > 0f && -a.y / d.y < nearest)
            {
                nearest = -a.y / d.y;
                at = a + d * nearest;
                normal = Vector3.up;
                met = true;
            }
            // The town's real colliders, where they stand
            foreach (RaycastHit h in Physics.RaycastAll(a + origin, d, nearest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.distance >= nearest || !h.transform.IsChildOf(location.transform)) continue;
                nearest = h.distance;
                at = h.point - origin;
                normal = h.normal;
                hit = h;
                met = true;
            }
            return met;
        }

        // ---- The ground ----

        // Gives the ground's material the terrain's own tiles (they lie on a 128 by 128 grid, 819.2 m a side), and says
        // where the terrain is in the town's space
        internal const float TerrainSize = 819.2f;

        internal static Rect Ground(Material material)
        {
            GameManager game = GameManager.Instance;
            Transform t = game != null && game.StreamingWorld != null ? game.StreamingWorld.PlayerTerrainTransform : null;
            DaggerfallTerrain terrain = t != null ? t.GetComponent<DaggerfallTerrain>() : null;
            Vector3 at = t != null ? t.position - origin : new Vector3(-TerrainSize / 2f, 0f, -TerrainSize / 2f);
            Material tiles = terrain != null ? terrain.TerrainMaterial : null;
            // Without texture arrays, or with a mod's own terrain, one plain colour
            bool has = tiles != null && tiles.HasProperty("_TileTexArr") && tiles.HasProperty("_TilemapTex") &&
                tiles.GetTexture("_TileTexArr") != null && tiles.GetTexture("_TilemapTex") != null;
            material.SetFloat("_Tiles", has ? 1f : 0f);
            if (has)
            {
                material.SetTexture("_TileTexArr", tiles.GetTexture("_TileTexArr"));
                material.SetTexture("_TilemapTex", tiles.GetTexture("_TilemapTex"));
                if (tiles.HasProperty("_TilemapDim")) material.SetInt("_TilemapDim", tiles.GetInt("_TilemapDim"));
                if (tiles.HasProperty("_MaxIndex")) material.SetInt("_MaxIndex", tiles.GetInt("_MaxIndex"));
            }
            material.SetVector("_Origin", new Vector4(at.x, at.z, 1f / TerrainSize, 0f));
            return new Rect(at.x, at.z, TerrainSize, TerrainSize);
        }
    }
}
