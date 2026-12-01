using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // A leather belt round the player's waist, in the same chunky pixels as the weapons: a band of voxels
    // round the body (Var.body), a pixel thick and BandHeight pixels tall, with a metal buckle at the front.
    // It sits at the sheath's height, and is as wide as it needs to be for the sheath to hang on it, so the
    // scabbard or belt loop hangs from it; it is rebuilt when the sheath moves (SheathPlacer).
    public class Belt : MonoBehaviour
    {
        // Metres: a voxel, the waist's depth (front to back) and how far behind the eyes its middle is
        const float Pixel = 0.012f;
        const float HalfDepth = 0.11f;
        const float CentreBack = 0.04f;
        const float MinHalfWidth = 0.13f, MaxHalfWidth = 0.25f;
        const int BandHeight = 3;

        static readonly Color32 Edge = new Color32(52, 32, 18, 255);
        static readonly Color32[] Leather = { new Color32(78, 49, 27, 255), new Color32(97, 62, 34, 255), new Color32(88, 56, 30, 255) };
        static readonly Color32 Buckle = new Color32(150, 124, 60, 255), BuckleDark = new Color32(104, 84, 40, 255);

        MeshFilter filter;
        float builtHalfWidth = -1f;
        Material material;

        public static void Create(Transform body)
        {
            GameObject go = new GameObject("Belt");
            go.transform.SetParent(body, false);
            go.AddComponent<Belt>();
        }

        void Awake()
        {
            filter = gameObject.AddComponent<MeshFilter>();
            MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            material = VoxelMesh.NewMaterial("Belt");
            renderer.sharedMaterial = material;
        }

        void LateUpdate()
        {
            if (Var.sphereObject == null || transform.parent == null) return;
            Vector3 sheath = transform.parent.InverseTransformPoint(Var.sphereObject.transform.position);
            transform.localPosition = new Vector3(0f, sheath.y, -CentreBack);
            transform.localRotation = Quaternion.identity;
            // Wide enough to pass through the sheath (on an ellipse HalfDepth deep round the middle)
            float z = (sheath.z + CentreBack) / HalfDepth;
            float halfWidth = Mathf.Abs(sheath.x) / Mathf.Sqrt(Mathf.Max(0.2f, 1f - z * z));
            halfWidth = Mathf.Clamp(Mathf.Round(halfWidth / Pixel) * Pixel, MinHalfWidth, MaxHalfWidth);
            if (Mathf.Abs(halfWidth - builtHalfWidth) > 0.001f)
                Build(halfWidth);
        }

        void Build(float halfWidth)
        {
            builtHalfWidth = halfWidth;
            var voxels = new Dictionary<Vector3Int, Color32>();
            int nx = Mathf.CeilToInt(halfWidth / Pixel) + 1, nz = Mathf.CeilToInt(HalfDepth / Pixel) + 1;
            for (int ix = -nx; ix <= nx; ix++)
                for (int iz = -nz; iz <= nz; iz++)
                {
                    // On the ellipse's edge, a voxel thick: inside it, with a neighbour outside
                    if (!Inside(ix, iz, halfWidth)) continue;
                    if (Inside(ix + 1, iz, halfWidth) && Inside(ix - 1, iz, halfWidth) && Inside(ix, iz + 1, halfWidth) && Inside(ix, iz - 1, halfWidth))
                        continue;
                    bool front = iz > 0 && Mathf.Abs(ix) <= 2;
                    for (int iy = 0; iy < BandHeight; iy++)
                    {
                        Color32 colour;
                        if (front)
                            colour = Mathf.Abs(ix) == 2 || iy != 1 ? Buckle : BuckleDark;
                        else if (iy == 0 || iy == BandHeight - 1)
                            colour = (ix + iz) % 4 == 0 ? Edge : Leather[0];
                        else
                            colour = Leather[((ix * 7 + iz * 13) & 3) % 3];
                        voxels[new Vector3Int(ix, iy - BandHeight / 2, iz)] = colour;
                    }
                    // The buckle's frame stands a pixel proud: its outline in front of the band
                    if (front)
                        for (int iy = 0; iy < BandHeight; iy++)
                            if (Mathf.Abs(ix) == 2 || iy == 0 || iy == BandHeight - 1)
                                voxels[new Vector3Int(ix, iy - BandHeight / 2, iz + 1)] = Buckle;
                }
            if (filter.sharedMesh != null) Destroy(filter.sharedMesh);
            filter.sharedMesh = VoxelMesh.Build(voxels, Pixel, material, "Belt");
        }

        static bool Inside(int ix, int iz, float halfWidth)
        {
            float x = ix * Pixel / halfWidth, z = iz * Pixel / HalfDepth;
            return x * x + z * z <= 1f;
        }
    }

    // Meshes of coloured cubes: only faces with no cube beside them, each the flat colour of its cube
    // (a texel of a small palette texture, point filtered)
    public static class VoxelMesh
    {
        public static Material NewMaterial(string name)
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null && HandSkeleton.Template != null)
                shader = HandSkeleton.Template.shader;
            Material material = new Material(shader) { name = "Voxels " + name };
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            return material;
        }

        static readonly Vector3Int[] Directions =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 1, 0),
            new Vector3Int(0, -1, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        // Builds the mesh (centred on the cells' grid, size metres a cell) and gives the material its palette
        public static Mesh Build(Dictionary<Vector3Int, Color32> voxels, float size, Material material, string name)
        {
            var palette = new List<Color32>();
            var index = new Dictionary<int, int>();
            foreach (Color32 c in voxels.Values)
            {
                int key = c.r | c.g << 8 | c.b << 16;
                if (!index.ContainsKey(key)) { index[key] = palette.Count; palette.Add(c); }
            }
            int width = Mathf.Max(1, palette.Count);
            Texture2D texture = new Texture2D(width, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Color32[] texels = new Color32[width];
            for (int i = 0; i < palette.Count; i++) texels[i] = palette[i];
            texture.SetPixels32(texels);
            texture.Apply(false, true);
            if (material.mainTexture != null) Object.Destroy(material.mainTexture);
            material.mainTexture = texture;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (KeyValuePair<Vector3Int, Color32> voxel in voxels)
            {
                Color32 c = voxel.Value;
                Vector2 uv = new Vector2((index[c.r | c.g << 8 | c.b << 16] + 0.5f) / width, 0.5f);
                Vector3 centre = new Vector3(voxel.Key.x, voxel.Key.y, voxel.Key.z) * size;
                foreach (Vector3Int d in Directions)
                {
                    if (voxels.ContainsKey(voxel.Key + d)) continue;
                    Vector3 n = new Vector3(d.x, d.y, d.z);
                    // Two axes across the face
                    Vector3 u = d.x != 0 ? Vector3.forward : Vector3.right;
                    Vector3 v = Vector3.Cross(n, u);
                    Vector3 f = centre + n * size * 0.5f;
                    float h = size * 0.5f;
                    int i = vertices.Count;
                    vertices.Add(f - u * h - v * h); vertices.Add(f + u * h - v * h);
                    vertices.Add(f + u * h + v * h); vertices.Add(f - u * h + v * h);
                    for (int k = 0; k < 4; k++) { normals.Add(n); uvs.Add(uv); }
                    // Front face is the one Cross(b - a, c - a) points out of
                    if (Vector3.Dot(Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]), n) >= 0f)
                        triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                    else
                        triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                }
            }
            Mesh mesh = new Mesh { name = "Voxels " + name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
