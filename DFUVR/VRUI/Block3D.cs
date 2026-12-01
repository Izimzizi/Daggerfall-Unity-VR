using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // A RawImage that can be a solid block: its picture is the front face, and with Depth above zero
    // four sides reach back behind it (away from the viewer, the canvas's +Z), each stretched from the
    // picture's own edge pixels and shaded as if lit from above, like Panel3D's keys. Move the object
    // toward the viewer (negative local Z) to raise it off its canvas. The world menus use it for their
    // tiles and keys (WorldMenu) and for the slabs behind them.
    public class Block3D : RawImage
    {
        static readonly Color TopSide = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color LeftSide = new Color(0.72f, 0.72f, 0.72f, 1f);
        static readonly Color RightSide = new Color(0.5f, 0.5f, 0.5f, 1f);
        static readonly Color BottomSide = new Color(0.38f, 0.38f, 0.38f, 1f);

        float sideDepth;

        // How far the sides reach back, in canvas units; 0 is a flat picture
        public float Depth
        {
            get { return sideDepth; }
            set
            {
                if (Mathf.Approximately(value, sideDepth)) return;
                sideDepth = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (sideDepth <= 0f)
            {
                base.OnPopulateMesh(vh);
                return;
            }
            vh.Clear();
            Texture tex = mainTexture;
            Rect r = GetPixelAdjustedRect();
            Rect uv = uvRect;
            float x0 = r.xMin, x1 = r.xMax, y0 = r.yMin, y1 = r.yMax;
            const float front = 0f;
            float back = sideDepth;
            float u0 = uv.xMin, u1 = uv.xMax, v0 = uv.yMin, v1 = uv.yMax;
            // Half a texel inside the edges, so the sides take the picture's own edge pixels
            float eu = tex != null && tex.width > 0 ? Mathf.Min(0.5f / tex.width, Mathf.Abs(u1 - u0) / 2f) : 0f;
            float ev = tex != null && tex.height > 0 ? Mathf.Min(0.5f / tex.height, Mathf.Abs(v1 - v0) / 2f) : 0f;
            Color tint = color;

            // Sides first (top, left, right, bottom; back edge, then front edge), the face last so it's
            // drawn over them: the UI material doesn't write depth
            Side(vh, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front),
                new Vector2(u0, v1 - ev), new Vector2(u1, v1 - ev), tint * TopSide);
            Side(vh, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front),
                new Vector2(u0 + eu, v0), new Vector2(u0 + eu, v1), tint * LeftSide);
            Side(vh, new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x1, y1, front),
                new Vector2(u1 - eu, v1), new Vector2(u1 - eu, v0), tint * RightSide);
            Side(vh, new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, front), new Vector3(x1, y0, front),
                new Vector2(u1, v0 + ev), new Vector2(u0, v0 + ev), tint * BottomSide);

            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0, front), tint, new Vector2(u0, v0));
            vh.AddVert(new Vector3(x0, y1, front), tint, new Vector2(u0, v1));
            vh.AddVert(new Vector3(x1, y1, front), tint, new Vector2(u1, v1));
            vh.AddVert(new Vector3(x1, y0, front), tint, new Vector2(u1, v0));
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }

        // One side: its back edge (a, b) and its front edge (c, d); the UVs run along the edge
        static void Side(VertexHelper vh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Color shade)
        {
            int v = vh.currentVertCount;
            vh.AddVert(a, shade, uvA);
            vh.AddVert(b, shade, uvB);
            vh.AddVert(c, shade, uvB);
            vh.AddVert(d, shade, uvA);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }
    }
}
