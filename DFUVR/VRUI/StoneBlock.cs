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
        const int Up = 1, Left = 2, Right = 3, Down = 4, Face = 5, Plain = 6, Glass = 7;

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
        // Each recess's floor, when its slopes aren't all RecessChamfer wide (one per recess, or null)
        public List<Rect> RecessFloors;
        // Each slope shows the face's picture of the opposite edge's: a bevel painted as raised (an item slot's)
        // is then lit as sunken
        public bool RecessMirrored;
        // Wells (of those given to Set) that a button fills: no chamfer at the plate, so no gap shows round it
        public List<Rect> TightWells;
        readonly List<Rect> builtTight = new List<Rect>();
        // Holes right through the block, plate, face and back, with stone walls (a picture's see-through gaps)
        public List<Rect> Holes;
        readonly List<Rect> builtHoles = new List<Rect>();
        readonly List<Rect> builtRecesses = new List<Rect>();
        readonly List<Rect> givenFloors = new List<Rect>();
        float builtRecessDepth, builtRecessChamfer;
        bool builtRecessMirrored;
        readonly List<Rect> builtStone = new List<Rect>();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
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

        // What a hole's sides are made of where no stone piece borders it (beside a button's well): glass
        Material glassMaterial;
        public Material GlassMaterial
        {
            get { return glassMaterial; }
            set
            {
                if (glassMaterial == value) return;
                glassMaterial = value;
                UpdateMaterials();
            }
        }

        void UpdateMaterials()
        {
            Material[] stone = Materials();
            Material[] all = new Material[8];
            for (int i = 0; i < 5; i++) all[i] = stone[i];
            all[Face] = faceMaterial != null ? faceMaterial : stone[0];
            all[Plain] = FaceStone;
            all[Glass] = glassMaterial != null ? glassMaterial : stone[0];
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
                Mathf.Approximately(RecessChamfer, builtRecessChamfer) && RecessMirrored == builtRecessMirrored;
            for (int i = 0; same && i < recessCount; i++)
                same = Recesses[i] == builtRecesses[i];
            int floorCount = RecessFloors != null && RecessFloors.Count == recessCount ? recessCount : 0;
            same &= floorCount == givenFloors.Count;
            for (int i = 0; same && i < floorCount; i++)
                same = RecessFloors[i] == givenFloors[i];
            int tightCount = TightWells != null ? TightWells.Count : 0;
            same &= tightCount == builtTight.Count;
            for (int i = 0; same && i < tightCount; i++)
                same = TightWells[i] == builtTight[i];
            int holeCount = Holes != null ? Holes.Count : 0;
            same &= holeCount == rawHoles.Count;
            for (int i = 0; same && i < holeCount; i++)
                same = Holes[i] == rawHoles[i];
            if (same) return;
            rawHoles.Clear();
            if (Holes != null) rawHoles.AddRange(Holes);
            builtHoles.Clear();
            // A hole ending within EdgeSnap of the block's edge reaches it (the holes and the block's rect are
            // worked out along different paths, so their edges can differ by rounding)
            int[] atEdge = new int[4];
            if (Holes != null)
                foreach (Rect h in Holes)
                {
                    float hx0 = h.xMin, hx1 = h.xMax, hy0 = h.yMin, hy1 = h.yMax;
                    if (Mathf.Abs(hx0 - r.xMin) < EdgeSnap) { hx0 = r.xMin; atEdge[0]++; }
                    if (Mathf.Abs(hx1 - r.xMax) < EdgeSnap) { hx1 = r.xMax; atEdge[1]++; }
                    if (Mathf.Abs(hy0 - r.yMin) < EdgeSnap) { hy0 = r.yMin; atEdge[2]++; }
                    if (Mathf.Abs(hy1 - r.yMax) < EdgeSnap) { hy1 = r.yMax; atEdge[3]++; }
                    builtHoles.Add(Rect.MinMaxRect(hx0, hy0, hx1, hy1));
                }
            if (builtHoles.Count > 0)
                Plugin.LoggerInstance.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Glass holes: {0} in block {1:F4}..{2:F4} x {3:F4}..{4:F4}; at edges left {5}, right {6}, bottom {7}, top {8}",
                    builtHoles.Count, r.xMin, r.xMax, r.yMin, r.yMax, atEdge[0], atEdge[1], atEdge[2], atEdge[3]));
            builtTight.Clear();
            if (TightWells != null) builtTight.AddRange(TightWells);
            builtRecesses.Clear();
            if (Recesses != null) builtRecesses.AddRange(Recesses);
            builtRecessDepth = RecessDepth;
            builtRecessChamfer = RecessChamfer;
            builtRecessMirrored = RecessMirrored;
            givenFloors.Clear();
            if (floorCount > 0) givenFloors.AddRange(RecessFloors);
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
            // Wells touching a hole hold a button standing in the glass, on a column of stone from the panel's
            // face to the back
            glassWells.Clear();
            foreach (Rect w in builtWells)
                foreach (Rect h in builtHoles)
                    if (w.xMin <= h.xMax + 1e-5f && h.xMin <= w.xMax + 1e-5f && w.yMin <= h.yMax + 1e-5f && h.yMin <= w.yMax + 1e-5f)
                    { glassWells.Add(w); break; }

            vertices.Clear(); uvs.Clear();
            foreach (List<int> list in triangles) list.Clear();
            float x0 = r.xMin, x1 = r.xMax, y0 = r.yMin, y1 = r.yMax;
            // With a plate its outer edge is chamfered, and the sides start below the chamfer; without
            // one they start a hair behind the face, so the stone never covers it
            float rim = raise > 0f ? Mathf.Max(0f, Mathf.Min(edgeChamfer, raise * 0.8f, r.width / 4f, r.height / 4f)) : 0f;
            float front = raise > 0f ? -raise + rim : depth * 0.05f, back = depth;
            float d = back - front;

            // The back, then the four outer sides; each side's stone continues from the back's edge
            if (builtHoles.Count == 0)
                Quad(new Vector3(x0, y0, back), new Vector3(x1, y0, back), new Vector3(x1, y1, back), new Vector3(x0, y1, back), Vector3.forward,
                    UV(x0, y0), UV(x1, y0), UV(x1, y1), UV(x0, y1));
            else
                BuildBack(x0, x1, y0, y1, back);
            float z = raise > 0f ? -raise : 0f;
            OuterSide(new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(0f, -1f), Vector3.up, front, back, z, rim, x0, x1);
            OuterSide(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(0f, 1f), Vector3.down, front, back, z, rim, x0, x1);
            OuterSide(new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(1f, 0f), Vector3.left, front, back, z, rim, y0, y1);
            OuterSide(new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(-1f, 0f), Vector3.right, front, back, z, rim, y0, y1);

            if (raise > 0f)
            {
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
            plateRect = Rect.MinMaxRect(x0, y0, x1, y1);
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
            // Each recess's opening at the plate's face (kept on the flat plate: one at the panel's edge starts where
            // the rim's chamfer ends) and its floor, the recess less the chamfer
            recessFloors.Clear();
            recessOpenings.Clear();
            for (int k = 0; k < builtRecesses.Count; k++)
            {
                Rect full = builtRecesses[k];
                float c = Mathf.Clamp(builtRecessChamfer, 0f, Mathf.Min(full.width, full.height) / 4f);
                Rect f = givenFloors.Count > 0 ? givenFloors[k] : Rect.MinMaxRect(full.xMin + c, full.yMin + c, full.xMax - c, full.yMax - c);
                Rect s = Rect.MinMaxRect(Mathf.Max(full.xMin, x0), Mathf.Max(full.yMin, y0), Mathf.Min(full.xMax, x1), Mathf.Min(full.yMax, y1));
                // (a slope cut short by the rim is still a chamfer wide)
                float least = recess * 0.8f;
                if (s.xMin > full.xMin) f.xMin = Mathf.Max(f.xMin, s.xMin + least);
                if (s.yMin > full.yMin) f.yMin = Mathf.Max(f.yMin, s.yMin + least);
                if (s.xMax < full.xMax) f.xMax = Mathf.Min(f.xMax, s.xMax - least);
                if (s.yMax < full.yMax) f.yMax = Mathf.Min(f.yMax, s.yMax - least);
                recessOpenings.Add(s);
                recessFloors.Add(f);
                xs.Add(Mathf.Clamp(s.xMin, x0, x1)); xs.Add(Mathf.Clamp(s.xMax, x0, x1));
                ys.Add(Mathf.Clamp(s.yMin, y0, y1)); ys.Add(Mathf.Clamp(s.yMax, y0, y1));
                xs.Add(Mathf.Clamp(f.xMin, x0, x1)); xs.Add(Mathf.Clamp(f.xMax, x0, x1));
                ys.Add(Mathf.Clamp(f.yMin, y0, y1)); ys.Add(Mathf.Clamp(f.yMax, y0, y1));
            }
            foreach (Rect h in builtHoles)
            {
                xs.Add(Mathf.Clamp(h.xMin, x0, x1)); xs.Add(Mathf.Clamp(h.xMax, x0, x1));
                ys.Add(Mathf.Clamp(h.yMin, y0, y1)); ys.Add(Mathf.Clamp(h.yMax, y0, y1));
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
                    foreach (Rect h in builtHoles)
                        if (h.Contains(centre)) { inWell = true; break; }
                    if (inWell) continue;
                    bool stone = false;
                    foreach (Rect s in builtStone)
                        if (s.Contains(centre)) { stone = true; break; }
                    // In a recess: its floor, or nothing on its chamfer (the sloped quads cover that)
                    bool sunk = false, slope = false;
                    if (recess > 0f)
                        for (int k = 0; k < builtRecesses.Count; k++)
                        {
                            if (!recessOpenings[k].Contains(centre)) continue;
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
                    Rect s = recessOpenings[k], f = recessFloors[k], full = builtRecesses[k];
                    float xa = s.xMin, xb = s.xMax, ya = s.yMin, yb = s.yMax;
                    float fa = f.xMin, fb = f.xMax, ga = f.yMin, gb = f.yMax;
                    if (xb <= xa || yb <= ya) continue;
                    if (fa >= xa + 1e-6f || ga >= ya + 1e-6f)
                    {
                        // Where the opposite edge is, for the slopes' pictures (RecessMirrored)
                        float? mx = null, my = null;
                        if (builtRecessMirrored) { mx = full.xMin + full.xMax; my = full.yMin + full.yMax; }
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xb, ya, z), new Vector3(fb, ga, zr), new Vector3(fa, ga, zr), new Vector3(0f, 1f, -1f), null, my);
                        RecessQuad(new Vector3(xa, yb, z), new Vector3(xb, yb, z), new Vector3(fb, gb, zr), new Vector3(fa, gb, zr), new Vector3(0f, -1f, -1f), null, my);
                        RecessQuad(new Vector3(xa, ya, z), new Vector3(xa, yb, z), new Vector3(fa, gb, zr), new Vector3(fa, ga, zr), new Vector3(1f, 0f, -1f), mx, null);
                        RecessQuad(new Vector3(xb, ya, z), new Vector3(xb, yb, z), new Vector3(fb, gb, zr), new Vector3(fb, ga, zr), new Vector3(-1f, 0f, -1f), mx, null);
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
                bool glass = glassWells.Contains(w);
                WellWall(new Vector2(xa, ya), new Vector2(xa, yb), new Vector2(-1f, 0f), zc, d, Vector3.right, glass);
                WellWall(new Vector2(xb, ya), new Vector2(xb, yb), new Vector2(1f, 0f), zc, d, Vector3.left, glass);
                WellWall(new Vector2(xa, ya), new Vector2(xb, ya), new Vector2(0f, -1f), zc, d, Vector3.up, glass);
                WellWall(new Vector2(xa, yb), new Vector2(xb, yb), new Vector2(0f, 1f), zc, d, Vector3.down, glass);
            }
        }

        readonly List<float> wallSplits = new List<float>();

        // A well's wall from p0 to p1 (outside: the way out of the well), from zc down to the panel's face, in
        // stretches split where holes start and end: none beside a hole (a button standing in the glass has no
        // stone round it), nor, for a well in the glass, where it meets the plate's edge (the block's side is
        // glass there)
        void WellWall(Vector2 p0, Vector2 p1, Vector2 outside, float zc, float d, Vector3 outward, bool glass)
        {
            bool alongX = Mathf.Abs(p1.x - p0.x) > Mathf.Abs(p1.y - p0.y);
            float from = alongX ? p0.x : p0.y, to = alongX ? p1.x : p1.y;
            wallSplits.Clear();
            wallSplits.Add(from); wallSplits.Add(to);
            foreach (Rect h in builtHoles)
                foreach (float v in alongX ? new[] { h.xMin, h.xMax } : new[] { h.yMin, h.yMax })
                    if (v > from && v < to) wallSplits.Add(v);
            wallSplits.Sort();
            const float E = 1e-4f;
            for (int i = 0; i + 1 < wallSplits.Count; i++)
            {
                float sa = wallSplits[i], sb = wallSplits[i + 1];
                if (sb - sa <= 1e-5f) continue;
                Vector2 a = alongX ? new Vector2(sa, p0.y) : new Vector2(p0.x, sa);
                Vector2 b = alongX ? new Vector2(sb, p0.y) : new Vector2(p0.x, sb);
                Vector2 o = (a + b) / 2f + outside * E;
                if (InHole(o) || glass && !plateRect.Contains(o)) continue;
                Vector2 da = a + outside * d, db = b + outside * d;
                Quad(new Vector3(a.x, a.y, zc), new Vector3(b.x, b.y, zc), new Vector3(b.x, b.y, 0f), new Vector3(a.x, a.y, 0f), outward,
                    UV(a.x, a.y), UV(b.x, b.y), UV(db.x, db.y), UV(da.x, da.y));
            }
        }

        readonly List<Rect> recessFloors = new List<Rect>(), recessOpenings = new List<Rect>();

        // The back cut on a grid through the holes' edges, and each hole's stone walls from the plate's face to
        // the back. A wall's stretch beside a neighbouring hole (touching it) is left open
        void BuildBack(float x0, float x1, float y0, float y1, float back)
        {
            var bx = new List<float> { x0, x1 };
            var by = new List<float> { y0, y1 };
            foreach (Rect h in builtHoles)
            {
                bx.Add(Mathf.Clamp(h.xMin, x0, x1)); bx.Add(Mathf.Clamp(h.xMax, x0, x1));
                by.Add(Mathf.Clamp(h.yMin, y0, y1)); by.Add(Mathf.Clamp(h.yMax, y0, y1));
            }
            foreach (Rect w in glassWells)
            {
                bx.Add(Mathf.Clamp(w.xMin, x0, x1)); bx.Add(Mathf.Clamp(w.xMax, x0, x1));
                by.Add(Mathf.Clamp(w.yMin, y0, y1)); by.Add(Mathf.Clamp(w.yMax, y0, y1));
            }
            bx.Sort(); by.Sort();
            for (int i = 0; i + 1 < bx.Count; i++)
            {
                float xa = bx[i], xb = bx[i + 1];
                if (xb - xa <= 1e-5f) continue;
                for (int j = 0; j + 1 < by.Count; j++)
                {
                    float ya = by[j], yb = by[j + 1];
                    Vector2 centre = new Vector2((xa + xb) / 2f, (ya + yb) / 2f);
                    if (yb - ya <= 1e-5f || InHole(centre)) continue;
                    Quad(new Vector3(xa, ya, back), new Vector3(xb, ya, back), new Vector3(xb, yb, back), new Vector3(xa, yb, back), Vector3.forward,
                        UV(xa, ya), UV(xb, ya), UV(xb, yb), UV(xa, yb));
                }
            }

            float z = raise > 0f ? -raise : 0f, d = back - z;
            // Each wall in pieces between the grid's lines, skipped where the other side is a hole too
            foreach (Rect h in builtHoles)
            {
                float xa = Mathf.Max(h.xMin, x0), xb = Mathf.Min(h.xMax, x1), ya = Mathf.Max(h.yMin, y0), yb = Mathf.Min(h.yMax, y1);
                if (xb <= xa || yb <= ya) continue;
                const float E = 1e-4f;
                for (int j = 0; j + 1 < by.Count; j++)
                {
                    float sa = Mathf.Max(by[j], ya), sb = Mathf.Min(by[j + 1], yb);
                    if (sb - sa <= 1e-5f) continue;
                    float m = (sa + sb) / 2f;
                    HoleWall(new Vector2(xa - E, m), z, back, new Vector3(xa, sa, 0f), new Vector3(xa, sb, 0f), Vector3.right,
                        UV(xa, sa), UV(xa, sb), UV(xa - d, sb), UV(xa - d, sa));
                    HoleWall(new Vector2(xb + E, m), z, back, new Vector3(xb, sa, 0f), new Vector3(xb, sb, 0f), Vector3.left,
                        UV(xb, sa), UV(xb, sb), UV(xb + d, sb), UV(xb + d, sa));
                }
                for (int i = 0; i + 1 < bx.Count; i++)
                {
                    float sa = Mathf.Max(bx[i], xa), sb = Mathf.Min(bx[i + 1], xb);
                    if (sb - sa <= 1e-5f) continue;
                    float m = (sa + sb) / 2f;
                    HoleWall(new Vector2(m, ya - E), z, back, new Vector3(sa, ya, 0f), new Vector3(sb, ya, 0f), Vector3.up,
                        UV(sa, ya), UV(sb, ya), UV(sb, ya - d), UV(sa, ya - d));
                    HoleWall(new Vector2(m, yb + E), z, back, new Vector3(sa, yb, 0f), new Vector3(sb, yb, 0f), Vector3.down,
                        UV(sa, yb), UV(sb, yb), UV(sb, yb + d), UV(sa, yb + d));
                }
            }
        }

        // One of the block's outer sides, from p0 to p1 (inward: into the block), with its stretch of the plate's
        // rim chamfer, in stretches split where holes start and end: where a hole reaches the edge the side is
        // glass from the face back, with no rim (only glass touches it there); elsewhere stone from the back to
        // the rim, and the rim up to the plate (its inner edge clamped to the plate, lo..hi less the rim)
        void OuterSide(Vector2 p0, Vector2 p1, Vector2 inward, Vector3 outward, float front, float back, float z, float rim, float lo, float hi)
        {
            bool alongX = inward.x == 0f;
            float from = alongX ? p0.x : p0.y, to = alongX ? p1.x : p1.y;
            wallSplits.Clear();
            wallSplits.Add(from); wallSplits.Add(to);
            foreach (Rect h in builtHoles)
                foreach (float v in alongX ? new[] { h.xMin, h.xMax } : new[] { h.yMin, h.yMax })
                    if (v > from && v < to) wallSplits.Add(v);
            foreach (Rect h in glassWells)
                foreach (float v in alongX ? new[] { h.xMin, h.xMax } : new[] { h.yMin, h.yMax })
                    if (v > from && v < to) wallSplits.Add(v);
            wallSplits.Sort();
            var splits = new List<float>(wallSplits);
            float d = back - front;
            const float E = 1e-4f;
            for (int i = 0; i + 1 < splits.Count; i++)
            {
                float sa = splits[i], sb = splits[i + 1];
                if (sb - sa <= 1e-5f) continue;
                Vector2 a = alongX ? new Vector2(sa, p0.y) : new Vector2(p0.x, sa);
                Vector2 b = alongX ? new Vector2(sb, p0.y) : new Vector2(p0.x, sb);
                // (as far in as EdgeSnap, so a well in the glass ending a hair short of the edge still counts)
                Vector2 probe = (a + b) / 2f + inward * (EdgeSnap + E);
                if (InHole(probe))
                {
                    // From the plate's surface (its glass's front) back
                    Vector2 fa = a + inward * (back - z), fb = b + inward * (back - z);
                    Quad(new Vector3(a.x, a.y, z), new Vector3(b.x, b.y, z), new Vector3(b.x, b.y, back), new Vector3(a.x, a.y, back), outward,
                            UV(a.x, a.y), UV(b.x, b.y), UV(fb.x, fb.y), UV(fa.x, fa.y), Glass);
                    continue;
                }
                if (InGlassWell(probe))
                {
                    // A button in the glass reaching the edge: its stone column from the panel's face back, no rim
                    Quad(new Vector3(a.x, a.y, 0f), new Vector3(b.x, b.y, 0f), new Vector3(b.x, b.y, back), new Vector3(a.x, a.y, back), outward,
                        UV(a.x, a.y), UV(b.x, b.y), UV(b.x + inward.x * back, b.y + inward.y * back), UV(a.x + inward.x * back, a.y + inward.y * back));
                    continue;
                }
                Vector2 da = a + inward * d, db = b + inward * d;
                Quad(new Vector3(a.x, a.y, back), new Vector3(b.x, b.y, back), new Vector3(b.x, b.y, front), new Vector3(a.x, a.y, front), outward,
                    UV(a.x, a.y), UV(b.x, b.y), UV(db.x, db.y), UV(da.x, da.y));
                if (rim <= 0f) continue;
                float ia = Mathf.Clamp(sa, lo + rim, hi - rim), ib = Mathf.Clamp(sb, lo + rim, hi - rim);
                Vector2 ca = (alongX ? new Vector2(ia, p0.y) : new Vector2(p0.x, ia)) + inward * rim;
                Vector2 cb = (alongX ? new Vector2(ib, p0.y) : new Vector2(p0.x, ib)) + inward * rim;
                Quad(new Vector3(a.x, a.y, front), new Vector3(b.x, b.y, front), new Vector3(cb.x, cb.y, z), new Vector3(ca.x, ca.y, z),
                    new Vector3(-inward.x, -inward.y, -1f), UV(a.x, a.y), UV(b.x, b.y), UV(cb.x, cb.y), UV(ca.x, ca.y));
            }
        }

        // One stretch of a hole's wall, a to b along it, facing into the hole, beside the point outside it: none
        // where that's another hole or past the block's edge (OuterSide builds that); beside a well in the glass
        // (a button standing in it, on a column of stone behind it) stone from the panel's face back, the button's
        // own sides in front of it; else stone from the plate's face back
        void HoleWall(Vector2 outside, float z, float back, Vector3 a, Vector3 b, Vector3 outward, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            if (InHole(outside) || !built.Contains(outside)) return;
            float front = InGlassWell(outside) ? 0f : z;
            Quad(new Vector3(a.x, a.y, front), new Vector3(b.x, b.y, front), new Vector3(b.x, b.y, back), new Vector3(a.x, a.y, back), outward,
                uvA, uvB, uvC, uvD);
        }

        const float EdgeSnap = 0.0005f;
        readonly List<Rect> rawHoles = new List<Rect>();
        readonly List<Rect> glassWells = new List<Rect>();
        Rect plateRect;

        bool InGlassWell(Vector2 p)
        {
            foreach (Rect w in glassWells)
                if (w.Contains(p)) return true;
            return false;
        }

        bool InHole(Vector2 p)
        {
            foreach (Rect h in builtHoles)
                if (h.Contains(p)) return true;
            return false;
        }

        // A recess's edge: the face material where it is on the face (so its picture's bevel shows on the
        // slope), else stone. mirrorX, mirrorY: the recess's edges' sum along an axis, to show the opposite
        // edge's picture instead (null: not mirrored along it)
        void RecessQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, float? mirrorX = null, float? mirrorY = null)
        {
            if (faceMaterial != null)
                Quad(a, b, c, d, outward, SlopeUV(a, mirrorX, mirrorY), SlopeUV(b, mirrorX, mirrorY), SlopeUV(c, mirrorX, mirrorY), SlopeUV(d, mirrorX, mirrorY), Face);
            else
                Quad(a, b, c, d, outward, UV(a.x, a.y), UV(b.x, b.y), UV(c.x, c.y), UV(d.x, d.y));
        }

        Vector2 SlopeUV(Vector3 p, float? mirrorX, float? mirrorY)
        {
            return FaceUV(mirrorX.HasValue ? mirrorX.Value - p.x : p.x, mirrorY.HasValue ? mirrorY.Value - p.y : p.y);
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
