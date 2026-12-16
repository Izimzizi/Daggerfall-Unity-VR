using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // The 3D surface shared by every panel with 3D menus on (the game's windows, the VR settings window,
    // the keyboard, the quick menu's bar): a block SlabDepth deep behind the panel's face, a plate this high
    // in front of it, a well cut through the plate round each button exactly as big as the button (no gap
    // round it), the buttons standing their chamfer higher than the plate, and chamfers on the buttons' and
    // panel's edges. All in metres. See docs/3d-menus.md.
    // TEMPORARY: static fields so the settings window's Surface section can change them live for testing.
    public static class Surface3D
    {
        // Every tablet's stone block behind its face is this deep, so all of them are as thick
        public static float SlabDepth = 0.010f;
        public static float PlateHeight = 0.012f;
        // A button at rest stands its chamfer above the plate: the chamfer shows, its sides stay in the well
        public static float ButtonHeight { get { return PlateHeight + ButtonChamfer; } }
        // Nothing on a panel stands higher than this in front of its face (a scroll thumb, a key on a platform)
        public static float Highest { get { return PlateHeight + 0.006f; } }
        // Wells that aren't a button's (item slots, scroll tracks) are chamfered at the plate; a button's
        // well isn't (StoneBlock.TightWells), so nothing shows between it and its button
        public static float WellChamfer = 0.0015f;
        public static float ButtonChamfer = 0.0015f;
        public static float EdgeChamfer = 0.0015f;
        // How much wider than its button a well is on each side (none: the button fills it), and the least
        // flat stone left between two wells' chamfers
        public const float WellMargin = 0f;
        public const float Land = 0.0005f;
        // Item slots' wells are this much smaller than the slot on each side, so the stone dividers
        // between neighbouring slots are thicker
        public static float SlotInset = 0f;
    }

    // The stone block behind a panel (the game's windows, the VR settings window, the keyboard): one
    // continuous slab of plain stone on the back (DFArt.StoneSlab) and the same stone round the sides,
    // each side's stone continuing from the back's edge as if cut from the same block. It is opaque and
    // depth-writing with every face facing outwards only, so from behind it hides the panel's buttons
    // (transparent, drawn after it), and from the front only its sides show round the edges.
    // It can also carry a raised plate in front of the panel's face with wells cut for the buttons, the
    // wells' and the plate's outer edges chamfered. The plate's face is stone, or a given material (the
    // game's UI texture) mapped by a UV rect. Unlit, so each face is shaded by which way it faces, as if
    // lit from the top left: a stone texture per direction.
    // Built in its parent's units, behind the face at z = 0 (+Z is away from the viewer).
    public class StoneBlock : MonoBehaviour
    {
        // The stone textures: one stone pixel per Daggerfall pixel of the menus
        public const int TextureWidth = 512, TextureHeight = 256;
        // The queue for the menus' opaque stone (blocks, plates, key sides): past the opaque queues (2500), so it's
        // drawn after the post-processing that runs on the opaque picture (PPv2's deferred fog, which reads the
        // depth texture: in deferred, forward-only shaders like Unlit/Texture aren't in it, so the fog took the
        // depth of the world behind a menu and covered its stone), and before the panel (3000) and keys (3001).
        // It still writes depth, so it hides what's behind it.
        public const int OpaqueQueue = 2990;
        public const float BackBrightness = 0.6f;
        // Plain stone in a game window's face (StoneAreas, and Panel3D's floors under shrunk keys), as bright
        // as the window's own stone pictures (MAIN02I0's stone is a little darker than INVE00I0's)
        public const float FaceStoneBrightness = 1.08f;
        static Material faceStone;
        public static Material FaceStone
        {
            get
            {
                if (faceStone == null)
                {
                    Shader shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
                    faceStone = new Material(shader) { name = "DFUVR Face Stone", renderQueue = OpaqueQueue };
                    faceStone.mainTexture = DFArt.Smooth(DFArt.StoneSlab(TextureWidth, TextureHeight, FaceStoneBrightness));
                }
                return faceStone;
            }
        }
        // Faces looking up, left, right and down
        static readonly float[] SideBrightness = { 0.8f, 0.68f, 0.45f, 0.34f };
        const int Up = 1, Left = 2, Right = 3, Down = 4, Face = 5, Plain = 6;

        static Material[] materials;

        RectTransform rect;
        Mesh mesh;
        MeshRenderer meshRenderer;
        Material faceMaterial;
        float pixelSize, land, depth = -1f, raise = -1f, wellChamfer = -1f, edgeChamfer = -1f;
        Rect built, faceUV;
        readonly List<Rect> builtWells = new List<Rect>();
        // Parts of the plate that are plain stone even when its face shows a material (the game's window):
        // round shrunk keys (Panel3D), so none of their button's picture shows on the plate. Set by the owner
        // before SetSurface; may be null.
        public List<Rect> StoneAreas;
        // Parts of the plate sunk RecessDepth below its face (the biography's answer text boxes), the face
        // material on their floor and straight walls round them; same units as the wells
        public List<Rect> Recesses;
        public float RecessDepth;
        // A recess's edges slope down to its floor over this much (carved), showing the face material
        public float RecessChamfer;
        // Wells (of those given to Set) that a button fills: no chamfer at the plate, so no gap shows round it
        public List<Rect> TightWells;
        readonly List<Rect> builtTight = new List<Rect>();
        readonly List<Rect> builtRecesses = new List<Rect>();
        float builtRecessDepth, builtRecessChamfer;
        readonly List<Rect> builtStone = new List<Rect>();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        readonly List<float> xs = new List<float>(), ys = new List<float>();
        readonly List<Rect> openings = new List<Rect>();
        readonly List<float> wellChamfers = new List<float>();

        // A block filling a RectTransform. pixelSize: one stone pixel in the parent's units; land: the
        // least flat stone between wells' chamfers, in the same units
        public static StoneBlock Create(RectTransform parent, float pixelSize, float land)
        {
            StoneBlock block = Create((Transform)parent, pixelSize, land);
            block.rect = parent;
            return block;
        }

        // A block placed by Set's rect
        public static StoneBlock Create(Transform parent, float pixelSize, float land)
        {
            GameObject go = new GameObject("Stone Block");
            go.transform.SetParent(parent, false);
            StoneBlock block = go.AddComponent<StoneBlock>();
            block.pixelSize = pixelSize;
            block.land = land;
            block.mesh = new Mesh { name = "Stone Block" };
            block.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = block.mesh;
            block.meshRenderer = go.AddComponent<MeshRenderer>();
            block.meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            block.meshRenderer.receiveShadows = false;
            block.UpdateMaterials();
            return block;
        }

        // The plate's face shows this material instead of stone (null: stone)
        public Material FaceMaterial
        {
            get { return faceMaterial; }
            set
            {
                if (faceMaterial == value) return;
                faceMaterial = value;
                UpdateMaterials();
                depth = -1f;
            }
        }

        void UpdateMaterials()
        {
            Material[] stone = Materials();
            Material[] all = new Material[7];
            for (int i = 0; i < 5; i++) all[i] = stone[i];
            all[Face] = faceMaterial != null ? faceMaterial : stone[0];
            all[Plain] = FaceStone;
            meshRenderer.sharedMaterials = all;
        }

        // Face and back, then sides looking up, left, right and down
        static Material[] Materials()
        {
            if (materials == null || materials[0] == null)
            {
                Shader shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
                materials = new Material[5];
                for (int i = 0; i < materials.Length; i++)
                {
                    float brightness = i == 0 ? BackBrightness : SideBrightness[i - 1];
                    materials[i] = new Material(shader) { name = "DFUVR Stone Block " + i, renderQueue = OpaqueQueue };
                    materials[i].mainTexture = DFArt.Smooth(DFArt.StoneSlab(TextureWidth, TextureHeight, brightness));
                }
            }
            return materials;
        }

        // A plain block behind the RectTransform, no plate
        public void SetDepth(float value) { Set(rect.rect, value, 0f, null, 0f, 0f, default(Rect)); }

        // With 3D menus: the plate and wells, sized by Surface3D (metresPerUnit converts to the parent's
        // units); without: a plain block of flatDepth
        public void SetSurface(Rect r, bool solid, float slabDepth, float flatDepth, float metresPerUnit, List<Rect> wells, Rect uvRect = default(Rect))
        {
            if (solid)
                Set(r, slabDepth / metresPerUnit, Surface3D.PlateHeight / metresPerUnit, wells,
                    Surface3D.WellChamfer / metresPerUnit, Surface3D.EdgeChamfer / metresPerUnit, uvRect);
            else
                Set(r, flatDepth / metresPerUnit, 0f, null, 0f, 0f, uvRect);
        }

        public void SetSurface(bool solid, float slabDepth, float flatDepth, float metresPerUnit, List<Rect> wells)
        {
            SetSurface(rect.rect, solid, slabDepth, flatDepth, metresPerUnit, wells);
        }

        // r: the panel's face; depth: how far back the block reaches; raise: how far a plate of stone
        // stands in front of the face, with a well cut through it at each of wells, so whatever is in a
        // well sits sunk into the stone; the wells' and the plate's outer edges chamfered; uvRect: where
        // the face material's UVs are at r's corners. In the parent's units. Rebuilt only when something
        // changed.
        public void Set(Rect r, float depth, float raise, List<Rect> wells, float wellChamfer, float edgeChamfer, Rect uvRect)
        {
            int wellCount = wells != null ? wells.Count : 0;
            bool same = Mathf.Approximately(depth, this.depth) && Mathf.Approximately(raise, this.raise) &&
                Mathf.Approximately(wellChamfer, this.wellChamfer) && Mathf.Approximately(edgeChamfer, this.edgeChamfer) &&
                r == built && uvRect == faceUV && wellCount == builtWells.Count;
            for (int i = 0; same && i < wellCount; i++)
                same = wells[i] == builtWells[i];
            int stoneCount = StoneAreas != null ? StoneAreas.Count : 0;
            same &= stoneCount == builtStone.Count;
            for (int i = 0; same && i < stoneCount; i++)
                same = StoneAreas[i] == builtStone[i];
            int recessCount = Recesses != null ? Recesses.Count : 0;
            same &= recessCount == builtRecesses.Count && Mathf.Approximately(RecessDepth, builtRecessDepth) &&
                Mathf.Approximately(RecessChamfer, builtRecessChamfer);
            for (int i = 0; same && i < recessCount; i++)
                same = Recesses[i] == builtRecesses[i];
            int tightCount = TightWells != null ? TightWells.Count : 0;
            same &= tightCount == builtTight.Count;
            for (int i = 0; same && i < tightCount; i++)
                same = TightWells[i] == builtTight[i];
            if (same) return;
            builtTight.Clear();
            if (TightWells != null) builtTight.AddRange(TightWells);
            builtRecesses.Clear();
            if (Recesses != null) builtRecesses.AddRange(Recesses);
            builtRecessDepth = RecessDepth;
            builtRecessChamfer = RecessChamfer;
            builtStone.Clear();
            if (StoneAreas != null) builtStone.AddRange(StoneAreas);
            this.depth = depth;
            this.raise = raise;
            this.wellChamfer = wellChamfer;
            this.edgeChamfer = edgeChamfer;
            built = r;
            faceUV = uvRect;
            builtWells.Clear();
            if (wells != null) builtWells.AddRange(wells);

            vertices.Clear(); uvs.Clear();
            foreach (List<int> list in triangles) list.Clear();
            float x0 = r.xMin, x1 = r.xMax, y0 = r.yMin, y1 = r.yMax;
            // With a plate its outer edge is chamfered, and the sides start below the chamfer; without
            // one they start a hair behind the face, so the stone never covers it
            float rim = raise > 0f ? Mathf.Max(0f, Mathf.Min(edgeChamfer, raise * 0.8f, r.width / 4f, r.height / 4f)) : 0f;
            float front = raise > 0f ? -raise + rim : depth * 0.05f, back = depth;
            float d = back - front;

            // The back, then the four outer sides; each side's stone continues from the back's edge
            Quad(new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x0, y1, back), Vector3.forward,
                UV(x0, y0), UV(x1, y0), UV(x1, y1), UV(x0, y1));
            Quad(new Vector3(x0, y1, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x0, y1, front), Vector3.up,
                UV(x0, y1), UV(x1, y1), UV(x1, y1 - d), UV(x0, y1 - d));
            Quad(new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y0, front), new Vector3(x0, y0, front), Vector3.down,
                UV(x0, y0), UV(x1, y0), UV(x1, y0 + d), UV(x0, y0 + d));
            Quad(new Vector3(x0, y0, back), new Vector3(x0, y1, back), new Vector3(x0, y1, front), new Vector3(x0, y0, front), Vector3.left,
                UV(x0, y0), UV(x0, y1), UV(x0 + d, y1), UV(x0 + d, y0));
            Quad(new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x1, y1, front), new Vector3(x1, y0, front), Vector3.right,
                UV(x1, y0), UV(x1, y1), UV(x1 - d, y1), UV(x1 - d, y0));

            if (raise > 0f)
            {
                float z = -raise;
                if (rim > 0f)
                {
                    Quad(new Vector3(x0, y1, front), new Vector3(x1, y1, front), new Vector3(x1 - rim, y1 - rim, z), new Vector3(x0 + rim, y1 - rim, z), new Vector3(0f, 1f, -1f),
                        UV(x0, y1), UV(x1, y1), UV(x1 - rim, y1 - rim), UV(x0 + rim, y1 - rim));
                    Quad(new Vector3(x0, y0, front), new Vector3(x1, y0, front), new Vector3(x1 - rim, y0 + rim, z), new Vector3(x0 + rim, y0 + rim, z), new Vector3(0f, -1f, -1f),
                        UV(x0, y0), UV(x1, y0), UV(x1 - rim, y0 + rim), UV(x0 + rim, y0 + rim));
                    Quad(new Vector3(x0, y0, front), new Vector3(x0, y1, front), new Vector3(x0 + rim, y1 - rim, z), new Vector3(x0 + rim, y0 + rim, z), new Vector3(-1f, 0f, -1f),
                        UV(x0, y0), UV(x0, y1), UV(x0 + rim, y1 - rim), UV(x0 + rim, y0 + rim));
                    Quad(new Vector3(x1, y0, front), new Vector3(x1, y1, front), new Vector3(x1 - rim, y1 - rim, z), new Vector3(x1 - rim, y0 + rim, z), new Vector3(1f, 0f, -1f),
                        UV(x1, y0), UV(x1, y1), UV(x1 - rim, y1 - rim), UV(x1 - rim, y0 + rim));
                }
                BuildPlate(x0 + rim, x1 - rim, y0 + rim, y1 - rim, z);
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++)
                mesh.SetTriangles(triangles[i], i, false);
            mesh.RecalculateBounds();
        }

        // The plate's face, cut on a grid through every well's edges (a cell is plate unless it's inside
        // a well), and each well's chamfer and walls down to the panel's face, facing into the well
        void BuildPlate(float x0, float x1, float y0, float y1, float z)
        {
            xs.Clear(); ys.Clear();
            xs.Add(x0); xs.Add(x1); ys.Add(y0); ys.Add(y1);
            // Each well's opening at the plate's face, widened by its chamfer. A chamfer is narrowed where
            // it would meet a neighbour's or the plate's edge, leaving a strip of flat stone between them.
            openings.Clear();
            wellChamfers.Clear();
            for (int i = 0; i < builtWells.Count; i++)
            {
                Rect w = builtWells[i];
                float open = builtTight.Contains(w) ? 0f : Mathf.Min(wellChamfer, -z * 0.8f);
                open = Mathf.Min(open, w.xMin - x0 - land, x1 - w.xMax - land, w.yMin - y0 - land, y1 - w.yMax - land);
                for (int j = 0; j < builtWells.Count; j++)
                {
                    if (j == i) continue;
                    Rect other = builtWells[j];
                    float dx = Mathf.Max(other.xMin - w.xMax, w.xMin - other.xMax);
                    float dy = Mathf.Max(other.yMin - w.yMax, w.yMin - other.yMax);
                    open = Mathf.Min(open, (Mathf.Max(dx, dy) - land) / 2f);
                }
                // A recess has no chamfer: the well's may take all of the stone up to it but the land
                foreach (Rect other in builtRecesses)
                {
                    float dx = Mathf.Max(other.xMin - w.xMax, w.xMin - other.xMax);
                    float dy = Mathf.Max(other.yMin - w.yMax, w.yMin - other.yMax);
                    open = Mathf.Min(open, Mathf.Max(dx, dy) - land);
                }
                open = Mathf.Max(0f, open);
                wellChamfers.Add(open);
                Rect o = Rect.MinMaxRect(w.xMin - open, w.yMin - open, w.xMax + open, w.yMax + open);
                openings.Add(o);
                xs.Add(Mathf.Clamp(o.xMin, x0, x1)); xs.Add(Mathf.Clamp(o.xMax, x0, x1));
                ys.Add(Mathf.Clamp(o.yMin, y0, y1)); ys.Add(Mathf.Clamp(o.yMax, y0, y1));
            }
            foreach (Rect s in builtStone)
            {
                xs.Add(Mathf.Clamp(s.xMin, x0, x1)); xs.Add(Mathf.Clamp(s.xMax, x0, x1));
                ys.Add(Mathf.Clamp(s.yMin, y0, y1)); ys.Add(Mathf.Clamp(s.yMax, y0, y1));
            }
            float recess = Mathf.Clamp(builtRecessDepth, 0f, -z * 0.9f);
            // Each recess's opening at the plate's face and its floor, the opening less the chamfer
            recessFloors.Clear();
            foreach (Rect s in builtRecesses)
            {
                float c = Mathf.Clamp(builtRecessChamfer, 0f, Mathf.Min(s.width, s.height) / 4f);
                Rect f = Rect.MinMaxRect(s.xMin + c, s.yMin + c, s.xMax - c, s.yMax - c);
                recessFloors.Add(f);
                xs.Add(Mathf.Clamp(s.xMin, x0, x1)); xs.Add(Mathf.Clamp(s.xMax, x0, x1));
                ys.Add(Mathf.Clamp(s.yMin, y0, y1)); ys.Add(Mathf.Clamp(s.yMax, y0, y1));
                xs.Add(Mathf.Clamp(f.xMin, x0, x1)); xs.Add(Mathf.Clamp(f.xMax, x0, x1));
                ys.Add(Mathf.Clamp(f.yMin, y0, y1)); ys.Add(Mathf.Clamp(f.yMax, y0, y1));
            }
            xs.Sort(); ys.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float xa = xs[i], xb = xs[i + 1];
                if (xb - xa <= 1e-5f) continue;
                for (int j = 0; j + 1 < ys.Count; j++)
                {
                    float ya = ys[j], yb = ys[j + 1];
                    if (yb - ya <= 1e-5f) continue;
                    Vector2 centre = new Vector2((xa + xb) / 2f, (ya + yb) / 2f);
                    bool inWell = false;
                    foreach (Rect w in openings)
                        if (w.Contains(centre)) { inWell = true; break; }
                    if (inWell) continue;
                    bool stone = false;
                    foreach (Rect s in builtStone)
                        if (s.Contains(centre)) { stone = true; break; }
                    // In a recess: its floor, or nothing on its chamfer (the sloped quads cover that)
                    bool sunk = false, slope = false;
                    if (recess > 0f)
                        for (int k = 0; k < builtRecesses.Count; k++)
                        {
                            if (!builtRecesses[k].Contains(centre)) continue;
                            if (recessFloors[k].Contains(centre)) sunk = true; else slope = true;
                            break;
                        }
                    if (slope) continue;
                    PlateCell(xa, xb, ya, yb, sunk ? z + recess : z, stone);
                }
            }

            // Each recess's edges slope from the plate's face down to its floor, carved: they show the face
            // material there (a game window's bevel pixels), or stone
            if (recess > 0f)
            {
                float zr = z + recess;
                for (int k = 0; k < builtRecesses.Count; k++)
                {
                    Rect s = builtRecesses[k], f = recessFloors[k];
                    float xa = s.xMin, xb = s.xMax, ya = s.yMin, yb = s.yMax;
                    float fa = f.xMin, fb = f.xMax, ga = f.yMin, gb = f.yMax;
                    if (xb <= xa || yb <= ya || xa < x0 || xb > x1 || ya < y0 || yb > y1) continue;
                    if (fa >= xa + 1e-6f || ga >= ya + 1e-6f)
                    {
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(fb, ga, zr), new Vector3(fa, ga, zr), new Vector3(0f, 1f, -1f));
                        RecessQuad(new Vector3(xa, yb, z), new Vector3(xb, yb, z), new Vector3(fb, gb, zr), new Vector3(fa, gb, zr), new Vector3(0f, -1f, -1f));
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xa, yb, z), new Vector3(fa, gb, zr), new Vector3(fa, ga, zr), new Vector3(1f, 0f, -1f));
                        RecessQuad(new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(fb, gb, zr), new Vector3(fb, ga, zr), new Vector3(-1f, 0f, -1f));
                    }
                    else
                    {
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xa, yb, z), new Vector3(xa, yb, zr), new Vector3(xa, ya, zr), Vector3.right);
                        RecessQuad(new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(xb, yb, zr), new Vector3(xb, ya, zr), Vector3.left);
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(xb, ya, zr), new Vector3(xa, ya, zr), Vector3.up);
                        RecessQuad(new Vector3(xa, yb, z), new Vector3(xb, yb, z), new Vector3(xb, yb, zr), new Vector3(xa, yb, zr), Vector3.down);
                    }
                }
            }

            for (int i = 0; i < builtWells.Count; i++)
            {
                Rect w = builtWells[i];
                float open = wellChamfers[i];
                float xa = Mathf.Max(w.xMin, x0), xb = Mathf.Min(w.xMax, x1), ya = Mathf.Max(w.yMin, y0), yb = Mathf.Min(w.yMax, y1);
                if (xb <= xa || yb <= ya) continue;
                // The chamfer: from the plate's face round the well (c wider) down and in to the well's
                // edge, c below the face; then the walls straight down to the panel's face
                float zc = z + open;
                if (open > 0f)
                {
                    float c = open;
                    Quad(new Vector3(xa - c, ya - c, z), new Vector3(xb + c, ya - c, z), new Vector3(xb, ya, zc), new Vector3(xa, ya, zc), new Vector3(0f, 1f, -1f),
                        UV(xa - c, ya - c), UV(xb + c, ya - c), UV(xb, ya), UV(xa, ya));
                    Quad(new Vector3(xa - c, yb + c, z), new Vector3(xb + c, yb + c, z), new Vector3(xb, yb, zc), new Vector3(xa, yb, zc), new Vector3(0f, -1f, -1f),
                        UV(xa - c, yb + c), UV(xb + c, yb + c), UV(xb, yb), UV(xa, yb));
                    Quad(new Vector3(xa - c, ya - c, z), new Vector3(xa - c, yb + c, z), new Vector3(xa, yb, zc), new Vector3(xa, ya, zc), new Vector3(1f, 0f, -1f),
                        UV(xa - c, ya - c), UV(xa - c, yb + c), UV(xa, yb), UV(xa, ya));
                    Quad(new Vector3(xb + c, ya - c, z), new Vector3(xb + c, yb + c, z), new Vector3(xb, yb, zc), new Vector3(xb, ya, zc), new Vector3(-1f, 0f, -1f),
                        UV(xb + c, ya - c), UV(xb + c, yb + c), UV(xb, yb), UV(xb, ya));
                }
                float d = -zc;
                // Left wall faces right, right wall left, bottom wall up, top wall down
                Quad(new Vector3(xa, ya, zc), new Vector3(xa, yb, zc), new Vector3(xa, yb, 0f), new Vector3(xa, ya, 0f), Vector3.right,
                    UV(xa, ya), UV(xa, yb), UV(xa - d, yb), UV(xa - d, ya));
                Quad(new Vector3(xb, ya, zc), new Vector3(xb, yb, zc), new Vector3(xb, yb, 0f), new Vector3(xb, ya, 0f), Vector3.left,
                    UV(xb, ya), UV(xb, yb), UV(xb + d, yb), UV(xb + d, ya));
                Quad(new Vector3(xa, ya, zc), new Vector3(xb, ya, zc), new Vector3(xb, ya, 0f), new Vector3(xa, ya, 0f), Vector3.up,
                    UV(xa, ya), UV(xb, ya), UV(xb, ya - d), UV(xa, ya - d));
                Quad(new Vector3(xa, yb, zc), new Vector3(xb, yb, zc), new Vector3(xb, yb, 0f), new Vector3(xa, yb, 0f), Vector3.down,
                    UV(xa, yb), UV(xb, yb), UV(xb, yb + d), UV(xa, yb + d));
            }
        }

        readonly List<Rect> recessFloors = new List<Rect>();

        // A recess's edge: the face material where it is on the face (so its picture's bevel shows on the
        // slope), else stone
        void RecessQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            if (faceMaterial != null)
                Quad(a, b, c, d, outward, FaceUV(a.x, a.y), FaceUV(b.x, b.y), FaceUV(c.x, c.y), FaceUV(d.x, d.y), Face);
            else
                Quad(a, b, c, d, outward, UV(a.x, a.y), UV(b.x, b.y), UV(c.x, c.y), UV(d.x, d.y));
        }

        // One cell of the plate's face: stone, or the face material at the matching place of its UV rect
        void PlateCell(float xa, float xb, float ya, float yb, float z, bool stone)
        {
            if (faceMaterial != null && stone)
            {
                Quad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(xa, yb, z), Vector3.back,
                    UV(xa, ya), UV(xb, ya), UV(xb, yb), UV(xa, yb), Plain);
                return;
            }
            if (faceMaterial == null)
            {
                Quad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(xa, yb, z), Vector3.back,
                    UV(xa, ya), UV(xb, ya), UV(xb, yb), UV(xa, yb));
                return;
            }
            Quad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(xa, yb, z), Vector3.back,
                FaceUV(xa, ya), FaceUV(xb, ya), FaceUV(xb, yb), FaceUV(xa, yb), Face);
        }

        Vector2 FaceUV(float x, float y)
        {
            float a = built.width != 0f ? (x - built.xMin) / built.width : 0f;
            float b = built.height != 0f ? (y - built.yMin) / built.height : 0f;
            return new Vector2(faceUV.x + a * faceUV.width, faceUV.y + b * faceUV.height);
        }

        Vector2 UV(float x, float y)
        {
            return new Vector2(0.5f + x / (pixelSize * TextureWidth), 0.5f + y / (pixelSize * TextureHeight));
        }

        // One quad facing outward (Unity's front face is the side cross(b - a, c - a) points to), in the
        // given submesh, or else the one for the way it faces: front or back, else its sideways direction
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD, int submesh = -1)
        {
            int v = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) > 0f;
            if (submesh < 0)
                submesh = outward.x == 0f && outward.y == 0f ? 0
                    : Mathf.Abs(outward.y) >= Mathf.Abs(outward.x) ? (outward.y > 0f ? Up : Down)
                    : (outward.x < 0f ? Left : Right);
            List<int> list = triangles[submesh];
            list.Add(v); list.Add(facing ? v + 1 : v + 2); list.Add(facing ? v + 2 : v + 1);
            list.Add(v); list.Add(facing ? v + 2 : v + 3); list.Add(facing ? v + 3 : v + 2);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
