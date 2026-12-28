using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DFUVR
{
    // What's written in chalk on a canvas, on top of what's painted on that, or on the wood it hangs before: words, lines,
    // boxes to tick. Unlike the pictures it isn't made of Daggerfall's pixels, so it's drawn Scale times finer, on the
    // graphics card by DFUVR/Chalk, which makes it crumble like chalk: it's written anew as each thing lands in the pot, which
    // mustn't be felt. Its letters are Daggerfall's small font drawn stroke by stroke. A hand wipes it off again (Wipe). Places
    // are in the canvas's pixels, x to the right and y down.
    class ChalkSheet
    {
        // Texels in a pixel of the canvas
        public const int Scale = 8;

        // ---- What's written ----

        struct Stroke
        {
            public Vector2 from, to;
            public float wide;
            public Color32 chalk;
        }

        // What it's on
        public readonly PixelCanvas canvas;
        readonly List<Stroke> strokes = new List<Stroke>();
        readonly int seed;
        // Changes with what's written
        public int Hash { get; private set; }

        public ChalkSheet(PixelCanvas canvas, int seed)
        {
            this.canvas = canvas;
            this.seed = seed;
            Hash = 1;
            canvas.chalk = this;
        }

        void Count(string what, float x, float y, float size, Color32 chalk)
        {
            unchecked { Hash = ((((Hash * 31 + what.GetHashCode()) * 31 + x.GetHashCode()) * 31 + y.GetHashCode()) * 31 + size.GetHashCode()) * 31 + (chalk.r | chalk.g << 8 | chalk.b << 16); }
        }

        // 0 to 1, the same each time
        static float Chance(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u;
                h = (h ^ h >> 13) * 1274126177u;
                return (h ^ h >> 16) % 10007u / 10006f;
            }
        }

        static float Off(int a, int b) { return Chance(a, b) * 2f - 1f; }

        // How much smaller than asked for a line is written at most, to fit
        const float Smallest = 0.78f;

        // How wide a line is
        public static float Width(string line, float size = 1f) { return Of(line, widths, PixelCanvas.Width) * size; }

        // A line of writing, from x or with its middle there, its capitals' middle at y. No wider than most: smaller first, and
        // then cut off. How wide it is
        public float Write(float x, float y, string line, Color32 chalk, float size = 1f, float most = 1000f, bool centred = false)
        {
            if (string.IsNullOrEmpty(line)) return 0f;
            float whole = Width(line, size);
            if (whole > most) size *= Mathf.Max(Smallest, most / whole);
            if (Width(line, size) > most + 0.01f)
            {
                while (line.Length > 0 && Width(line + "...", size) > most) line = line.Substring(0, line.Length - 1);
                line = line.TrimEnd() + "...";
            }
            float wide = Width(line, size), left = centred ? x - wide / 2f : x;
            Count(line, left, y, size, chalk);
            Draw(line, new Vector2(left, y - PixelCanvas.Capital / 2f * size), size, chalk);
            return wide;
        }

        // One of a list, in a row so high: a name that's too long for its room goes on a second line, if there's room for that
        public void Row(float x, float y, string name, Color32 chalk, float high, float most)
        {
            float size = Mathf.Min(1f, high / 12f);
            if (high < 16f || Width(name, size * Smallest) <= most)
            {
                Write(x, y, name, chalk, size, most);
                return;
            }
            List<string> lines = Wrap(name, most, Smallest, 2);
            for (int i = 0; i < lines.Count; i++) Write(x, y + (i - (lines.Count - 1) / 2f) * 7.8f, lines[i], chalk, Smallest, most);
        }

        // Daggerfall's letters as a hand would draw them: a stroke from each pixel's middle to those next to it, never quite
        // straight
        void Draw(string line, Vector2 corner, float size, Color32 chalk)
        {
            HashSet<int> lit = Of(line, pixels, PixelsOf);
            float wide = 0.92f * Mathf.Lerp(1f, size, 0.7f);
            int own = seed + strokes.Count;
            foreach (int p in lit)
            {
                Vector2 from = corner + At(p, own) * size;
                bool right = lit.Contains(p + 1), below = lit.Contains(p + Across);
                if (right) Stretch(from, corner + At(p + 1, own) * size, wide, chalk);
                if (below) Stretch(from, corner + At(p + Across, own) * size, wide, chalk);
                // (across a corner only when nothing goes round it)
                if (!below && !right && lit.Contains(p + Across + 1)) Stretch(from, corner + At(p + Across + 1, own) * size, wide, chalk);
                if (!below && !lit.Contains(p - 1) && lit.Contains(p + Across - 1)) Stretch(from, corner + At(p + Across - 1, own) * size, wide, chalk);
                if (!right && !below) Stretch(from, from, wide, chalk);
            }
        }

        // A line's pixels, each x + y * Across with the first at 1, 1
        const int Across = 4096;
        static HashSet<int> PixelsOf(string line)
        {
            var made = new HashSet<int>();
            foreach (Vector2Int p in PixelCanvas.Letters(1, 1, line)) made.Add(p.x + p.y * Across);
            return made;
        }

        // Daggerfall's font takes its time, and the same names are written over and over
        static readonly Dictionary<string, HashSet<int>> pixels = new Dictionary<string, HashSet<int>>();
        static readonly Dictionary<string, int> widths = new Dictionary<string, int>();

        static T Of<T>(string line, Dictionary<string, T> known, System.Func<string, T> make)
        {
            T t;
            if (known.TryGetValue(line, out t)) return t;
            if (known.Count > 400) known.Clear();
            return known[line] = make(line);
        }

        // The middle of one, a little off
        static Vector2 At(int p, int own)
        {
            const float Shake = 0.09f;
            return new Vector2(p % Across - 0.5f + Shake * Off(p, own), p / Across - 0.5f + Shake * Off(p, own + 5));
        }

        void Stretch(Vector2 from, Vector2 to, float wide, Color32 chalk) { strokes.Add(new Stroke { from = from, to = to, wide = wide, chalk = chalk }); }

        // A line drawn by hand, neither quite straight nor as thick all along
        public void Line(float x0, float y0, float x1, float y1, Color32 chalk, float wide = 0.62f)
        {
            Count("line", x0 + x1 * 7f, y0 + y1 * 7f, wide, chalk);
            Vector2 from = new Vector2(x0, y0), way = new Vector2(x1, y1) - from;
            int steps = Mathf.Max(2, Mathf.CeilToInt(way.magnitude / 1.5f)), by = seed + strokes.Count;
            Vector2 aside = new Vector2(-way.y, way.x).normalized;
            Vector2 last = from;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps, along = way.magnitude * t;
                Vector2 now = from + way * t + aside * 0.36f * (Mathf.PerlinNoise(along * 0.22f + by * 3.7f, by * 1.3f) - 0.5f);
                Stretch(last, now, wide * (0.8f + 0.5f * Mathf.PerlinNoise(along * 0.5f, by * 2.1f)), chalk);
                last = now;
            }
        }

        // A box to tick, 8 large
        public void Box(float x, float y, bool ticked)
        {
            Line(x, y + 0.4f, x + 8f, y, ChalkArt.Chalk);
            Line(x + 8f, y, x + 7.75f, y + 8f, ChalkArt.Chalk);
            Line(x + 7.75f, y + 8f, x + 0.1f, y + 7.6f, ChalkArt.Chalk);
            Line(x + 0.1f, y + 7.6f, x, y + 0.4f, ChalkArt.Chalk);
            if (!ticked) return;
            Line(x + 1.6f, y + 3.6f, x + 3.6f, y + 6.8f, ChalkArt.Green, 1f);
            Line(x + 3.6f, y + 6.8f, x + 10f, y - 2f, ChalkArt.Green, 1f);
        }

        // In lines no wider than most, broken between words; the last of so many has all that's left
        public static List<string> Wrap(string text, float most, float size = 1f, int lines = 99)
        {
            var made = new List<string>();
            string current = "";
            foreach (string word in text.Split(' '))
            {
                string longer = current.Length > 0 ? current + " " + word : word;
                if (current.Length > 0 && made.Count < lines - 1 && Width(longer, size) > most)
                {
                    made.Add(current);
                    current = word;
                }
                else
                    current = longer;
            }
            made.Add(current);
            return made;
        }

        // As much of a text as there's room for, closer together before its last sentences are left out
        public void Flow(string text, Color32 chalk, float left, float right, float top, float bottom)
        {
            while (true)
            {
                int end = text.TrimEnd('.').LastIndexOf(". ");
                List<string> lines = Wrap(text, right - left);
                foreach (int high in new[] { BookArt.Line, BookArt.Line - 1 })
                {
                    if (top + high * lines.Count > bottom && (high == BookArt.Line || end > 0)) continue;
                    for (int i = 0; i < lines.Count; i++) Write(left, top + high * (i + 0.5f), lines[i], chalk, 1f, right - left);
                    return;
                }
                text = text.Substring(0, text.TrimEnd('.').LastIndexOf(". ") + 1);
            }
        }

        // ---- Drawing it ----

        static Material material;
        static Mesh mesh;
        static readonly List<Vector3> at = new List<Vector3>();
        static readonly List<Vector2> uv = new List<Vector2>(), more = new List<Vector2>();
        static readonly List<Color> colours = new List<Color>();
        static readonly List<int> triangles = new List<int>();

        // The sheet's picture, onto a texture Scale times the canvas's size: the chalk on what's under it (the canvas's own
        // picture), or without that only the chalk, all of one colour then
        public void Paint(Texture under, RenderTexture onto)
        {
            if (material == null) material = new Material(VRShaders.Chalk) { name = "DFUVR Chalk", hideFlags = HideFlags.HideAndDontSave };
            RenderTexture before = RenderTexture.active;
            RenderTexture mask = RenderTexture.GetTemporary(new RenderTextureDescriptor(canvas.width * Scale, canvas.height * Scale, RenderTextureFormat.ARGB32, 0) { useMipMap = true, autoGenerateMips = false, sRGB = false });
            mask.filterMode = FilterMode.Trilinear;
            mask.wrapMode = TextureWrapMode.Clamp;
            Graphics.SetRenderTarget(mask);
            GL.Clear(false, true, Color.clear);
            material.SetFloat("_Scale", Scale);
            MeshStrokes();
            DrawMesh(0, canvas.width, canvas.height);
            mask.GenerateMips();
            Color ink = strokes.Count > 0 ? strokes[0].chalk : ChalkArt.Chalk;
            material.SetTexture("_Under", under);
            material.SetColor("_Ink", under == null ? ink : Color.clear);
            material.SetFloat("_Seed", seed % 97);
            Graphics.Blit(mask, onto, material, 1);
            onto.GenerateMips();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(mask);
        }

        // What's in the lists, in the canvas's pixels. With a view of its own: Graphics.DrawMeshNow draws as seen by the camera that
        // drew last, whatever GL's matrices are, so away from the world's middle nothing would be on the canvas
        static CommandBuffer drawing;

        static void DrawMesh(int pass, int w, int h)
        {
            if (at.Count > 0)
            {
                if (mesh == null) mesh = new Mesh { name = "DFUVR Chalk", hideFlags = HideFlags.HideAndDontSave };
                mesh.Clear();
                mesh.indexFormat = at.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(at);
                mesh.SetUVs(0, uv);
                mesh.SetUVs(1, more);
                mesh.SetColors(colours);
                mesh.SetTriangles(triangles, 0);
                if (drawing == null) drawing = new CommandBuffer { name = "DFUVR Chalk" };
                drawing.Clear();
                drawing.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, w, h, 0f, -1f, 100f));
                drawing.DrawMesh(mesh, Matrix4x4.identity, material, 0, pass);
                Graphics.ExecuteCommandBuffer(drawing);
            }
            at.Clear();
            uv.Clear();
            more.Clear();
            colours.Clear();
            triangles.Clear();
        }

        static void Corner(Vector2 p, Vector2 u, Vector2 m, Color colour)
        {
            at.Add(p);
            uv.Add(u);
            more.Add(m);
            colours.Add(colour);
        }

        // The last four corners are a quad's, one after the other round it
        static void Close()
        {
            int i = at.Count - 4;
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
        }

        void MeshStrokes()
        {
            foreach (Stroke s in strokes)
            {
                Vector2 way = s.to - s.from;
                float length = way.magnitude, half = s.wide / 2f, reach = half + 1f / Scale;
                way = length > 0.0001f ? way / length : Vector2.right;
                Vector2 aside = new Vector2(-way.y, way.x), m = new Vector2(length, half);
                Corner(s.from - (way + aside) * reach, new Vector2(-reach, -reach), m, s.chalk);
                Corner(s.to + (way - aside) * reach, new Vector2(length + reach, -reach), m, s.chalk);
                Corner(s.to + (way + aside) * reach, new Vector2(length + reach, reach), m, s.chalk);
                Corner(s.from + (aside - way) * reach, new Vector2(-reach, reach), m, s.chalk);
                Close();
            }
        }

        // A hand goes over the picture Paint made, across what's `swept` of it, as far as it `went` in this step (the canvas's
        // pixels): what's written there is drawn along with it, and so much of it (0 to 1) comes off what's under it
        public static void Wipe(Texture under, RenderTexture onto, int w, int h, Rect swept, Vector2 went, float much)
        {
            if (material == null || onto == null) return;
            RenderTexture before = RenderTexture.active, was = RenderTexture.GetTemporary(onto.width, onto.height, 0, onto.format);
            was.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(onto, was);
            Graphics.SetRenderTarget(onto);
            material.SetTexture("_MainTex", was);
            material.SetTexture("_Under", under);
            material.SetVector("_Swept", new Vector4(swept.xMin, swept.yMin, swept.xMax, swept.yMax));
            material.SetVector("_Went", new Vector4(went.x / w, -went.y / h, 0f, 0f));
            material.SetFloat("_Much", much);
            Rect all = Rect.MinMaxRect(Mathf.Max(0f, swept.xMin), Mathf.Max(0f, swept.yMin), Mathf.Min(w, swept.xMax), Mathf.Min(h, swept.yMax));
            foreach (Vector2 p in new[] { all.min, new Vector2(all.xMax, all.yMin), all.max, new Vector2(all.xMin, all.yMax) })
                Corner(p, new Vector2(p.x / w, 1f - p.y / h), p, Color.white);
            Close();
            DrawMesh(2, w, h);
            onto.GenerateMips();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(was);
        }
    }
}
