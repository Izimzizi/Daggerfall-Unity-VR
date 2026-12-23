using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // Draws what stands in the globe over the automap's console (AutomapConsole; AutomapVR has where it looks and what the
    // hands do): the level or town as one mesh, first only its depth, then its colours, so it looks solid but the room
    // shows through it a little; the town's ground; the player's arrow, DFU's markers, beams of light over the player and
    // the entrance; and names on signs: the town's over their roofs, in a dungeon the entrance's, the teleporters' and the
    // player's notes', and what DFU says about anything else that's pointed at.
    // Everything but the signs is cut to the globe by the shaders (Hologram.cginc).
    class AutomapHologram
    {
        const int DepthQueue = 2996, ColourQueue = 2997, GroundQueue = 2998, GlowQueue = 2999, SignQueue = 3002;

        // Its space, from the middle of the map's level in the globe (HologramView): put there by the console
        readonly Transform root;

        public AutomapHologram(Transform root) { this.root = root; }

        GameObject holo;                // everything of it, on the root
        Transform holoModel;            // the level's or town's mesh
        Vector3 holoOrigin;             // where its vertices are measured from
        bool holoBuiltTown;
        object holoSource;              // the level or town it was made from
        readonly List<Object> holoMade = new List<Object>();   // meshes and materials to destroy with it
        Material holoGroundMaterial, holoPoleMaterial;
        GameObject holoGround, holoPoles;
        Mesh holoGroundMesh, holoPoleMesh;
        Mesh holoArrowMesh, holoBeamMesh, holoSignMesh;
        // A marker or beam: a pooled object with a material of its own
        class HoloPart
        {
            public GameObject go;
            public MeshFilter filter;
            public Material material;
        }
        readonly List<HoloPart> holoMarkers = new List<HoloPart>(), holoBeams = new List<HoloPart>();
        int holoMarkersUsed, holoBeamsUsed;

        class HoloSign
        {
            public GameObject go;
            public Material material;
            public string text;
            public Texture2D texture;
            public int width, height;   // its picture's pixels
        }
        readonly List<HoloSign> holoSigns = new List<HoloSign>();

        public void Destroy()
        {
            ClearHoloModel();
            if (hoverSign != null) holoSigns.Add(hoverSign);
            hoverSign = null;
            foreach (HoloSign s in holoSigns) { Object.Destroy(s.texture); Object.Destroy(s.material); }
            holoSigns.Clear();
            foreach (HoloPart p in holoMarkers) Object.Destroy(p.material);
            foreach (HoloPart p in holoBeams) Object.Destroy(p.material);
            holoMarkers.Clear();
            holoBeams.Clear();
            foreach (Object o in new Object[] { holoGroundMaterial, holoPoleMaterial, holoGroundMesh, holoPoleMesh, holoArrowMesh, holoBeamMesh, holoSignMesh, holo })
                if (o != null) Object.Destroy(o);
        }

        // Once a frame while its window is open, after the globe is in its place. grown: how far it has opened (0 to 1)
        public void Draw(UserInterfaceWindow window, float grown)
        {
            bool rebuild = AutomapVR.Place(window, root, grown);
            bool town = AutomapVR.ShowsTown;
            if (holo == null)
            {
                holo = new GameObject("Models");
                holo.transform.SetParent(root, false);
                holoArrowMesh = HologramMesh.Arrow();
                holoBeamMesh = HologramMesh.Beam();
            }
            object source = town ? (object)HologramTown.Location : HologramScene.Geometry;
            // A level is made anew each time the map opens (more of it may be discovered); a town only once
            bool stale = holoBuiltTown != town || !ReferenceEquals(source, holoSource) || holoModel == null;
            if (stale || (rebuild && !town)) BuildHoloModel(town, source);
            else if (rebuild) HologramTown.Refresh();

            HologramView view = AutomapVR.View;
            float stretch = AutomapVR.Frame.Stretch(view.scale);
            Vector3 scale = new Vector3(view.scale, view.scale * stretch, view.scale);
            holoModel.localPosition = AutomapVR.MapToRoot.MultiplyPoint3x4(holoOrigin);
            holoModel.localRotation = view.Rotation;
            holoModel.localScale = scale;

            UpdateHoloGround(town, view, scale);
            UpdateHoloMarkers(town, view, stretch);

            // What the pointer is at: lit in the town, its name brought forward
            Shader.SetGlobalVector("_DFUVRHoloTypeScale", Vector4.zero);
            Matrix4x4 lit = Matrix4x4.zero;
            int sign = -1;
            AutomapVR.Pick pick;
            bool any = AutomapVR.Pointed(out pick);
            if (town)
            {
                Texture2D types = HologramTown.Types;
                if (types != null)
                {
                    Shader.SetGlobalTexture("_DFUVRHoloTypes", types);
                    Shader.SetGlobalVector("_DFUVRHoloTypeScale", new Vector4(HologramTown.CanvasPerMetre / types.width, HologramTown.CanvasPerMetre / types.height, 0f, 1f));
                }
                lit = HologramTown.PointedBox(pick, any, out sign);
            }
            Shader.SetGlobalMatrix("_DFUVRHoloPick", lit);
            AutomapVR.PointedSign = sign >= 0 ? HologramTown.Signs[sign].plate : -1;
            string hover = any ? AutomapVR.HoverText : null;
            labels.Clear();
            if (town)
                foreach (HologramTown.Sign s in HologramTown.Signs)
                    labels.Add(new Label { text = HologramTown.NameOf(s), at = AutomapVR.MapToRoot.MultiplyPoint3x4(s.roof), pole = SignPole });
            else
                foreach (HologramScene.Name n in HologramScene.FindNames())
                {
                    if (any && pick.hit.HasValue && pick.hit.Value.transform == n.marker) sign = labels.Count;
                    labels.Add(new Label { text = n.text, at = AutomapVR.MapToRoot.MultiplyPoint3x4(n.marker.position), pole = NamePole });
                }
            // Its own sign says it, a long note's all of it
            if (!town && sign >= 0 && !string.IsNullOrEmpty(hover)) labels[sign] = new Label { text = hover, at = labels[sign].at, pole = NamePole };
            UpdateHoloSigns(sign, town || sign >= 0 ? null : hover, pick.place);
        }

        // ---- The models ----

        Material HoloMaterial(string name, Shader shader, int queue)
        {
            Material m = new Material(shader) { name = "DFUVR " + name, renderQueue = queue };
            holoMade.Add(m);
            return m;
        }

        void ClearHoloModel()
        {
            foreach (Object o in holoMade) if (o != null) Object.Destroy(o);
            holoMade.Clear();
            if (holoModel != null) Object.Destroy(holoModel.gameObject);
            holoModel = null;
            holoSource = null;
        }

        internal static GameObject MeshChild(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return go;
        }

        void BuildHoloModel(bool town, object source)
        {
            float start = Time.realtimeSinceStartup;
            ClearHoloModel();
            HologramMesh made = town ? HologramTown.Build(out holoOrigin) : HologramScene.Build(out holoOrigin);
            holoBuiltTown = town;
            AutomapVR.Extent = null;
            holoSource = source;
            holoModel = new GameObject(town ? "Town" : "Level").transform;
            holoModel.SetParent(holo.transform, false);
            if (made == null || made.VertexCount == 0)
            {
                Plugin.LoggerInstance.LogInfo("Automap hologram: nothing to show yet");
                return;
            }
            Mesh colour, depth;
            made.Build(out colour, out depth);
            Vector3 least = made.Bounds.min + holoOrigin, most = made.Bounds.max + holoOrigin;
            AutomapVR.Extent = Rect.MinMaxRect(least.x, least.z, most.x, most.z);
            holoMade.Add(colour);
            holoMade.Add(depth);
            Material depthMaterial = HoloMaterial("Hologram Depth", VRShaders.Hologram, DepthQueue);
            depthMaterial.SetFloat("_DepthOnly", 1f);
            depthMaterial.SetFloat("_ColorMask", 0f);
            depthMaterial.SetFloat("_ZWrite", 1f);
            Material[] materials = new Material[made.Textures.Count];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = HoloMaterial("Hologram " + i, VRShaders.Hologram, ColourQueue);
                materials[i].mainTexture = made.Textures[i];
            }
            MeshChild("Depth", holoModel, depth, depthMaterial);
            MeshChild("Colours", holoModel, colour, materials);
            Plugin.LoggerInstance.LogInfo("Automap hologram: " + (town ? "town" : "level") + ", " + made.VertexCount + " vertices, " + materials.Length +
                " textures, " + Mathf.RoundToInt((Time.realtimeSinceStartup - start) * 1000f) + " ms");
        }

        // ---- The ground ----

        // A flat picture over a rect of a mesh's x and y
        static void SetQuad(Mesh mesh, Rect r)
        {
            mesh.vertices = new[] { new Vector3(r.xMin, r.yMin, 0f), new Vector3(r.xMin, r.yMax, 0f), new Vector3(r.xMax, r.yMax, 0f), new Vector3(r.xMax, r.yMin, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
        }

        // The town's terrain
        void UpdateHoloGround(bool shown, HologramView view, Vector3 scale)
        {
            if (holoGround == null)
            {
                if (!shown || VRShaders.HologramGround == null) return;
                holoGroundMaterial = new Material(VRShaders.HologramGround) { name = "DFUVR Hologram Ground", renderQueue = GroundQueue };
                holoGroundMesh = new Mesh { name = "DFUVR Hologram Ground" };
                holoGround = MeshChild("Ground", holo.transform, holoGroundMesh, holoGroundMaterial);
                holoGroundMesh.vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 0f) };
                holoGroundMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                holoGroundMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                holoGroundMesh.RecalculateBounds();
            }
            if (holoGround.activeSelf != shown) holoGround.SetActive(shown);
            if (!shown) return;
            Rect r = HologramTown.Ground(holoGroundMaterial);
            Transform t = holoGround.transform;
            t.localPosition = AutomapVR.MapToRoot.MultiplyPoint3x4(new Vector3(r.x, 0f, r.y));
            t.localRotation = view.Rotation;
            t.localScale = new Vector3(r.width * scale.x, 1f, r.height * scale.z);
        }

        // ---- Markers and beams ----

        HoloPart Part(List<HoloPart> pool, ref int used, string name, Shader shader, int queue, Mesh mesh)
        {
            HoloPart p;
            if (used < pool.Count) p = pool[used];
            else
            {
                p = new HoloPart { material = new Material(shader) { name = "DFUVR Hologram " + name, renderQueue = queue } };
                p.go = MeshChild(name, holo.transform, mesh, p.material);
                p.filter = p.go.GetComponent<MeshFilter>();
                pool.Add(p);
            }
            used++;
            if (p.filter.sharedMesh != mesh) p.filter.sharedMesh = mesh;
            if (!p.go.activeSelf) p.go.SetActive(true);
            return p;
        }

        static void PutAway(List<HoloPart> pool, int used)
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].go.activeSelf) pool[i].go.SetActive(false);
        }

        HoloPart SolidPart(Mesh mesh, Color color)
        {
            HoloPart p = Part(holoMarkers, ref holoMarkersUsed, "Marker", VRShaders.Hologram, ColourQueue, mesh);
            p.material.SetFloat("_Level", 0f);
            p.material.SetFloat("_ZWrite", 1f);
            p.material.color = new Color(color.r, color.g, color.b, 1f);
            return p;
        }

        // A beam of light on a map point, straight up from the map's floor (root metres)
        void AddBeam(Vector3 map, HologramView view, float height, float radius, Color color)
        {
            if (VRShaders.HologramGlow == null) return;
            HoloPart p = Part(holoBeams, ref holoBeamsUsed, "Beam", VRShaders.HologramGlow, GlowQueue, holoBeamMesh);
            p.material.color = color;
            Transform t = p.go.transform;
            t.localPosition = AutomapVR.MapToRoot.MultiplyPoint3x4(map);
            t.localRotation = view.Rotation;
            t.localScale = new Vector3(radius, height, radius);
        }

        void UpdateHoloMarkers(bool town, HologramView view, float stretch)
        {
            holoMarkersUsed = holoBeamsUsed = 0;
            Vector3 player = town ? HologramTown.Player : HologramScene.Player;

            // The player: an arrow the way they look, never smaller than ArrowSize, and a red beam as on DFU's map
            HoloPart arrow = SolidPart(holoArrowMesh, new Color(1f, 0.3f, 0.16f));
            Transform t = arrow.go.transform;
            float size = Mathf.Max(AutomapVR.ArrowSize, 1.5f * view.scale);
            Vector3 up = view.Rotation * Vector3.up;
            // In the town it stands clear of the roofs near it
            float over = town ? Mathf.Min(0.02f, 6f * view.scale * stretch) : 0f;
            t.localPosition = AutomapVR.MapToRoot.MultiplyPoint3x4(player) + up * over;
            t.localRotation = view.Rotation * Quaternion.Euler(0f, HologramScene.Facing, 0f);
            t.localScale = Vector3.one * size;
            AddBeam(player, view, 0.055f, 0.0013f, new Color(1f, 0.25f, 0.15f, 0.8f));
            if (!town)
            {
                Vector3 at;
                if (HologramScene.Entrance(out at)) AddBeam(at, view, 0.055f, 0.0013f, new Color(0.25f, 1f, 0.35f, 0.8f));
                // What DFU's buttons turn the map about
                if (Automap.instance != null)
                {
                    Vector3 pivot = Automap.instance.RotationPivotAxisPosition;
                    if (new Vector2(pivot.x - player.x, pivot.z - player.z).magnitude > 1f)
                        AddBeam(new Vector3(pivot.x, AutomapVR.Frame.baseY, pivot.z), view, 0.035f, 0.0008f, new Color(0.35f, 0.5f, 1f, 0.7f));
                }
                foreach (HologramScene.Marker m in HologramScene.FindMarkers())
                {
                    Transform marker = SolidPart(m.mesh, m.color).go.transform;
                    marker.localPosition = AutomapVR.MapToRoot.MultiplyPoint3x4(m.transform.position);
                    marker.localRotation = view.Rotation * m.transform.rotation;
                    Vector3 shown = m.transform.lossyScale * view.scale;
                    if (m.least > 0f)
                    {
                        float largest = Mathf.Max(shown.x, Mathf.Max(shown.y, shown.z));
                        if (largest > 1e-7f && largest < m.least) shown *= m.least / largest;
                    }
                    else
                    {
                        // The line between two teleporters: only thicker
                        shown.x = Mathf.Max(shown.x, 0.0012f);
                        shown.z = Mathf.Max(shown.z, 0.0012f);
                    }
                    marker.localScale = shown;
                }
            }
            PutAway(holoMarkers, holoMarkersUsed);
            PutAway(holoBeams, holoBeamsUsed);
        }

        // ---- Names ----

        // Root metres per letter pixel, also for the one pointed at; how far over its roof a sign stands
        const float SignPixel = 0.001f, SignPointed = 0.0015f, SignPole = 0.007f, NamePole = 0.02f;

        // A name's sign: its letters on dark stone with a light edge
        static Texture2D SignPicture(string text, out int w, out int h)
        {
            w = h = 0;
            Texture2D letters = DFArt.Text(text);
            Color32[] from = DFArt.TextPixels(letters);
            if (from == null) return null;
            const int Side = 3, Ends = 2;
            w = letters.width + Side * 2;
            h = letters.height + Ends * 2;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    pixels[y * w + x] = edge ? new Color32(120, 104, 72, 255) : new Color32(26, 23, 20, 255);
                }
            for (int y = 0; y < letters.height; y++)
                for (int x = 0; x < letters.width; x++)
                    if (from[y * letters.width + x].a > 127)
                        pixels[(y + Ends) * w + x + Side] = new Color32(243, 231, 176, 255);
            return DFArt.SmoothCopy(pixels, w, h, "DFUVR Sign", TextureWrapMode.Clamp);
        }

        // Signs stand up and face the eyes, all at the same angle: how they're turned, and the turn their places over
        // each other were worked out for (renewed once the eyes have gone round a few degrees, so they don't hop about
        // with every small movement of the head)
        Quaternion signsLaid = Quaternion.identity;

        // A name to show and what it stands on (root space), and how far over that
        struct Label
        {
            public string text;
            public Vector3 at;
            public float pole;
        }
        readonly List<Label> labels = new List<Label>();

        // pointed: which of the labels the pointer is at, or -1; hover: what's said about something without one
        void UpdateHoloSigns(int pointed, string hover, Vector3 hoverAt)
        {
            int count = labels.Count;
            for (int i = count; i < holoSigns.Count; i++)
                if (holoSigns[i].go.activeSelf) holoSigns[i].go.SetActive(false);
            bool any = count > 0 || !string.IsNullOrEmpty(hover);
            if (holoPoles != null && holoPoles.activeSelf != any) holoPoles.SetActive(any);
            if (hoverSign != null && string.IsNullOrEmpty(hover) && hoverSign.go.activeSelf) hoverSign.go.SetActive(false);
            if (!any) return;
            if (holoSignMesh == null)
            {
                // A unit wide and high on the middle of its lower edge, facing the viewer
                holoSignMesh = new Mesh { name = "DFUVR Sign" };
                SetQuad(holoSignMesh, new Rect(-0.5f, 0f, 1f, 1f));
            }
            if (holoPoles == null)
            {
                holoPoleMaterial = VRShaders.MenuMaterial("DFUVR Sign Poles", SignQueue);
                holoPoleMaterial.color = new Color(0.75f, 0.66f, 0.45f, 1f);
                holoPoleMesh = new Mesh { name = "DFUVR Sign Poles" };
                holoPoleMesh.MarkDynamic();
                holoPoles = MeshChild("Sign Poles", holo.transform, holoPoleMesh, holoPoleMaterial);
            }

            Vector3 eye = root.InverseTransformPoint(Var.VRCamera.transform.position);
            HologramFrame frame = AutomapVR.Frame;
            Vector3 look = frame.Centre - eye;
            // (upright, however the map in the globe leans)
            Quaternion facing = Quaternion.LookRotation(look.sqrMagnitude > 1e-4f ? look : Vector3.forward, root.InverseTransformDirection(root.parent.up));
            if (Quaternion.Angle(facing, signsLaid) > 7f) signsLaid = facing;
            Quaternion flat = Quaternion.Inverse(signsLaid);

            var taken = new List<Rect>();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (i >= holoSigns.Count) holoSigns.Add(NewSign());
                HoloSign sign = holoSigns[i];
                Vector3 roof = labels[i].at;
                bool show = frame.Inside(roof) > 0f && SetText(sign, labels[i].text);
                float lift = 0f;
                if (show)
                {
                    // Over its roof, or higher where another sign is; the crowded ones aren't shown (pointing at the
                    // building shows its own)
                    float w = sign.width * SignPixel, h = sign.height * SignPixel;
                    Vector3 seen = flat * roof;
                    Rect at = new Rect(seen.x - w / 2f, seen.y + labels[i].pole, w, h);
                    bool free = false;
                    for (int step = 0; step < 4 && !free; step++)
                    {
                        free = true;
                        foreach (Rect other in taken)
                            if (at.Overlaps(other)) { free = false; break; }
                        if (!free) at.y += h + 0.001f;
                    }
                    lift = at.y - seen.y;
                    if (free) taken.Add(at);
                    else if (i == pointed) lift = labels[i].pole;
                    else show = false;
                }
                // The one pointed at is larger, in front of the others
                Stand(sign, show, roof, lift, i == pointed, facing, vertices, triangles);
            }
            if (!string.IsNullOrEmpty(hover))
            {
                if (hoverSign == null) hoverSign = NewSign();
                Stand(hoverSign, SetText(hoverSign, hover), hoverAt, 0.022f, true, facing, vertices, triangles);
            }
            holoPoleMesh.Clear();
            holoPoleMesh.SetVertices(vertices);
            var white = new List<Color>(vertices.Count);
            for (int i = 0; i < vertices.Count; i++) white.Add(Color.white);
            holoPoleMesh.SetColors(white);
            holoPoleMesh.SetTriangles(triangles, 0);
            holoPoleMesh.RecalculateBounds();
        }

        // What DFU says about something pointed at that has no name of its own there
        HoloSign hoverSign;

        HoloSign NewSign()
        {
            HoloSign made = new HoloSign { material = VRShaders.MenuMaterial("DFUVR Sign", SignQueue) };
            made.go = MeshChild("Sign", holo.transform, holoSignMesh, made.material);
            made.go.SetActive(false);
            return made;
        }

        // False when there's nothing to write
        static bool SetText(HoloSign sign, string text)
        {
            if (text != sign.text)
            {
                sign.text = text;
                if (sign.texture != null) Object.Destroy(sign.texture);
                sign.texture = string.IsNullOrEmpty(text) ? null : SignPicture(text, out sign.width, out sign.height);
                sign.material.mainTexture = sign.texture;
            }
            return sign.texture != null;
        }

        // A sign on its pole over a place in the hologram, facing the eyes
        static void Stand(HoloSign sign, bool show, Vector3 foot, float lift, bool forward, Quaternion facing, List<Vector3> vertices, List<int> triangles)
        {
            if (sign.go.activeSelf != show) sign.go.SetActive(show);
            if (!show) return;
            Vector3 up = facing * Vector3.up, side = facing * Vector3.right * 0.0004f, nearer = facing * Vector3.back * (forward ? 0.012f : 0f);
            float pixel = forward ? SignPointed : SignPixel;
            Transform t = sign.go.transform;
            t.localPosition = foot + up * lift + nearer;
            t.localRotation = facing;
            t.localScale = new Vector3(sign.width * pixel, sign.height * pixel, 1f);
            int v = vertices.Count;
            Vector3 top = foot + up * lift + nearer;
            vertices.Add(foot - side); vertices.Add(top - side); vertices.Add(top + side); vertices.Add(foot + side);
            triangles.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
        }
    }
}