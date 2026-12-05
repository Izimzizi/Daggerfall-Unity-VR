using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // A RawImage that can be a solid block: its picture is the front face, and with Depth above zero
    // four sides reach back behind it (away from the viewer, the canvas's +Z), each stretched from the
    // picture's own edge pixels and shaded as if lit from above, like Panel3D's keys. Move the object
    // toward the viewer (negative local Z) to raise it off its canvas. The world menus use it for their
    // tiles and keys (WorldMenu) and for the slabs behind them.
    public class Block3D : PixelImage
    {
        static readonly Color TopSide = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color LeftSide = new Color(0.72f, 0.72f, 0.72f, 1f);
        static readonly Color RightSide = new Color(0.5f, 0.5f, 0.5f, 1f);
        static readonly Color BottomSide = new Color(0.38f, 0.38f, 0.38f, 1f);
        // Chamfers face half toward the viewer: between the face and the side below
        static readonly Color TopChamfer = new Color(1.15f, 1.15f, 1.15f, 1f);
        static readonly Color LeftChamfer = new Color(0.9f, 0.9f, 0.9f, 1f);
        static readonly Color RightChamfer = new Color(0.68f, 0.68f, 0.68f, 1f);
        static readonly Color BottomChamfer = new Color(0.58f, 0.58f, 0.58f, 1f);

        float sideDepth;

        // Raised, it's drawn solid (VRShaders.SolidUI: opaque and depth-writing, the picture's see-through
        // pixels cut out), so no side or face shows through another at any angle; flat, the canvas's own material
        static Material solid;

        public override Material material
        {
            get
            {
                if (sideDepth > 0f)
                {
                    if (solid == null && VRShaders.SolidUI != null)
                        solid = VRShaders.SolidMaterial("DFUVR Solid Block", 3000, 0.5f, "UI/Default");
                    if (solid != null) return solid;
                }
                return base.material;
            }
            set { base.material = value; }
        }

        // Solid sides show a band of the picture as deep as the side, like a block cut from it (for
        // plain stone); otherwise each side stretches the picture's edge pixels (for pictures with a
        // border or an icon, whose middle shouldn't show on the sides)
        public bool SolidSides;

        // With solid sides: the front edges are chamfered this far (canvas units), the picture running
        // on over the chamfer
        public float Chamfer
        {
            get { return chamfer; }
            set
            {
                if (Mathf.Approximately(value, chamfer)) return;
                chamfer = value;
                SetVerticesDirty();
            }
        }
        float chamfer;

        // How far the sides reach back, in canvas units; 0 is a flat picture
        public float Depth
        {
            get { return sideDepth; }
            set
            {
                if (Mathf.Approximately(value, sideDepth)) return;
                bool wasRaised = sideDepth > 0f;
                sideDepth = value;
                SetVerticesDirty();
                if (wasRaised != value > 0f) SetMaterialDirty();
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

            if (SolidSides)
            {
                float c = Mathf.Clamp(Chamfer, 0f, Mathf.Min(back * 0.8f, r.width / 2f, r.height / 2f));
                float sideFront = front + c;
                // How far into the picture a side's band reaches, in UV
                float bu = Mathf.Abs(u1 - u0) * Mathf.Min(1f, back / Mathf.Max(1e-5f, r.width));
                float bv = Mathf.Abs(v1 - v0) * Mathf.Min(1f, back / Mathf.Max(1e-5f, r.height));
                Side(vh, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, sideFront), new Vector3(x0, y1, sideFront),
                    new Vector2(u0, v1 - bv), new Vector2(u1, v1 - bv), new Vector2(u1, v1), new Vector2(u0, v1), tint * TopSide);
                Side(vh, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, sideFront), new Vector3(x0, y0, sideFront),
                    new Vector2(u0 + bu, v0), new Vector2(u0 + bu, v1), new Vector2(u0, v1), new Vector2(u0, v0), tint * LeftSide);
                Side(vh, new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, sideFront), new Vector3(x1, y1, sideFront),
                    new Vector2(u1 - bu, v1), new Vector2(u1 - bu, v0), new Vector2(u1, v0), new Vector2(u1, v1), tint * RightSide);
                Side(vh, new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, sideFront), new Vector3(x1, y0, sideFront),
                    new Vector2(u1, v0 + bv), new Vector2(u0, v0 + bv), new Vector2(u0, v0), new Vector2(u1, v0), tint * BottomSide);
                if (c <= 0f)
                {
                    AddFace(vh, x0, x1, y0, y1, front, u0, u1, v0, v1, tint);
                    return;
                }
                // The chamfers (the picture running on over them, shaded between the face and the side
                // below), then the face, inset by the chamfer
                float xi0 = x0 + c, xi1 = x1 - c, yi0 = y0 + c, yi1 = y1 - c;
                float ui0 = Mathf.Lerp(u0, u1, c / r.width), ui1 = Mathf.Lerp(u1, u0, c / r.width);
                float vi0 = Mathf.Lerp(v0, v1, c / r.height), vi1 = Mathf.Lerp(v1, v0, c / r.height);
                Side(vh, new Vector3(x0, y1, sideFront), new Vector3(x1, y1, sideFront), new Vector3(xi1, yi1, front), new Vector3(xi0, yi1, front),
                    new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(ui1, vi1), new Vector2(ui0, vi1), tint * TopChamfer);
                Side(vh, new Vector3(x0, y0, sideFront), new Vector3(x0, y1, sideFront), new Vector3(xi0, yi1, front), new Vector3(xi0, yi0, front),
                    new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(ui0, vi1), new Vector2(ui0, vi0), tint * LeftChamfer);
                Side(vh, new Vector3(x1, y1, sideFront), new Vector3(x1, y0, sideFront), new Vector3(xi1, yi0, front), new Vector3(xi1, yi1, front),
                    new Vector2(u1, v1), new Vector2(u1, v0), new Vector2(ui1, vi0), new Vector2(ui1, vi1), tint * RightChamfer);
                Side(vh, new Vector3(x1, y0, sideFront), new Vector3(x0, y0, sideFront), new Vector3(xi0, yi0, front), new Vector3(xi1, yi0, front),
                    new Vector2(u1, v0), new Vector2(u0, v0), new Vector2(ui0, vi0), new Vector2(ui1, vi0), tint * BottomChamfer);
                AddFace(vh, xi0, xi1, yi0, yi1, front, ui0, ui1, vi0, vi1, tint);
                return;
            }

            // Sides first (top, left, right, bottom; back edge, then front edge), the face last so it's
            // drawn over them without the solid shader (the UI material doesn't write depth)
            Side(vh, new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front),
                new Vector2(u0, v1 - ev), new Vector2(u1, v1 - ev), tint * TopSide);
            Side(vh, new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front),
                new Vector2(u0 + eu, v0), new Vector2(u0 + eu, v1), tint * LeftSide);
            Side(vh, new Vector3(x1, y1, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x1, y1, front),
                new Vector2(u1 - eu, v1), new Vector2(u1 - eu, v0), tint * RightSide);
            Side(vh, new Vector3(x1, y0, back), new Vector3(x0, y0, back), new Vector3(x0, y0, front), new Vector3(x1, y0, front),
                new Vector2(u1, v0 + ev), new Vector2(u0, v0 + ev), tint * BottomSide);

            AddFace(vh, x0, x1, y0, y1, front, u0, u1, v0, v1, tint);
        }

        static void AddFace(VertexHelper vh, float x0, float x1, float y0, float y1, float front, float u0, float u1, float v0, float v1, Color tint)
        {
            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0, front), tint, new Vector2(u0, v0));
            vh.AddVert(new Vector3(x0, y1, front), tint, new Vector2(u0, v1));
            vh.AddVert(new Vector3(x1, y1, front), tint, new Vector2(u1, v1));
            vh.AddVert(new Vector3(x1, y0, front), tint, new Vector2(u1, v0));
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }

        static void Side(VertexHelper vh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD, Color shade)
        {
            int v = vh.currentVertCount;
            vh.AddVert(a, shade, uvA);
            vh.AddVert(b, shade, uvB);
            vh.AddVert(c, shade, uvC);
            vh.AddVert(d, shade, uvD);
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
