using System.Collections.Generic;
using System.Reflection;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // The quest log (LGBK00I0.IMG, 320x200, its mainPanel): a parchment scroll in the art, so a scroll in 3D rather than
    // a stone tablet (3D menus on). ScrollShape builds it from the picture: a torn sheet of paper just in front of the
    // panel's face, and a round roll at the top and bottom. Its buttons are keys standing in the lower roll: Dialog
    // Notes, a grey stone plate, the red Exit, and the two arrows, shaped like their painted triangles. Their letters
    // stand out as voxels; the title and the quests stay flat, like ink on the paper. Their painted shadows are wiped off
    // the parchment and cast on it instead (ScrollShadows), so they go as a key is pushed in. The character's history is
    // the same scroll without Dialog Notes, which does nothing there.
    public partial class Panel3D
    {
        static PictureLayout MakeScrollLayout(bool history)
        {
            // The painted plates and triangles, without their shadows; the rects DFU's buttons have
            RectInt dialog = new RectInt(33, 187, 67, 9), exit = new RectInt(278, 187, 30, 9);
            RectInt up = new RectInt(181, 188, 13, 7), down = new RectInt(209, 188, 13, 7);
            PicturePiece dialogKey = PicturePiece.Key(dialog, 1, new RectInt(32, 187, 68, 10));
            PicturePiece exitKey = PicturePiece.Key(exit, 1, history ? new RectInt(277, 187, 32, 10) : exit);
            PicturePiece upKey = PicturePiece.Key(up, 0, history ? new RectInt(181, 188, 14, 48) : up);
            PicturePiece downKey = PicturePiece.Key(down, 0, history ? new RectInt(208, 188, 14, 8) : down);
            exitKey.ownSides = upKey.ownSides = downKey.ownSides = true;
            upKey.shaped = downKey.shaped = true;
            return new PictureLayout
            {
                img = "LGBK00I0.IMG", width = 320, height = 200,
                pieces = history ? new[] { exitKey, upKey, downKey } : new[] { dialogKey, exitKey, upKey, downKey },
                // The parchment's browns pass for golden writing: only the two plates have any
                plain = new[]
                {
                    new RectInt(0, 0, 320, 187), new RectInt(0, 187, 33, 13), new RectInt(100, 187, 178, 13), new RectInt(308, 187, 12, 13),
                    new RectInt(33, history ? 187 : 196, 67, 13), new RectInt(278, 196, 30, 4),
                },
                // The shadows (a pixel left of and below each, and a fainter one past that), with bare parchment from
                // between the buttons
                wipes = new[]
                {
                    new FlatPicture.Wipe { area = new RectInt(29, 187, 73, 12), from = 104 }, new FlatPicture.Wipe { area = new RectInt(275, 187, 35, 12), from = 230 },
                    new FlatPicture.Wipe { area = new RectInt(179, 187, 17, 12), from = 236 }, new FlatPicture.Wipe { area = new RectInt(206, 187, 18, 12), from = 254 },
                },
                scroll = true,
            };
        }

        static PictureWindow MakeQuestLogWindow()
        {
            System.Type t = typeof(DaggerfallQuestJournalWindow);
            FieldInfo panelField = AccessTools.Field(t, "mainPanel");
            PictureLayout layout = MakeScrollLayout(false);
            return new PictureWindow
            {
                type = t,
                panel = w => panelField != null ? panelField.GetValue(w) as Panel : null,
                layout = w => layout,
                labels = w => new List<TextLabel>(),
                centred = (w, label) => false,
            };
        }

        static PictureWindow MakeHistoryWindow()
        {
            PictureLayout layout = MakeScrollLayout(true);
            return new PictureWindow
            {
                type = typeof(DaggerfallPlayerHistoryWindow),
                panel = w => ((DaggerfallPlayerHistoryWindow)w).NativePanel,
                layout = w => layout,
                labels = w => new List<TextLabel>(),
                centred = (w, label) => false,
            };
        }

        // The shown window is the scroll (this frame)
        bool scrollShown;
        ScrollShape scrollShape;
        PictureLayout scrollShapeOf;
        Key scroll;
        Material scrollBody, scrollEnds;
        string scrollSignature;
        // Its picture's top left corner and an art pixel's step, in the root's space
        Vector2 scrollOrigin, scrollPixel;

        // How deep the window is behind the panel's face (metres), for the hands: the block, or the scroll's paper
        internal static float BackDepth { get { return instance != null && instance.scrollShown ? -ScrollShape.PaperBack : Surface3D.SlabDepth; } }

        // How much narrower than its picture the window is for the hands, a share of it on the left, bottom, right
        // and top: the scroll's torn sides are some pixels in, so a hand carrying it holds the paper
        internal static Vector4 SolidInset
        {
            get { return instance != null && instance.scrollShown ? new Vector4(8f / 320f, 0f, 4f / 320f, 2f / 200f) : Vector4.zero; }
        }

        // An art pixel of a key: in its rect, or for a shaped one a grey pixel in it
        static bool KeyPixel(PicturePiece p, FlatPicture art, int x, int y)
        {
            if (!InArt(p.art, x, y)) return false;
            if (!p.shaped) return true;
            Color32 c = art.original[x + (art.height - 1 - y) * art.width];
            return c.a > 0 && Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b)) <= ShapedGrey;
        }

        const int ShapedGrey = 6;

        // Called each frame from LateUpdate with the UI texture while the scroll is shown, null otherwise
        void UpdateScroll(Texture texture)
        {
            Panel shown = texture != null ? picPanel : null;
            if (shown == null || !shown.Enabled)
            {
                if (scroll != null && scroll.go.activeSelf) scroll.go.SetActive(false);
                if (scrollShadow != null && scrollShadow.go.activeSelf) scrollShadow.go.SetActive(false);
                return;
            }
            FlatPicture art = picLayout.Art;
            if (scrollShapeOf != picLayout)
            {
                scrollShapeOf = picLayout;
                scrollSignature = null;
                bool[] keyPixels = new bool[art.width * art.height];
                foreach (PicturePiece p in picLayout.pieces)
                    for (int y = p.art.yMin; y < p.art.yMax; y++)
                        for (int x = p.art.xMin; x < p.art.xMax; x++)
                            if (KeyPixel(p, art, x, y)) keyPixels[x + y * art.width] = true;
                scrollShape = new ScrollShape(art.original, art.width, art.height, keyPixels);
            }
            if (scrollBody == null)
            {
                scrollBody = VRShaders.SolidMaterial("DFUVR Scroll", StoneBlock.OpaqueQueue, 0f, "UI/Default");
                scrollBody.mainTexture = DFArt.SmoothCopy(ScrollShape.BodyPicture(art.original, art.width, art.height), art.width, art.height, "DFUVR Scroll", TextureWrapMode.Clamp);
                scrollEnds = VRShaders.SolidMaterial("DFUVR Scroll Ends", StoneBlock.OpaqueQueue, 0f, "UI/Default");
                scrollEnds.mainTexture = DFArt.SmoothCopy(ScrollShape.EndPicture(), ScrollShape.EndSize, ScrollShape.EndSize, "DFUVR Scroll Ends", TextureWrapMode.Clamp);
            }
            if (scroll == null)
            {
                scroll = new Key();
                scroll.go = NewMeshObject("Scroll", keyMaterial, out scroll.mesh);
                scroll.go.GetComponent<MeshRenderer>().sharedMaterials = new[] { keyMaterial, scrollBody, scrollEnds };
            }
            if (!scroll.go.activeSelf) scroll.go.SetActive(true);

            Rect panel = shown.Rectangle;
            Vector3 a, b;
            Vector2 uvA, uvB;
            ToRoot(panel.xMin, panel.yMin, out a, out uvA);
            ToRoot(panel.xMax, panel.yMax, out b, out uvB);
            scrollOrigin = a;
            scrollPixel = new Vector2((b.x - a.x) / art.width, (b.y - a.y) / art.height);
            string signature = Signature(panel) + "|" + a + "|" + b + "|" + Surface3D.ButtonChamfer;
            bool moved = signature != scrollSignature;
            if (moved)
            {
                scrollSignature = signature;
                scrollShape.Build(scroll.mesh, a, scrollPixel, uvA, new Vector2((uvB.x - uvA.x) / art.width, (uvB.y - uvA.y) / art.height));
            }
            ScrollShadows(moved, a.z);
        }

        // The keys' shadows on the roll, as they're painted: one a pixel down and to the left, a fainter one two. Each row of
        // a key casts its own, as far as the key's top stands over the roll there: they shrink as it's pushed in, and
        // are gone where it's flush. Never over the key's own hole, where the roll is higher than a key pushed in
        const float ShadowDark = 0.85f, ShadowFaint = 0.4f, ShadowLift = 0.0003f;
        Key scrollShadow;
        readonly List<float> shadowHeights = new List<float>(), shadowHeightsNow = new List<float>();

        void ScrollShadows(bool moved, float face)
        {
            shadowHeightsNow.Clear();
            foreach (Button button in picPieces.Keys)
            {
                Key key;
                shadowHeightsNow.Add(keys.TryGetValue(button, out key) ? key.height : 0f);
            }
            if (scrollShadow == null)
            {
                scrollShadow = new Key();
                // After the keys and the roll, which hide it
                scrollShadow.go = NewMeshObject("Scroll Shadows", new Material(Shader.Find("Sprites/Default")) { name = "DFUVR Scroll Shadows", renderQueue = 3001 }, out scrollShadow.mesh);
                moved = true;
            }
            if (!scrollShadow.go.activeSelf) scrollShadow.go.SetActive(true);
            for (int i = 0; i < shadowHeightsNow.Count && !moved; i++) moved = i >= shadowHeights.Count || shadowHeights[i] != shadowHeightsNow[i];
            if (!moved && shadowHeights.Count == shadowHeightsNow.Count) return;
            shadowHeights.Clear();
            shadowHeights.AddRange(shadowHeightsNow);

            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var faces = new List<int>();
            FlatPicture art = picLayout.Art;
            int n = 0;
            foreach (PicturePiece p in picPieces.Values)
            {
                float height = shadowHeights[n++];
                // How far the shadow reaches from each row's top edge, 0 to 1
                shadowReach.Clear();
                for (int y = p.art.yMin; y <= p.art.yMax; y++)
                {
                    float roll = scrollShape.Front(new Vector2(p.art.center.x, y));
                    shadowReach.Add(Mathf.Clamp01((height - roll) / (ScrollShape.KeyTop - roll)));
                }
                for (int far = 2; far >= 1; far--)
                    for (int step = 0; step < (p.art.height + far) * ScrollShape.Steps; step++)
                    {
                        float y0 = p.art.yMin + step / (float)ScrollShape.Steps, y1 = y0 + 1f / ScrollShape.Steps, middle = (y0 + y1) / 2f;
                        // The key's row whose shadow falls here, and how far to the left
                        int from, to, keyFrom, keyTo;
                        float reach = 0f;
                        bool falls = false;
                        int row = p.art.yMin;
                        for (; row < p.art.yMax && !falls; row++)
                        {
                            float a = shadowReach[row - p.art.yMin] * far, b = shadowReach[row + 1 - p.art.yMin] * far;
                            float t = (middle - row - a) / (1f + b - a);
                            falls = t >= 0f && t < 1f;
                            if (falls) reach = Mathf.Lerp(a, b, t);
                        }
                        if (!falls || reach <= 0f || !KeyRow(p, art, row - 1, out from, out to)) continue;
                        Color shade = new Color(0f, 0f, 0f, far == 1 ? ShadowDark : ShadowFaint);
                        if (!KeyRow(p, art, Mathf.FloorToInt(middle), out keyFrom, out keyTo)) keyFrom = keyTo = p.art.xMax + far;
                        ShadowStrip(vertices, colors, faces, from - reach, Mathf.Min(to - reach, keyFrom), y0, y1, face, shade);
                        ShadowStrip(vertices, colors, faces, Mathf.Max(from - reach, keyTo), to - reach, y0, y1, face, shade);
                    }
            }
            scrollShadow.mesh.Clear();
            scrollShadow.mesh.SetVertices(vertices);
            scrollShadow.mesh.SetColors(colors);
            scrollShadow.mesh.SetTriangles(faces, 0, false);
            scrollShadow.mesh.RecalculateBounds();
        }

        readonly List<float> shadowReach = new List<float>();

        // A key's pixels in a row of the picture (each of the scroll's keys is one stretch of them)
        static bool KeyRow(PicturePiece p, FlatPicture art, int y, out int from, out int to)
        {
            from = p.art.xMin;
            to = p.art.xMax;
            while (from < to && !KeyPixel(p, art, from, y)) from++;
            while (to > from && !KeyPixel(p, art, to - 1, y)) to--;
            return to > from;
        }

        void ShadowStrip(List<Vector3> vertices, List<Color> colors, List<int> faces, float x0, float x1, float y0, float y1, float face, Color shade)
        {
            if (x1 - x0 < 1e-4f) return;
            int i = vertices.Count;
            vertices.Add(OnRoll(x0, y0, face)); vertices.Add(OnRoll(x1, y0, face)); vertices.Add(OnRoll(x1, y1, face)); vertices.Add(OnRoll(x0, y1, face));
            for (int k = 0; k < 4; k++) colors.Add(shade);
            Quad(faces, vertices, i, Vector3.back);
        }

        // A point of the picture just off the roll's surface, in the root's space
        Vector3 OnRoll(float x, float y, float face)
        {
            return new Vector3(scrollOrigin.x + x * scrollPixel.x, scrollOrigin.y + y * scrollPixel.y, face - scrollShape.Front(new Vector2(x, y)) - ShadowLift);
        }

        // A point in the root's space in the scroll's picture (art pixels, y down)
        Vector2 ScrollArt(Vector2 at)
        {
            return new Vector2(scrollPixel.x != 0f ? (at.x - scrollOrigin.x) / scrollPixel.x : -1f, scrollPixel.y != 0f ? (at.y - scrollOrigin.y) / scrollPixel.y : -1f);
        }

        // How far the scroll stands in front of the panel's face there (metres), as SurfaceAt and LaserSurfaceAt answer:
        // the paper, a roll, or in a key's hole the key as it stands now (keys), at rest (laser) or the face
        float ScrollSurface(Vector2 at, bool keys, bool laser)
        {
            if (scrollShape == null) return 0f;
            Vector2 art = ScrollArt(at);
            if (scrollShape.InHole(art))
            {
                if (laser) return ScrollShape.KeyTop;
                for (int i = 0; i < wells.Count; i++)
                    if (wells[i].Contains(at)) return keys && wellKeys[i] != null ? wellKeys[i].height : 0f;
            }
            return scrollShape.Front(art);
        }

        // Whether a point on the panel is past the scroll's torn edges (always false for a tablet)
        internal static bool OffScroll(Vector3 worldPoint)
        {
            Panel3D p = instance;
            if (p == null || !p.scrollShown || !Shown || p.scrollShape == null) return false;
            return !p.scrollShape.On(p.ScrollArt(p.root.InverseTransformPoint(worldPoint)));
        }

        // Which way the surface the laser meets there faces: a roll's curve, else as given (the panel's)
        internal static Vector3 LaserNormalAt(Vector3 worldPoint, Vector3 normal)
        {
            Panel3D p = instance;
            if (p == null || !p.scrollShown || !Shown || p.scrollShape == null) return normal;
            const float Apart = 0.001f;
            Vector2 at = p.root.InverseTransformPoint(worldPoint), up = new Vector2(0f, Apart);
            if (p.scrollShape.InHole(p.ScrollArt(at))) return normal;
            float slope = (p.scrollShape.Front(p.ScrollArt(at + up)) - p.scrollShape.Front(p.ScrollArt(at - up))) / (2f * Apart);
            return p.root.TransformDirection(new Vector3(0f, -Mathf.Clamp(slope, -2f, 2f), -1f)).normalized;
        }

        // A key shaped like its painting: its pixels' boxes from the panel's face to its top, each side in its
        // pixel's own colour, darker below and to the left (the scroll is lit from the top right)
        void ShapedKey(Key key, PicturePiece p, Vector3 topLeft, Vector3 bottomRight, Vector2 uvTopLeft, Vector2 uvBottomRight)
        {
            FlatPicture art = picLayout.Art;
            float dx = (bottomRight.x - topLeft.x) / p.art.width, dy = (bottomRight.y - topLeft.y) / p.art.height;
            float du = (uvBottomRight.x - uvTopLeft.x) / p.art.width, dv = (uvBottomRight.y - uvTopLeft.y) / p.art.height;
            float back = topLeft.z, front = back - key.height;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var faces = new List<int>();
            System.Action<Vector3, Vector3, Vector3, Vector3, Vector2, Color, Vector3> side = (q, r, s, t, uv, shade, normal) =>
            {
                int i = vertices.Count;
                vertices.Add(q); vertices.Add(r); vertices.Add(s); vertices.Add(t);
                for (int k = 0; k < 4; k++) { uvs.Add(uv); colors.Add(shade); }
                Quad(faces, vertices, i, normal);
            };
            for (int y = p.art.yMin; y < p.art.yMax; y++)
                for (int x = p.art.xMin; x < p.art.xMax; x++)
                {
                    if (!KeyPixel(p, art, x, y)) continue;
                    int cx = x - p.art.xMin, cy = y - p.art.yMin;
                    float x0 = topLeft.x + cx * dx, x1 = x0 + dx, y1 = topLeft.y + cy * dy, y0 = y1 + dy;
                    float u0 = uvTopLeft.x + cx * du, v0 = uvTopLeft.y + cy * dv;
                    int i = vertices.Count;
                    vertices.Add(new Vector3(x0, y0, front)); vertices.Add(new Vector3(x0, y1, front));
                    vertices.Add(new Vector3(x1, y1, front)); vertices.Add(new Vector3(x1, y0, front));
                    uvs.Add(new Vector2(u0, v0 + dv)); uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0 + du, v0)); uvs.Add(new Vector2(u0 + du, v0 + dv));
                    for (int k = 0; k < 4; k++) colors.Add(Color.white);
                    Quad(faces, vertices, i, Vector3.back);
                    Vector2 middle = new Vector2(u0 + du / 2f, v0 + dv / 2f);
                    if (!KeyPixel(p, art, x, y - 1)) side(new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front), middle, OwnSideLit, Vector3.up);
                    if (!KeyPixel(p, art, x, y + 1)) side(new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x0, y0, front), middle, OwnSideShaded, Vector3.down);
                    if (!KeyPixel(p, art, x - 1, y)) side(new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front), middle, OwnSideShaded, Vector3.left);
                    if (!KeyPixel(p, art, x + 1, y)) side(new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x1, y0, front), middle, OwnSideLit, Vector3.right);
                }
            Mesh mesh = key.mesh;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(faces, 2, false);
            mesh.RecalculateBounds();
        }
    }
}
