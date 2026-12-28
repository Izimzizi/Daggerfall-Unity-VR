using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // What the dungeon's or interior's hologram shows (AutomapVR), read from DFU's Automap: the discovered models it made
    // of the level, which stand where the level does, so the map's space is the world's; and its markers.
    static class HologramScene
    {
        internal static readonly FieldInfo geometryField = AccessTools.Field(typeof(Automap), "gameobjectGeometry");
        static readonly FieldInfo notesField = AccessTools.Field(typeof(Automap), "gameObjectUserNoteMarkers");
        static readonly FieldInfo teleportersField = AccessTools.Field(typeof(Automap), "gameobjectTeleporterMarkers");
        static readonly FieldInfo connectionField = AccessTools.Field(typeof(Automap), "gameobjectTeleporterConnection");
        static readonly FieldInfo entranceField = AccessTools.Field(typeof(Automap), "gameObjectEntrancePositionCubeMarker");
        static readonly FieldInfo notesListField = AccessTools.Field(typeof(Automap), "listUserNoteMarkers");
        static readonly FieldInfo arrowField = AccessTools.Field(typeof(Automap), "gameobjectPlayerMarkerArrow");

        static GameObject Object(FieldInfo field)
        {
            return field != null && Automap.instance != null ? field.GetValue(Automap.instance) as GameObject : null;
        }

        internal static GameObject Geometry { get { return Object(geometryField); } }

        internal static Transform PlayerTransform
        {
            get
            {
                GameManager game = GameManager.Instance;
                return game != null && game.PlayerObject != null ? game.PlayerObject.transform : null;
            }
        }

        internal static Vector3 Player { get { Transform t = PlayerTransform; return t != null ? t.position : Vector3.zero; } }

        // Which way the player looks on the map (degrees): the head's, which turns without DFU's character
        internal static float Facing
        {
            get
            {
                if (Var.VRCamera != null) return ConsolePose.Yaw(Var.VRCamera.transform.forward, Var.VRCamera.transform.up);
                Transform t = PlayerTransform;
                return t != null ? t.eulerAngles.y : 0f;
            }
        }

        // The floor the player stands on
        internal static float FloorY
        {
            get
            {
                Transform t = PlayerTransform;
                if (t == null) return 0f;
                CharacterController body = t.GetComponent<CharacterController>();
                return t.position.y - (body != null ? body.height / 2f : 0.9f);
            }
        }

        // The discovered part of the level as one mesh, its vertices measured from `origin`
        internal static HologramMesh Build(out Vector3 origin)
        {
            origin = Player;
            GameObject geometry = Geometry;
            if (geometry == null) return null;
            Matrix4x4 toMap = Matrix4x4.Translate(-origin);
            var mesh = new HologramMesh();
            var block = new MaterialPropertyBlock();
            int unreadable = 0;
            foreach (MeshRenderer renderer in geometry.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled) continue;    // not discovered
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Material[] materials = renderer.sharedMaterials;
                Texture[] textures = new Texture[materials.Length];
                bool[] greys = new bool[materials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    textures[i] = materials[i].mainTexture;
                    greys[i] = materials[i].IsKeywordEnabled("RENDER_IN_GRAYSCALE");
                }
                renderer.GetPropertyBlock(block);
                float water = block.isEmpty ? HologramMesh.NoWater : block.GetFloat("_WaterLevel");
                if (!mesh.Add(filter.sharedMesh, toMap * renderer.localToWorldMatrix, textures, greys, water)) unreadable++;
            }
            if (unreadable > 0) Plugin.LoggerInstance.LogWarning("Automap hologram: " + unreadable + " models can't be read");
            return mesh;
        }

        // ---- Markers ----

        // A marker of DFU's shown with its own mesh and colour, larger than it is while the map is small
        internal struct Marker
        {
            public Transform transform;
            public Mesh mesh;
            public Color color;
            public Collider collider;
            // The least size it's shown at (root metres), 0 for its own size
            public float least;
        }

        const float NoteSize = 0.009f, TeleporterSize = 0.013f, EntranceSize = 0.009f;

        internal static readonly List<Marker> Markers = new List<Marker>();
        static int markersFrame = -1;

        // DFU makes and removes them as the player does, so they're read each frame
        internal static List<Marker> FindMarkers()
        {
            if (markersFrame == Time.frameCount) return Markers;
            markersFrame = Time.frameCount;
            Markers.Clear();
            AddMarkers(Object(notesField), NoteSize);
            AddMarkers(Object(teleportersField), TeleporterSize);
            AddMarkers(Object(entranceField), EntranceSize);
            AddMarkers(Object(connectionField), 0f);
            return Markers;
        }

        static void AddMarkers(GameObject parent, float least)
        {
            if (parent == null || !parent.activeInHierarchy) return;
            foreach (MeshRenderer renderer in parent.GetComponentsInChildren<MeshRenderer>())
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Material material = renderer.sharedMaterial;
                if (!renderer.enabled || filter == null || filter.sharedMesh == null || material == null) continue;
                Markers.Add(new Marker
                {
                    transform = renderer.transform, mesh = filter.sharedMesh, least = least, collider = renderer.GetComponent<Collider>(),
                    color = material.HasProperty("_Color") ? material.color : Color.white,
                });
            }
        }

        // ---- Names ----

        // A marker's name, always there to be read: the entrance, the teleporters' two ends and the player's notes
        internal struct Name
        {
            public Transform marker;
            public string text;
        }

        internal static readonly List<Name> Names = new List<Name>();
        // DFU's names for its objects (Automap)
        const string NotePrefix = "UserNoteMarker_", TeleporterEntrance = "- Portal Entrance", TeleporterExit = "- Portal Exit";
        const int LongestName = 26;

        internal static List<Name> FindNames()
        {
            Names.Clear();
            GameObject entrance = Object(entranceField), teleporters = Object(teleportersField), notes = Object(notesField);
            if (entrance != null && entrance.activeInHierarchy) Names.Add(new Name { marker = entrance.transform, text = Say("automapEntranceExit") });
            if (teleporters != null && teleporters.activeInHierarchy)
                foreach (Transform t in teleporters.transform)
                {
                    string key = t.name.EndsWith(TeleporterEntrance) ? "automapTeleporterEntrance" : t.name.EndsWith(TeleporterExit) ? "automapTeleporterExit" : null;
                    if (key != null && t.childCount > 0) Names.Add(new Name { marker = t.GetChild(0), text = Say(key) });
                }
            var texts = notesListField != null && notes != null && notes.activeInHierarchy ? notesListField.GetValue(Automap.instance) as SortedList<int, Automap.NoteMarker> : null;
            if (texts != null)
                foreach (Transform t in notes.transform)
                {
                    int id;
                    Automap.NoteMarker note;
                    if (!t.name.StartsWith(NotePrefix) || !int.TryParse(t.name.Substring(NotePrefix.Length), out id) || !texts.TryGetValue(id, out note) || string.IsNullOrEmpty(note.note)) continue;
                    // (all of it when it's pointed at)
                    string text = note.note.Trim();
                    Names.Add(new Name { marker = t, text = text.Length > LongestName ? text.Substring(0, LongestName - 2).TrimEnd() + ".." : text });
                }
            return Names;
        }

        static readonly Dictionary<string, string> said = new Dictionary<string, string>();

        static string Say(string key)
        {
            string text;
            if (!said.TryGetValue(key, out text)) said[key] = text = TextManager.Instance.GetLocalizedText(key);
            return text;
        }

        internal static bool Entrance(out Vector3 at)
        {
            GameObject cube = Object(entranceField);
            at = cube != null ? cube.transform.position : Vector3.zero;
            return cube != null && cube.activeInHierarchy;
        }

        internal static Collider ArrowCollider
        {
            get { GameObject arrow = Object(arrowField); return arrow != null && arrow.activeInHierarchy ? arrow.GetComponent<Collider>() : null; }
        }

        // ---- Pointing ----

        // The nearest thing shown from a to b: the level below the cutting height, or a marker at the size it's shown.
        // The hit is on DFU's own collider, whose name tells DFU what's pointed at.
        internal static bool Cast(Vector3 a, Vector3 b, float slice, out Vector3 at, out Vector3 normal, out RaycastHit? hit)
        {
            at = normal = Vector3.zero;
            hit = null;
            Vector3 path = b - a;
            float length = path.magnitude;
            if (length < 1e-4f) return false;
            Vector3 d = path / length;
            float nearest = length;
            int layer = 1 << Automap.instance.LayerAutomap;

            float from = 0f, to = length;
            GameObject geometry = Geometry;
            if (geometry != null && HologramFrame.Half(slice - a.y, -d.y, ref from, ref to))
                foreach (RaycastHit h in Physics.RaycastAll(a + d * from, d, to - from, layer, QueryTriggerInteraction.Ignore))
                {
                    if (from + h.distance >= nearest || !h.transform.IsChildOf(geometry.transform)) continue;
                    MeshRenderer renderer = h.collider.GetComponent<MeshRenderer>();
                    if (renderer == null || !renderer.enabled) continue;
                    nearest = from + h.distance;
                    at = h.point;
                    normal = h.normal;
                    hit = h;
                }

            foreach (Marker m in FindMarkers())
                if (m.least > 0f)
                    CastMarker(m.collider, m.least, a, d, ref nearest, ref at, ref normal, ref hit);
            CastMarker(ArrowCollider, AutomapVR.ArrowSize, a, d, ref nearest, ref at, ref normal, ref hit);
            return hit.HasValue;
        }

        static void CastMarker(Collider collider, float least, Vector3 a, Vector3 d, ref float nearest, ref Vector3 at, ref Vector3 normal, ref RaycastHit? hit)
        {
            if (collider == null || !collider.enabled) return;
            Bounds bounds = collider.bounds;
            float radius = Mathf.Max(bounds.extents.magnitude * 0.6f, least * 0.6f / AutomapVR.View.scale);
            float along = Vector3.Dot(bounds.center - a, d);
            float front = along - radius;
            if (along <= 0f || front >= nearest || (a + d * along - bounds.center).sqrMagnitude > radius * radius) return;
            RaycastHit h;
            float far = bounds.extents.magnitude + 1f;
            if (!collider.Raycast(new Ray(bounds.center - d * far, d), out h, far * 2f)) return;
            nearest = Mathf.Max(front, 0f);
            at = a + d * nearest;
            normal = -d;
            hit = h;
        }
    }
}
