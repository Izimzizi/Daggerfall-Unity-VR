using System;
using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // Daggerfall's own UI pictures and pixel font, loaded from the player's game files the way DFU loads
    // them, for the world-space menus. Nothing here ships with the mod.
    public static class DFArt
    {
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        // A whole IMG picture, upright as a texture; null when it can't be loaded. Show part of it with
        // UV (DFU's sub-rect overload of GetTextureFromImg ignores the rect's y). Every pixel is opaque:
        // the transparent ones (palette index 0) take the picture's average colour, so a 3D block's
        // sides, stretched from its edge pixels, never vanish (Block3D).
        public static Texture2D Img(string name)
        {
            Texture2D texture;
            if (cache.TryGetValue(name, out texture) && texture != null)
                return texture;
            try
            {
                texture = DaggerfallUI.GetTextureFromImg(name, TextureFormat.ARGB32, false);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Could not load " + name + ": " + e.Message);
                texture = null;
            }
            if (texture != null)
            {
                texture = MakeOpaque(texture);
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                try { MakeSmooth(texture, texture.GetPixels32()); }
                catch (Exception e) { Plugin.LoggerInstance.LogWarning("No smooth copy of " + name + ": " + e.Message); }
            }
            cache[name] = texture;
            return texture;
        }

        // Mipmapped copy (see Mipmapped), kept readable for Tile and StoneSlab
        static Texture2D MakeOpaque(Texture2D texture)
        {
            try
            {
                Color32[] pixels = texture.GetPixels32();
                long r = 0, g = 0, b = 0, count = 0;
                foreach (Color32 c in pixels)
                {
                    if (c.a == 0) continue;
                    r += c.r; g += c.g; b += c.b; count++;
                }
                Color32 fill = count > 0 ? new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), 255) : new Color32(64, 60, 56, 255);
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = pixels[i].a == 0 ? fill : new Color32(pixels[i].r, pixels[i].g, pixels[i].b, 255);
                Texture2D opaque = new Texture2D(texture.width, texture.height, TextureFormat.ARGB32, true) { name = texture.name };
                opaque.SetPixels32(pixels);
                opaque.Apply(true, false);
                UnityEngine.Object.Destroy(texture);
                return Register(opaque);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Could not make " + texture.name + " opaque: " + e.Message);
                return texture;
            }
        }

        // Pixel art seen from further away than its pixels' size shimmers in VR when it has no mipmaps:
        // each screen pixel picks one texel, a different one with every movement of the head. Everything
        // the mod draws in the world is made with a mip chain (Apply(true)) and stays point filtered, so it's
        // sharp close up and picks the nearest averaged level further away. Textures that are seen only
        // close up or drawn into DFU's UI don't need it.
        public const bool Mipmapped = true;

        // The settings window's Graphics section (Settings.txt line 16): off pushes every registered texture's
        // mip bias far negative, so it always samples its full size, as without mipmaps
        static readonly List<Texture> mipmapped = new List<Texture>();
        static bool mipsOn = true;
        const float NoMipsBias = -16f;

        // Pixel art shown larger than its pixels, point filtered, has hard steps between them that crawl as
        // the head moves (MSAA only smooths the edges of geometry, not those inside a texture). So each
        // picture, stone slab and line of text also gets a copy SmoothScale times as large, trilinear, which
        // is what's shown (PixelImage, Block3D and the stone materials take Smooth(texture)): the step
        // between two of its pixels blends over a quarter of a pixel, still sharp but steady. The originals
        // keep their size for everything that measures or reads them. SmoothOn (Graphics section, line 16)
        // switches the copies to point filtering, which looks like the originals, for comparing.
        internal const int SmoothScale = 4;
        static readonly Dictionary<Texture, Texture2D> smoothOf = new Dictionary<Texture, Texture2D>();
        static bool smoothOn = true;

        public static Texture Smooth(Texture texture)
        {
            Texture2D smooth;
            return texture != null && smoothOf.TryGetValue(texture, out smooth) && smooth != null ? smooth : texture;
        }

        static void MakeSmooth(Texture2D native, Color32[] pixels)
        {
            Texture2D smooth = SmoothCopy(pixels, native.width, native.height, native.name, native.wrapMode);
            if (smooth != null) smoothOf[native] = smooth;
        }

        // A smooth copy of a picture's pixels (bottom row first), switched by SmoothOn like the others. Fully
        // transparent pixels take the colour of their opaque neighbours, so the smooth edge of a cut-out
        // shape (alpha blended) doesn't darken towards the transparent pixels' black.
        public static Texture2D SmoothCopy(Color32[] pixels, int w, int h, string name, TextureWrapMode wrap)
        {
            int k = SmoothScale;
            if (pixels == null || w <= 0 || h <= 0 || pixels.Length < w * h) return null;
            pixels = Bleed(pixels, w, h);
            Color32[] big = new Color32[w * k * h * k];
            for (int y = 0; y < h * k; y++)
            {
                int from = (y / k) * w, to = y * w * k;
                for (int x = 0; x < w * k; x++)
                    big[to + x] = pixels[from + x / k];
            }
            Texture2D smooth = new Texture2D(w * k, h * k, TextureFormat.ARGB32, true)
            {
                name = name + " (smooth)", wrapMode = wrap, anisoLevel = 4,
                filterMode = smoothOn ? FilterMode.Trilinear : FilterMode.Point,
            };
            smooth.SetPixels32(big);
            smooth.Apply(true, true);
            Register(smooth);
            RegisterSmoothFilter(smooth);
            return smooth;
        }

        // Transparent pixels next to opaque ones (two rings) get their average colour, alpha kept
        static Color32[] Bleed(Color32[] source, int w, int h)
        {
            bool any = false;
            foreach (Color32 c in source) if (c.a == 0) { any = true; break; }
            if (!any) return source;
            Color32[] pixels = (Color32[])source.Clone();
            for (int pass = 0; pass < 2; pass++)
            {
                Color32[] next = (Color32[])pixels.Clone();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (source[i].a != 0) continue;
                        int r = 0, g = 0, b = 0, n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                                Color32 c = pixels[ny * w + nx];
                                // Opaque, or already bled into (colour without alpha)
                                if (c.a == 0 && c.r == 0 && c.g == 0 && c.b == 0) continue;
                                r += c.r; g += c.g; b += c.b; n++;
                            }
                        if (n > 0) next[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 0);
                    }
                pixels = next;
            }
            return pixels;
        }

        // Render textures drawn smooth (the game's UI texture, the wrist HUD's), switched with the smooth copies
        static readonly List<Texture> smoothFiltered = new List<Texture>();

        public static void RegisterSmoothFilter(Texture texture)
        {
            if (texture == null) return;
            smoothFiltered.RemoveAll(t => t == null);
            smoothFiltered.Add(texture);
            texture.filterMode = smoothOn ? FilterMode.Trilinear : FilterMode.Point;
        }

        public static bool SmoothOn
        {
            get { return smoothOn; }
            set
            {
                smoothOn = value;
                foreach (Texture2D smooth in smoothOf.Values)
                    if (smooth != null) smooth.filterMode = value ? FilterMode.Trilinear : FilterMode.Point;
                smoothFiltered.RemoveAll(t => t == null);
                foreach (Texture t in smoothFiltered) t.filterMode = value ? FilterMode.Trilinear : FilterMode.Point;
                Plugin.LoggerInstance.LogInfo("Smooth pixel art " + (value ? "on" : "off") + " on " + smoothOf.Count + " textures");
            }
        }

        public static T Register<T>(T texture) where T : Texture
        {
            if (texture == null) return texture;
            mipmapped.RemoveAll(t => t == null);
            mipmapped.Add(texture);
            texture.mipMapBias = mipsOn ? 0f : NoMipsBias;
            return texture;
        }

        public static bool MipsOn
        {
            get { return mipsOn; }
            set
            {
                mipsOn = value;
                mipmapped.RemoveAll(t => t == null);
                foreach (Texture t in mipmapped) t.mipMapBias = value ? 0f : NoMipsBias;
                Plugin.LoggerInstance.LogInfo("Mipmaps " + (value ? "on" : "off") + " on " + mipmapped.Count + " textures");
            }
        }

        // A large, continuous slab of plain stone in the colours of Daggerfall's stone (the inside of
        // MAIN02I0.IMG's frame): smooth noise with fine grain, given the stone's own colours by rank, so
        // it has the same mix of dark and light pixels without repeating. Brightness darkens it (sides).
        public static Texture2D StoneSlab(int width, int height, float brightness)
        {
            string key = "slab:" + width + "x" + height + "@" + brightness;
            Texture2D slab;
            if (cache.TryGetValue(key, out slab) && slab != null)
                return slab;

            Color32[] pixels = StonePixels(width, height, brightness);
            slab = new Texture2D(width, height, TextureFormat.ARGB32, Mipmapped);
            slab.SetPixels32(pixels);
            slab.filterMode = FilterMode.Point;
            slab.wrapMode = TextureWrapMode.Mirror;
            slab.Apply(Mipmapped, true);
            Register(slab);
            MakeSmooth(slab, pixels);
            cache[key] = slab;
            return slab;
        }

        // The slab's pixels (bottom row first), for pictures painted on its stone (PixelCanvas)
        public static Color32[] StonePixels(int width, int height, float brightness)
        {
            // The stone's colours, darkest first
            Color32[] colours = null;
            Texture2D source = Img("MAIN02I0.IMG");
            if (source != null)
            {
                try
                {
                    int x = Mathf.Min(15, source.width - 1), w = Mathf.Min(170, source.width - x);
                    int h = Mathf.Min(35, source.height), y = Mathf.Clamp(source.height - 40, 0, source.height - h);
                    Color32[] all = source.GetPixels32();
                    colours = new Color32[w * h];
                    for (int row = 0; row < h; row++)
                        System.Array.Copy(all, (y + row) * source.width + x, colours, row * w, w);
                }
                catch (Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Stone colours: " + e.Message);
                    colours = null;
                }
            }
            if (colours == null || colours.Length == 0)
            {
                colours = new Color32[16];
                for (int i = 0; i < colours.Length; i++)
                    colours[i] = new Color32((byte)(50 + i * 5), (byte)(48 + i * 5), (byte)(46 + i * 5), 255);
            }
            float[] luminance = new float[colours.Length];
            for (int i = 0; i < colours.Length; i++)
                luminance[i] = colours[i].r * 0.3f + colours[i].g * 0.59f + colours[i].b * 0.11f;
            System.Array.Sort(luminance, colours);

            int count = width * height;
            float[] noise = new float[count];
            int[] order = new int[count];
            System.Random random = new System.Random(1234);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float value = 0f, amplitude = 1f, frequency = 1f / 64f;
                    for (int octave = 0; octave < 5; octave++)
                    {
                        value += amplitude * Mathf.PerlinNoise(x * frequency + 17.3f * octave, y * frequency + 41.7f * octave);
                        amplitude *= 0.5f;
                        frequency *= 2f;
                    }
                    noise[y * width + x] = value + (float)random.NextDouble() * 0.35f;
                    order[y * width + x] = y * width + x;
                }
            System.Array.Sort(noise, order);

            Color32[] pixels = new Color32[count];
            for (int rank = 0; rank < count; rank++)
            {
                Color32 c = colours[(int)((long)rank * colours.Length / count)];
                pixels[order[rank]] = new Color32((byte)(c.r * brightness), (byte)(c.g * brightness), (byte)(c.b * brightness), 255);
            }
            return pixels;
        }

        // Plain stone inside MAIN02I0.IMG's frame (it has a light border and scroll arrows on the left)
        static readonly Rect StoneInterior = new Rect(15, 5, 170, 35);

        // The UV rect of a different patch of plain stone for each index (width x height in the
        // picture's pixels, at most the plain area), so stone buttons don't all look stamped from one
        public static Rect StonePatch(Texture2D stone, int index, float width, float height)
        {
            if (stone == null) return new Rect(0, 0, 1, 1);
            Rect area = Rect.MinMaxRect(Mathf.Min(StoneInterior.xMin, stone.width - 1), Mathf.Min(StoneInterior.yMin, stone.height - 1),
                Mathf.Min(StoneInterior.xMax, stone.width), Mathf.Min(StoneInterior.yMax, stone.height));
            float w = Mathf.Min(width, area.width), h = Mathf.Min(height, area.height);
            float x = area.x + (index * 37) % Mathf.Max(1f, area.width - w);
            float y = area.y + (index * 7) % Mathf.Max(1f, area.height - h);
            return UV(stone, new Rect(Mathf.Floor(x), Mathf.Floor(y), Mathf.Floor(w), Mathf.Floor(h)));
        }

        // The UV rect of a part of a picture given in its pixels, top-left origin (as DFU's UI code gives them)
        public static Rect UV(Texture texture, Rect rect)
        {
            if (texture == null) return new Rect(0, 0, 1, 1);
            float w = texture.width, h = texture.height;
            return new Rect(rect.x / w, 1f - rect.yMax / h, rect.width / w, rect.height / h);
        }

        // A line of text in DFU's classic pixel font, white on transparent (tint it with the RawImage's colour).
        // Null when the font isn't loaded yet.
        public static Texture2D Text(string text)
        {
            string key = "text:" + text;
            Texture2D texture;
            if (cache.TryGetValue(key, out texture) && texture != null)
                return texture;

            DaggerfallFont font = DaggerfallUI.DefaultFont;
            if (font == null)
                return null;
            int height = font.GlyphHeight;
            int spacing = Mathf.Max(1, Mathf.RoundToInt(font.GlyphSpacing));
            var glyphs = new List<DaggerfallFont.GlyphInfo>();
            int width = 0;
            foreach (char c in text)
            {
                int code = c;
                if (!font.HasGlyph(code)) code = DaggerfallFont.SpaceCode;
                if (!font.HasGlyph(code)) continue;
                DaggerfallFont.GlyphInfo glyph = font.GetGlyph(code);
                if (glyph.colors == null) continue;
                if (glyphs.Count > 0) width += spacing;
                glyphs.Add(glyph);
                width += glyph.width;
            }
            if (width == 0 || height == 0)
                return null;

            texture = new Texture2D(width, height, TextureFormat.ARGB32, Mipmapped);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            // Transparent white, so the mip levels don't darken the letters' edges
            Color32[] pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);
            int x = 0;
            foreach (DaggerfallFont.GlyphInfo glyph in glyphs)
            {
                // Glyph colours are rows of glyph.width, bottom row first, like a texture
                for (int gy = 0; gy < height; gy++)
                    for (int gx = 0; gx < glyph.width; gx++)
                    {
                        int source = gy * glyph.width + gx;
                        if (source >= glyph.colors.Length) continue;
                        Color32 c = glyph.colors[source];
                        // The font is drawn in a colour; only its shape is wanted
                        pixels[gy * width + x + gx] = c.a > 0 ? new Color32(255, 255, 255, c.a) : new Color32(255, 255, 255, 0);
                    }
                x += glyph.width + spacing;
            }
            texture.SetPixels32(pixels);
            texture.Apply(Mipmapped, true);
            Register(texture);
            MakeSmooth(texture, pixels);
            cache[key] = texture;
            textPixels[texture] = pixels;
            return texture;
        }

        // A Text texture's pixels (rows bottom up), kept since the texture itself isn't readable: the VR settings
        // window builds its voxel letters from them. Null for any other texture.
        public static Color32[] TextPixels(Texture2D texture)
        {
            Color32[] pixels;
            return texture != null && textPixels.TryGetValue(texture, out pixels) ? pixels : null;
        }
        static readonly Dictionary<Texture2D, Color32[]> textPixels = new Dictionary<Texture2D, Color32[]>();
    }
}
