using System.Collections.Generic;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // A small dungeon room the player stands in while the game scene has no world yet: the title menu
    // (straight away when DFU's startup window is turned off) and loading a save or starting a new game.
    // It is built at runtime from the player's own Daggerfall textures through DFU's MaterialReader
    // (TEXTURE.019, "Crypt A"), so none of that art is in the mod. It removes itself when a save has loaded
    // (SaveLoadManager.OnLoad) or a new character has started (StartGameBehaviour.OnNewGame, which the title menu raises too).
    public class LoadingRoom : MonoBehaviour
    {
        const string Name = "DFUVR LoadingRoom";

        // Room size in metres, in the room's own frame: x right, y up from the floor, z forward
        const float HalfWidth = 2.0f;
        const float Back = -2.0f;
        const float Front = 2.6f;
        const float Height = 3.0f;
        // A doorway in the back wall opens into a long passage that fades into the dark
        const float DoorHalfWidth = 0.6f;
        const float DoorHeight = 2.2f;
        const float PassageEnd = -14f;

        // Daggerfall texture archive and records: wall, floor, ceiling
        const int Archive = 19;
        const int WallRecord = 0, FloorRecord = 2, CeilingRecord = 3;
        // Metres one texture repeat covers (64 Daggerfall texels at 2.5 cm)
        const float Tile = 1.6f;

        // A dark cellar: the only light is a wall torch (TEXTURE.210 record 16, one of DFU's light-source
        // sprites) on the left wall, flickering, with a little ambient so the far corners aren't black
        const int TorchArchive = 210, TorchRecord = 16;
        static readonly Vector3 TorchPosition = new Vector3(-HalfWidth + 0.2f, 1.9f, 0.9f);
        static readonly Color TorchColor = new Color(1f, 0.62f, 0.3f);
        const float TorchIntensity = 1.3f, TorchRange = 5.5f;
        static readonly Color Ambient = new Color(0.045f, 0.04f, 0.04f);

        static LoadingRoom current;

        Transform tracking;
        float placeUntil;
        bool remove;
        Light torch;

        // While the room is up, the game scene's own lights (the sun) are off and its ambient and fog are
        // replaced; all of it is put back when the room goes
        bool savedScene;
        UnityEngine.Rendering.AmbientMode savedAmbientMode;
        Color savedAmbientLight;
        float savedAmbientIntensity;
        bool savedFog;
        readonly List<Light> disabledLights = new List<Light>();
        float nextLightScan;

        // Builds the room under the VR rig's tracking space (VRParent), with its floor at the character's feet
        public static void Create(Transform trackingSpace)
        {
            if (trackingSpace == null)
                return;
            WatchForDeath();
            LoadingRoom room = Build();
            if (room == null)
                return;
            room.transform.SetParent(trackingSpace, false);
            room.tracking = trackingSpace;
            room.placeUntil = Time.realtimeSinceStartup + 3f;
            room.PlaceAroundHead();
        }

        // Dying sends DFU back to the title menu in the same scene (StartTitleMenuFromDeath raises OnNewGame),
        // with the world gone again, so the room comes back for it
        static bool watchingForDeath;

        static void WatchForDeath()
        {
            if (watchingForDeath)
                return;
            watchingForDeath = true;
            StartGameBehaviour.OnNewGame += () =>
            {
                StartGameBehaviour start = GameManager.HasInstance ? GameManager.Instance.StartGameBehaviour : null;
                if (current != null || start == null || start.LastStartMethod != StartGameBehaviour.StartMethods.TitleMenuFromDeath)
                    return;
                Transform tracking = Var.VRCamera != null ? Var.VRCamera.transform.parent : null;
                Plugin.LoggerInstance.LogInfo("Loading room: back to the title menu after death");
                Create(tracking);
            };
        }

        // Builds the room in world space around a head without a VR rig (the first-start setup menu), facing +Z
        public static void CreateAt(Vector3 headWorld, float floorY)
        {
            LoadingRoom room = Build();
            if (room == null)
                return;
            room.transform.position = new Vector3(headWorld.x, floorY, headWorld.z);
            room.transform.rotation = Quaternion.identity;
        }

        static LoadingRoom Build()
        {
            if (current != null)
                Destroy(current.gameObject);
            try
            {
                GameObject room = new GameObject(Name);
                room.AddComponent<MeshFilter>().sharedMesh = BuildMesh();
                MeshRenderer renderer = room.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new Material[] { RoomMaterial(WallRecord, 0.62f), RoomMaterial(FloorRecord, 0.5f), RoomMaterial(CeilingRecord, 0.45f) };
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                current = room.AddComponent<LoadingRoom>();
                current.torch = AddLight(room.transform, TorchPosition + new Vector3(0.25f, 0.1f, 0f), TorchColor, TorchIntensity, TorchRange);
                AddTorchSprite(room.transform);
                Plugin.LoggerInstance.LogInfo("Loading room built");
                return current;
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogError("Loading room: " + e);
                return null;
            }
        }

        void OnEnable()
        {
            SaveLoadManager.OnLoad += OnLoad;
            StartGameBehaviour.OnNewGame += OnNewGame;
        }

        void OnDisable()
        {
            SaveLoadManager.OnLoad -= OnLoad;
            StartGameBehaviour.OnNewGame -= OnNewGame;
        }

        void OnLoad(SaveData_v1 saveData) { remove = true; }
        // DFU raises OnNewGame when the title menu opens too (StartTitleMenu), so only a new character counts
        void OnNewGame()
        {
            StartGameBehaviour start = GameManager.HasInstance ? GameManager.Instance.StartGameBehaviour : null;
            StartGameBehaviour.StartMethods method = start != null ? start.LastStartMethod : StartGameBehaviour.StartMethods.NewCharacter;
            Plugin.LoggerInstance.LogInfo("Loading room: OnNewGame (" + method + ")");
            if (method != StartGameBehaviour.StartMethods.TitleMenu && method != StartGameBehaviour.StartMethods.TitleMenuFromDeath
                && method != StartGameBehaviour.StartMethods.Void && method != StartGameBehaviour.StartMethods.DoNothing)
                remove = true;
        }

        void LateUpdate()
        {
            DarkenScene();
            if (torch != null)
            {
                float t = Time.realtimeSinceStartup;
                torch.intensity = TorchIntensity * (0.8f + 0.2f * Mathf.PerlinNoise(t * 6f, 0.3f) + 0.06f * Mathf.Sin(t * 23f));
            }
            // Not StateManager.GameInProgress: it turns on as the game scene starts, before any world is loaded
            if (remove)
            {
                Plugin.LoggerInstance.LogInfo("Loading room removed (game loaded)");
                Destroy(gameObject);
                return;
            }
            // Tracking may only start a moment after the rig is built, so keep centring on the head briefly
            if (tracking != null && placeUntil > 0f)
            {
                PlaceAroundHead();
                if (Time.realtimeSinceStartup >= placeUntil)
                {
                    placeUntil = 0f;
                    Plugin.LoggerInstance.LogInfo("Loading room placed: floor (the character's feet) at " + transform.localPosition.y.ToString("0.00") + " m in VRParent, "
                        + "head at " + (Var.VRCamera != null ? Var.VRCamera.transform.localPosition.y.ToString("0.00") : "?") + " m");
                }
            }
        }

        void OnDestroy()
        {
            RestoreScene();
            if (current == this)
                current = null;
        }

        void DarkenScene()
        {
            if (!savedScene)
            {
                savedScene = true;
                savedAmbientMode = RenderSettings.ambientMode;
                savedAmbientLight = RenderSettings.ambientLight;
                savedAmbientIntensity = RenderSettings.ambientIntensity;
                savedFog = RenderSettings.fog;
            }
            // Every frame, in case the game sets them again
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Ambient;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            if (Time.realtimeSinceStartup >= nextLightScan)
            {
                nextLightScan = Time.realtimeSinceStartup + 0.5f;
                foreach (Light light in FindObjectsOfType<Light>())
                {
                    if (light.enabled && !light.transform.IsChildOf(transform))
                    {
                        light.enabled = false;
                        disabledLights.Add(light);
                    }
                }
            }
        }

        void RestoreScene()
        {
            if (!savedScene)
                return;
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.fog = savedFog;
            foreach (Light light in disabledLights)
                if (light != null)
                    light.enabled = true;
            disabledLights.Clear();
            savedScene = false;
        }

        // Where the character's feet are: DFU keeps its eye camera, which the VR head is calibrated to, above
        // them, so this is the floor in game too. The tracking origin isn't always the real floor (seated or
        // standing-without-floor tracking puts it at the head).
        public static bool TryGetFeet(out float y)
        {
            y = 0f;
            CharacterController controller = GameManager.HasInstance ? GameManager.Instance.PlayerController : null;
            if (controller == null)
                return false;
            Transform t = controller.transform;
            y = t.TransformPoint(controller.center).y - controller.height * 0.5f * t.lossyScale.y;
            return true;
        }

        static void AddTorchSprite(Transform parent)
        {
            try
            {
                GameObject sprite = GameObjectHelper.CreateDaggerfallBillboardGameObject(TorchArchive, TorchRecord, parent);
                if (sprite != null)
                    sprite.transform.localPosition = TorchPosition;
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Loading room torch sprite: " + e.Message);
            }
        }

        // Centres the room on the head and turns it to face where the head looks, on the tracking-space floor
        void PlaceAroundHead()
        {
            Camera head = Var.VRCamera;
            if (head == null || head.transform.parent != tracking)
                return;
            Vector3 local = head.transform.localPosition;
            Vector3 forward = head.transform.localRotation * Vector3.forward;
            forward.y = 0f;
            float floor = 0f;
            if (TryGetFeet(out float feet))
                floor = feet - tracking.position.y;
            transform.localPosition = new Vector3(local.x, floor, local.z);
            if (forward.sqrMagnitude > 1e-4f)
                transform.localRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        static Light AddLight(Transform parent, Vector3 position, Color color, float intensity, float range)
        {
            GameObject go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            return light;
        }

        // DFU's own material for a dungeon texture; a generated stone texture if the game's textures aren't there
        static Material RoomMaterial(int record, float fallbackBrightness)
        {
            Material material = null;
            try
            {
                if (DaggerfallUnity.Instance.IsReady)
                    material = DaggerfallUnity.Instance.MaterialReader.GetMaterial(Archive, record);
            }
            catch (System.Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Loading room texture " + Archive + "-" + record + ": " + e.Message);
            }
            if (material != null && material.mainTexture != null)
            {
                material = new Material(material);
                material.mainTexture.wrapMode = TextureWrapMode.Repeat;
                material.mainTextureScale = Vector2.one;
                material.mainTextureOffset = Vector2.zero;
                return material;
            }
            Texture2D stone = DFArt.StoneSlab(64, 64, fallbackBrightness);
            stone.wrapMode = TextureWrapMode.Repeat;
            Material fallback = new Material(Shader.Find("Standard"));
            fallback.mainTexture = stone;
            fallback.SetFloat("_Glossiness", 0f);
            return fallback;
        }

        class MeshBuilder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> UVs = new List<Vector2>();
            public readonly List<int>[] Triangles = { new List<int>(), new List<int>(), new List<int>() };

            // A quad from corner o along u and v, seen from the side `facing` points to. The texture repeats
            // every `tileU` by `tileV` metres along u and v.
            public void Face(int submesh, Vector3 o, Vector3 u, Vector3 v, Vector3 facing, float tileU, float tileV)
            {
                int i = Vertices.Count;
                Vertices.Add(o);
                Vertices.Add(o + u);
                Vertices.Add(o + u + v);
                Vertices.Add(o + v);
                float lu = u.magnitude / tileU, lv = v.magnitude / tileV;
                UVs.Add(new Vector2(0f, 0f));
                UVs.Add(new Vector2(lu, 0f));
                UVs.Add(new Vector2(lu, lv));
                UVs.Add(new Vector2(0f, lv));
                // Unity's front faces wind clockwise as seen: (o, o+u+v, o+u) is seen from -cross(u, v)
                List<int> t = Triangles[submesh];
                if (Vector3.Dot(Vector3.Cross(u, v), facing) < 0f)
                    t.AddRange(new[] { i, i + 2, i + 1, i + 2, i, i + 3 });
                else
                    t.AddRange(new[] { i, i + 1, i + 2, i + 2, i + 3, i });
            }

            // A wall rectangle between x0 and x1 at depth z (or between z0 and z1 at x), from y0 to y1
            public void WallX(float x0, float x1, float z, float y0, float y1, Vector3 facing)
            {
                Face(0, new Vector3(x0, y0, z), new Vector3(x1 - x0, 0f, 0f), new Vector3(0f, y1 - y0, 0f), facing, Tile, Tile * 0.5f);
            }

            public void WallZ(float z0, float z1, float x, float y0, float y1, Vector3 facing)
            {
                Face(0, new Vector3(x, y0, z0), new Vector3(0f, 0f, z1 - z0), new Vector3(0f, y1 - y0, 0f), facing, Tile, Tile * 0.5f);
            }

            public void Flat(int submesh, float x0, float x1, float z0, float z1, float y, Vector3 facing)
            {
                Face(submesh, new Vector3(x0, y, z0), new Vector3(x1 - x0, 0f, 0f), new Vector3(0f, 0f, z1 - z0), facing, Tile, Tile);
            }
        }

        static Mesh BuildMesh()
        {
            MeshBuilder b = new MeshBuilder();
            float w = HalfWidth, d = DoorHalfWidth;

            // Room: floor, ceiling, side walls, front wall
            b.Flat(1, -w, w, Back, Front, 0f, Vector3.up);
            b.Flat(2, -w, w, Back, Front, Height, Vector3.down);
            b.WallZ(Back, Front, -w, 0f, Height, Vector3.right);
            b.WallZ(Back, Front, w, 0f, Height, Vector3.left);
            b.WallX(-w, w, Front, 0f, Height, Vector3.back);
            // Back wall round the doorway
            b.WallX(-w, -d, Back, 0f, Height, Vector3.forward);
            b.WallX(d, w, Back, 0f, Height, Vector3.forward);
            b.WallX(-d, d, Back, DoorHeight, Height, Vector3.forward);

            // Passage beyond the doorway, ending in a wall
            b.Flat(1, -d, d, PassageEnd, Back, 0f, Vector3.up);
            b.Flat(2, -d, d, PassageEnd, Back, DoorHeight, Vector3.down);
            b.WallZ(PassageEnd, Back, -d, 0f, DoorHeight, Vector3.right);
            b.WallZ(PassageEnd, Back, d, 0f, DoorHeight, Vector3.left);
            b.WallX(-d, d, PassageEnd, 0f, DoorHeight, Vector3.forward);

            Mesh mesh = new Mesh { name = Name };
            mesh.SetVertices(b.Vertices);
            mesh.SetUVs(0, b.UVs);
            mesh.subMeshCount = 3;
            for (int s = 0; s < 3; s++)
                mesh.SetTriangles(b.Triangles[s], s);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
