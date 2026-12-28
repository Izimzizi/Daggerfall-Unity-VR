using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace DFUVR
{
    // The player's hand model: a set of posed hands, one mesh per pose (open, fist, point, thumbsup, grab),
    // from BepInEx/plugins/Hands/LowPoly_left.glb and LowPoly_right.glb. Those are made by tools/bake_hand.py
    // from Kickin It Studios' Low Poly Hands, which the player brings: the pack may not be shared, so nothing
    // of it is shipped. HandSkeleton shows the pose that fits the controller's buttons.
    //
    // It's made to look like a DOS-era model: flat shaded (every triangle one tone) with a small
    // point-filtered texture: bare skin, the shades of Daggerfall's leather gloves (the unarmed fist,
    // WEAPON10.CIF) for leather gauntlets, and those shades tinted for chain and metal ones.
    //
    // Coordinates follow SteamVRInputBackend's conversion (Z mirrored).
    public class HandModel
    {
        public const string Style = "LowPoly";

        public Mesh[] poses;
        // What each pose collides as (HandContact)
        public HandShape[] shapes;
        public HandShape pointing;
        // Closes the "hold" pose round a carried menu's edge (null when this model's fingers weren't found)
        HandGrasp grasp;
        public string[] poseNames;
        public bool right;
        // The model's pose of SteamVR's wrist bone: where it meets the tracked wrist
        public Vector3 anchorPosition;
        public Quaternion anchorRotation;
        public Vector3 tip;   // the pointing pose's index fingertip, for poking

        public int Pose(string name)
        {
            return Math.Max(0, Array.IndexOf(poseNames, name));
        }

        static readonly HandModel[] cache = new HandModel[2];
        static readonly bool[] failed = new bool[2];

        public static string HandsFolder { get { return Path.Combine(BepInEx.Paths.PluginPath, "Hands"); } }

        // That hand's model, or null when its file is missing or can't be read (the controller is shown then)
        public static HandModel Load(VRHand hand)
        {
            int h = (int)hand;
            if (cache[h] != null || failed[h])
                return cache[h];
            string path = Path.Combine(HandsFolder, Style + (hand == VRHand.Left ? "_left.glb" : "_right.glb"));
            try
            {
                if (!File.Exists(path))
                    throw new FileNotFoundException(path + " wasn't found");
                cache[h] = Read(File.ReadAllBytes(path), Style + " " + hand + " hand", hand == VRHand.Right);
                Plugin.LoggerInstance.LogInfo("Hand model: " + path + ", poses " + string.Join(", ", cache[h].poseNames));
            }
            catch (Exception e)
            {
                failed[h] = true;
                Plugin.LoggerInstance.LogWarning("No hand model (" + e.Message + "); showing the controllers instead");
            }
            return cache[h];
        }

        // Where the model sits on the tracked wrist, in SteamVR's right wrist frame (the left hand mirrors it).
        // Set up in the headset; BepInEx/plugins/Hands/LowPoly.pose.txt can override it ("wrist rotation x y z w",
        // "wrist position x y z").
        static readonly Quaternion DefaultWristRotation = new Quaternion(0.0733588561f, -0.07701836f, -0.0498884581f, 0.9930779f);
        static readonly Vector3 DefaultWristPosition = new Vector3(0.0294835977f, 0.04623747f, -0.00684131542f);
        static bool placementLoaded;
        static Quaternion wristRotation = DefaultWristRotation;
        static Vector3 wristPosition = DefaultWristPosition;

        public void Placement(out Quaternion rotation, out Vector3 position)
        {
            LoadPlacement();
            rotation = right ? wristRotation : new Quaternion(wristRotation.x, -wristRotation.y, -wristRotation.z, wristRotation.w);
            position = right ? wristPosition : new Vector3(-wristPosition.x, wristPosition.y, wristPosition.z);
        }

        static void LoadPlacement()
        {
            if (placementLoaded)
                return;
            placementLoaded = true;
            string path = Path.Combine(HandsFolder, Style + ".pose.txt");
            try
            {
                if (!File.Exists(path))
                    return;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string[] f = raw.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length == 6 && f[0] == "wrist" && f[1] == "rotation")
                        wristRotation = new Quaternion(Float(f[2]), Float(f[3]), Float(f[4]), Float(f[5]));
                    else if (f.Length == 5 && f[0] == "wrist" && f[1] == "position")
                        wristPosition = new Vector3(Float(f[2]), Float(f[3]), Float(f[4]));
                }
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Couldn't read " + path + ": " + e.Message);
            }
        }

        static float Float(string s) { return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture); }

        // Shades from dark to light. Daggerfall's glove shades are from the fist art (its outline greys left
        // out); leather gauntlets are those a little darker.
        public static readonly Color32[] SkinRamp =
        {
            new Color32(96, 62, 46, 255), new Color32(116, 76, 56, 255), new Color32(136, 92, 68, 255), new Color32(154, 106, 80, 255),
            new Color32(170, 120, 92, 255), new Color32(186, 134, 104, 255), new Color32(200, 148, 116, 255), new Color32(214, 162, 130, 255),
        };
        public static readonly Color32[] GloveRamp =
        {
            new Color32(58, 46, 29, 255), new Color32(69, 56, 35, 255), new Color32(83, 71, 44, 255), new Color32(96, 76, 51, 255),
            new Color32(109, 85, 54, 255), new Color32(122, 94, 60, 255), new Color32(134, 103, 65, 255), new Color32(152, 120, 78, 255),
        };
        public static readonly Color32[] LeatherRamp = Array.ConvertAll(GloveRamp, c => (Color32)((Color)c * 0.85f));

        // Texture pixels across one unit of the baked hands' UVs, which spans about 10 cm of hand: pixels of
        // about 1.3 cm, near the pixel weapons' size
        const int TextureSize = 8;

        public static Material CreateMaterial()
        {
            Shader shader = HandSkeleton.Template != null ? HandSkeleton.Template.shader : Shader.Find("Standard");
            Material material = new Material(shader) { name = "DOS glove" };
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness", 0.05f);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            material.mainTexture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            Colour(material, SkinRamp, null);
            return material;
        }

        // Fills the material's texture with dithered shades of the ramp, or of the tint in the ramp's brightness
        public static void Colour(Material material, Color32[] ramp, Color? tint)
        {
            Texture2D texture = material.mainTexture as Texture2D;
            if (texture == null)
                return;
            var pixels = new Color[TextureSize * TextureSize];
            Color reference = ramp[5];
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i % TextureSize, y = i / TextureSize;
                // Mostly the middle-to-light shades (the lighting darkens them), some darker flecks
                int h = Hash(x, y) % 16;
                int shade = h < 2 ? 3 : h < 7 ? 5 : h < 13 ? 6 : 7;
                Color c = ramp[shade];
                if (tint.HasValue)
                    c = tint.Value * (c.grayscale / reference.grayscale);
                c.a = 1f;
                pixels[i] = c;
            }
            texture.SetPixels(pixels);
            texture.Apply(false);
        }

        static int Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 73856093 ^ y * 19349663;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                return (h ^ (h >> 15)) & 0x7fffffff;
            }
        }

        // glTF binary as tools/bake_hand.py writes it: one mesh per pose, the pose names, the anchor and the tip
        // in asset.extras.dfuvr. The meshes are skinned to a single wrist bone at rest, so they're read as
        // plain meshes in the model's space.
        static HandModel Read(byte[] glb, string name, bool right)
        {
            if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67)
                throw new InvalidDataException("not a glTF binary");
            int jsonLength = BitConverter.ToInt32(glb, 12);
            string json = System.Text.Encoding.UTF8.GetString(glb, 20, jsonLength);
            int binStart = 20 + jsonLength + 8;
            int at = 0;
            var doc = (Dictionary<string, object>)Json.Parse(json, ref at);
            var accessors = (List<object>)doc["accessors"];
            var views = (List<object>)doc["bufferViews"];
            Func<int, int, float[]> floats = (accessorIndex, components) => ReadFloats(glb, binStart, (Dictionary<string, object>)accessors[accessorIndex], views, components);

            object extras, dfuvr, poses;
            var asset = doc.ContainsKey("asset") ? Dict(doc["asset"]) : null;
            if (asset == null || !asset.TryGetValue("extras", out extras) || !(extras is Dictionary<string, object>) ||
                !Dict(extras).TryGetValue("dfuvr", out dfuvr) || !Dict(dfuvr).TryGetValue("poses", out poses))
                throw new InvalidDataException("not a set of posed hands from tools/bake_hand.py");
            var roles = Dict(dfuvr);
            var meshes = List(doc["meshes"]);
            var names = List(poses);
            if (names.Count == 0 || names.Count > meshes.Count)
                throw new InvalidDataException("the model names " + names.Count + " poses for " + meshes.Count + " meshes");

            var model = new HandModel { right = right };
            model.poseNames = names.ConvertAll(n => (string)n).ToArray();
            model.poses = new Mesh[names.Count];
            for (int k = 0; k < names.Count; k++)
                model.poses[k] = ReadMesh(floats, Dict(List(Dict(meshes[k])["primitives"])[0]), name + " " + model.poseNames[k]);
            AddHoldPose(model, name);
            var anchor = Dict(roles["anchor"]);
            List<object> t = List(anchor["translation"]), r = List(anchor["rotation"]);
            model.anchorPosition = new Vector3((float)(double)t[0], (float)(double)t[1], -(float)(double)t[2]);
            model.anchorRotation = new Quaternion(-(float)(double)r[0], -(float)(double)r[1], (float)(double)r[2], (float)(double)r[3]);
            List<object> tip = List(roles["tip"]);
            model.tip = new Vector3((float)(double)tip[0], (float)(double)tip[1], -(float)(double)tip[2]);
            model.tip = CentredTip(model);
            model.shapes = new HandShape[model.poses.Length];
            for (int k = 0; k < model.poses.Length; k++)
            {
                bool points = model.poseNames[k] == "point";
                model.shapes[k] = HandShape.FromTriangles(model.poses[k].vertices, points ? model.tip : (Vector3?)null, true);
                if (points) model.pointing = model.shapes[k];
            }
            return model;
        }

        // The pose for carrying a menu by its edge (PanelGrip), "hold": the grab pose, closed round the menu each time
        // one is taken (CloseRound)
        static void AddHoldPose(HandModel model, string name)
        {
            Mesh grab = model.poses[model.Pose("grab")], hold = new Mesh { name = name + " hold" };
            hold.MarkDynamic();
            hold.vertices = grab.vertices;
            hold.uv = grab.uv;
            hold.triangles = grab.triangles;   // (no shared vertices, so it stays flat shaded like the others)
            Array.Resize(ref model.poses, model.poses.Length + 1);
            Array.Resize(ref model.poseNames, model.poseNames.Length + 1);
            model.poses[model.poses.Length - 1] = hold;
            model.poseNames[model.poseNames.Length - 1] = "hold";
            model.grasp = HandGrasp.Create(hold.vertices, model.right);
            if (model.grasp == null)
                Plugin.LoggerInstance.LogWarning(name + ": its fingers weren't found, so it carries menus in its grab pose");
            Quaternion square = Quaternion.identity;
            Vector3 at;
            model.CloseRound(ref square, Surface3D.SlabDepth + Surface3D.PlateHeight, out at);
        }

        // Closes the hold pose round a menu's edge (HandGrasp.Fit)
        public void CloseRound(ref Quaternion hand, float thickness, out Vector3 at, bool console = false)
        {
            Mesh hold = poses[Pose("hold")];
            if (grasp != null)
                hold.vertices = grasp.Fit(ref hand, thickness, out at, console);
            else
            {
                hand = Quaternion.identity;   // the grab pose only has room for it held square
                at = PanelGrip.Palm(right);
            }
            hold.RecalculateNormals();
            hold.RecalculateBounds();
        }

        // Where a thumbstick is along the edge from the hand's middle when its thumb reaches it (HandGrasp.StickAlong)
        public float StickAlong(float inset, float height) { return grasp != null ? grasp.StickAlong(inset, height) : 0.05f; }

        // Lays the hold pose's thumb on a thumbstick (HandGrasp.Thumb)
        public void LayThumb(Vector3 on, Vector3 up)
        {
            if (grasp == null) return;
            Mesh hold = poses[Pose("hold")];
            hold.vertices = grasp.Thumb(on, up);
            hold.RecalculateNormals();
        }

        // The baked tip is the pointing finger's furthest vertex, a corner of its low-poly end, off to one
        // side of the finger. The poke point is put in the middle of the fingertip instead: the centre of
        // the pointing pose's vertices near that end, moved out along the hand to the end itself.
        static Vector3 CentredTip(HandModel model)
        {
            int point = Array.IndexOf(model.poseNames, "point");
            if (point < 0) return model.tip;
            Vector3 forward = (model.tip - model.anchorPosition).normalized;
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (Vector3 v in model.poses[point].vertices)
            {
                // Within the last centimetre of the finger, and near the tip (not another finger)
                if (Vector3.Dot(model.tip - v, forward) < 0.01f && (v - model.tip).sqrMagnitude < 0.025f * 0.025f)
                {
                    sum += v;
                    count++;
                }
            }
            if (count == 0) return model.tip;
            Vector3 centre = sum / count;
            Vector3 tip = centre + forward * Vector3.Dot(model.tip - centre, forward);
            Plugin.LoggerInstance.LogInfo("Hand model " + (model.right ? "right" : "left") + ": fingertip centred "
                + ((tip - model.tip).magnitude * 1000f).ToString("0.0") + " mm from the baked tip (" + count + " vertices)");
            return tip;
        }

        static Mesh ReadMesh(Func<int, int, float[]> floats, Dictionary<string, object> primitive, string name)
        {
            var attributes = Dict(primitive["attributes"]);
            float[] positions = floats(Int(attributes["POSITION"]), 3);
            float[] uvs = floats(Int(attributes["TEXCOORD_0"]), 2);
            float[] indices = floats(Int(primitive["indices"]), 1);

            // Flat shaded: every triangle gets its own three vertices and its face's normal. Z is mirrored
            // (see the class comment), which also flips the winding.
            int triangles = indices.Length / 3;
            var vertices = new Vector3[triangles * 3];
            var normals = new Vector3[triangles * 3];
            var uv = new Vector2[triangles * 3];
            var order = new int[triangles * 3];
            for (int tr = 0; tr < triangles; tr++)
            {
                int[] corner = { (int)indices[tr * 3], (int)indices[tr * 3 + 2], (int)indices[tr * 3 + 1] };
                for (int k = 0; k < 3; k++)
                {
                    int v = corner[k], o = tr * 3 + k;
                    vertices[o] = new Vector3(positions[v * 3], positions[v * 3 + 1], -positions[v * 3 + 2]);
                    uv[o] = new Vector2(uvs[v * 2], 1f - uvs[v * 2 + 1]);
                    order[o] = o;
                }
                Vector3 normal = Vector3.Cross(vertices[tr * 3 + 1] - vertices[tr * 3], vertices[tr * 3 + 2] - vertices[tr * 3]).normalized;
                normals[tr * 3] = normals[tr * 3 + 1] = normals[tr * 3 + 2] = normal;
            }

            Mesh mesh = new Mesh { name = name };
            if (vertices.Length > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = order;
            mesh.RecalculateBounds();
            return mesh;
        }

        static int Int(object value) { return (int)(double)value; }
        static Dictionary<string, object> Dict(object value) { return (Dictionary<string, object>)value; }
        static List<object> List(object value) { return (List<object>)value; }

        // Just enough JSON for glTF: objects, arrays, strings, numbers, true/false/null
        static class Json
        {
            public static object Parse(string s, ref int i)
            {
                Skip(s, ref i);
                char c = s[i];
                if (c == '{')
                {
                    var obj = new Dictionary<string, object>();
                    i++;
                    Skip(s, ref i);
                    if (s[i] == '}') { i++; return obj; }
                    while (true)
                    {
                        Skip(s, ref i);
                        string key = (string)Parse(s, ref i);
                        Skip(s, ref i);
                        i++;   // ':'
                        obj[key] = Parse(s, ref i);
                        Skip(s, ref i);
                        if (s[i++] == '}') return obj;
                    }
                }
                if (c == '[')
                {
                    var list = new List<object>();
                    i++;
                    Skip(s, ref i);
                    if (s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Parse(s, ref i));
                        Skip(s, ref i);
                        if (s[i++] == ']') return list;
                    }
                }
                if (c == '"')
                {
                    var text = new System.Text.StringBuilder();
                    i++;
                    while (s[i] != '"')
                    {
                        if (s[i] == '\\')
                        {
                            i++;
                            char e = s[i];
                            if (e == 'u') { text.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                            else text.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                        }
                        else
                            text.Append(s[i]);
                        i++;
                    }
                    i++;
                    return text.ToString();
                }
                if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
                if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
                if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
            }

            static void Skip(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }
        }

        // An accessor's values as floats (normalized integer types are scaled to 0..1)
        static float[] ReadFloats(byte[] glb, int binStart, Dictionary<string, object> accessor, List<object> views, int components)
        {
            int count = Int(accessor["count"]);
            int type = Int(accessor["componentType"]);
            bool normalized = accessor.ContainsKey("normalized") && accessor["normalized"] is bool && (bool)accessor["normalized"];
            var view = Dict(views[Int(accessor["bufferView"])]);
            int offset = binStart + (view.ContainsKey("byteOffset") ? Int(view["byteOffset"]) : 0) + (accessor.ContainsKey("byteOffset") ? Int(accessor["byteOffset"]) : 0);
            int size = type == 5126 || type == 5125 ? 4 : type == 5123 || type == 5122 ? 2 : 1;
            int stride = view.ContainsKey("byteStride") ? Int(view["byteStride"]) : size * components;
            var values = new float[count * components];
            for (int i = 0; i < count; i++)
                for (int c = 0; c < components; c++)
                {
                    int at = offset + i * stride + c * size;
                    float value;
                    switch (type)
                    {
                        case 5126: value = BitConverter.ToSingle(glb, at); break;
                        case 5125: value = BitConverter.ToUInt32(glb, at); break;
                        case 5123: value = BitConverter.ToUInt16(glb, at); if (normalized) value /= 65535f; break;
                        case 5122: value = BitConverter.ToInt16(glb, at); if (normalized) value /= 32767f; break;
                        case 5121: value = glb[at]; if (normalized) value /= 255f; break;
                        default: value = (sbyte)glb[at]; if (normalized) value /= 127f; break;
                    }
                    values[i * components + c] = value;
                }
            return values;
        }
    }
}
