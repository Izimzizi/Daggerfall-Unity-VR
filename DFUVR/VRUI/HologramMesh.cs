using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DFUVR
{
    // Joins the automap's or the town's many models into one mesh for the hologram (AutomapVR), a submesh per texture, so
    // a whole dungeon is a few dozen draw calls instead of thousands. Each vertex keeps its water height and whether its
    // part is shown grey (uv1, read by DFUVR/Hologram). No DFU in here, so it can be tried outside the game.
    public class HologramMesh
    {
        public const float NoWater = -100000f;

        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>(), data = new List<Vector2>();
        readonly List<Texture> textures = new List<Texture>();
        readonly List<List<int>> triangles = new List<List<int>>();
        readonly Dictionary<Texture, int> byTexture = new Dictionary<Texture, int>();

        readonly List<Vector3> meshVertices = new List<Vector3>(), meshNormals = new List<Vector3>();
        readonly List<Vector2> meshUvs = new List<Vector2>();
        readonly List<int> meshTriangles = new List<int>();

        // Round everything added
        public Bounds Bounds { get; private set; }

        public int VertexCount { get { return vertices.Count; } }
        public List<Texture> Textures { get { return textures; } }

        List<int> Batch(Texture texture)
        {
            int i;
            if (!byTexture.TryGetValue(texture, out i))
            {
                i = textures.Count;
                byTexture[texture] = i;
                textures.Add(texture);
                triangles.Add(new List<int>());
            }
            return triangles[i];
        }

        // Adds a model where toMap puts it; textures and greys by submesh. False when its mesh can't be read.
        public bool Add(Mesh mesh, Matrix4x4 toMap, Texture[] submeshTextures, bool[] greys, float water)
        {
            if (mesh == null || !mesh.isReadable) return false;
            mesh.GetVertices(meshVertices);
            mesh.GetNormals(meshNormals);
            mesh.GetUVs(0, meshUvs);
            bool hasNormals = meshNormals.Count == meshVertices.Count, hasUvs = meshUvs.Count == meshVertices.Count;
            bool flipped = toMap.determinant < 0f;
            for (int s = 0; s < mesh.subMeshCount && s < submeshTextures.Length; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(meshTriangles, s);
                if (meshTriangles.Count == 0) continue;
                int first = int.MaxValue, last = 0;
                foreach (int t in meshTriangles)
                {
                    if (t < first) first = t;
                    if (t > last) last = t;
                }
                int offset = vertices.Count - first;
                Vector2 extra = new Vector2(water, greys != null && s < greys.Length && greys[s] ? 1f : 0f);
                for (int i = first; i <= last; i++)
                {
                    vertices.Add(toMap.MultiplyPoint3x4(meshVertices[i]));
                    normals.Add(hasNormals ? toMap.MultiplyVector(meshNormals[i]).normalized : Vector3.up);
                    uvs.Add(hasUvs ? meshUvs[i] : Vector2.zero);
                    data.Add(extra);
                }
                List<int> batch = Batch(submeshTextures[s] != null ? submeshTextures[s] : Texture2D.whiteTexture);
                for (int i = 0; i + 2 < meshTriangles.Count; i += 3)
                {
                    batch.Add(meshTriangles[i] + offset);
                    batch.Add(meshTriangles[flipped ? i + 2 : i + 1] + offset);
                    batch.Add(meshTriangles[flipped ? i + 1 : i + 2] + offset);
                }
            }
            return true;
        }

        // The joined mesh, and the same triangles in one submesh for writing depth
        public void Build(out Mesh colour, out Mesh depth)
        {
            colour = new Mesh { name = "DFUVR Hologram", indexFormat = IndexFormat.UInt32 };
            colour.SetVertices(vertices);
            colour.SetNormals(normals);
            colour.SetUVs(0, uvs);
            colour.SetUVs(1, data);
            colour.subMeshCount = textures.Count;
            depth = new Mesh { name = "DFUVR Hologram Depth", indexFormat = IndexFormat.UInt32 };
            depth.SetVertices(vertices);
            depth.SetNormals(normals);
            var all = new List<int>();
            for (int i = 0; i < textures.Count; i++)
            {
                colour.SetTriangles(triangles[i], i, false);
                all.AddRange(triangles[i]);
            }
            depth.SetTriangles(all, 0, false);
            colour.RecalculateBounds();
            Bounds = depth.bounds = colour.bounds;
            colour.UploadMeshData(true);
            depth.UploadMeshData(true);
        }

        // An arrow lying flat, pointing along +Z, about one unit long and 0.2 thick
        public static Mesh Arrow()
        {
            Vector2[] outline = { new Vector2(0f, 0.55f), new Vector2(0.4f, -0.45f), new Vector2(0f, -0.2f), new Vector2(-0.4f, -0.45f) };
            const float Half = 0.1f;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            foreach (float side in new[] { 1f, -1f })
            {
                int start = v.Count;
                foreach (Vector2 p in outline)
                {
                    v.Add(new Vector3(p.x, Half * side, p.y));
                    n.Add(Vector3.up * side);
                }
                // The notch (point 2) is where the two halves meet the tip
                int[] faces = side > 0f ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
                foreach (int f in faces) t.Add(start + f);
            }
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
                Vector3 normal = new Vector3(-(b - a).y, 0f, (b - a).x).normalized;
                int start = v.Count;
                v.Add(new Vector3(a.x, Half, a.y)); v.Add(new Vector3(b.x, Half, b.y));
                v.Add(new Vector3(b.x, -Half, b.y)); v.Add(new Vector3(a.x, -Half, a.y));
                for (int k = 0; k < 4; k++) n.Add(normal);
                t.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            return Finish("DFUVR Hologram Arrow", v, n, null, t);
        }

        // A beam of light standing on the origin: one unit high and wide across its radius, fading out to its top
        public static Mesh Beam()
        {
            const int Sides = 12;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<int>();
            for (int i = 0; i <= Sides; i++)
            {
                float angle = i * Mathf.PI * 2f / Sides;
                Vector3 out1 = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                v.Add(out1); v.Add(out1 + Vector3.up);
                n.Add(out1); n.Add(out1);
                c.Add(Color.white); c.Add(new Color(1f, 1f, 1f, 0f));
                if (i == Sides) break;
                int s = i * 2;
                t.AddRange(new[] { s, s + 1, s + 3, s, s + 3, s + 2 });
            }
            return Finish("DFUVR Hologram Beam", v, n, c, t);
        }

        static Mesh Finish(string name, List<Vector3> v, List<Vector3> n, List<Color> c, List<int> t)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            if (c != null) mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
