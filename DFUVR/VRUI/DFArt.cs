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
        // UV (DFU's sub-rect overload of GetTextureFromImg ignores the rect's y).
        public static Texture2D Img(string name)
        {
            Texture2D texture;
            if (cache.TryGetValue(name, out texture) && texture != null)
                return texture;
            try
            {
                texture = DaggerfallUI.GetTextureFromImg(name, TextureFormat.ARGB32, true);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Could not load " + name + ": " + e.Message);
                texture = null;
            }
            if (texture != null)
            {
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
            }
            cache[name] = texture;
            return texture;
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

            texture = new Texture2D(width, height, TextureFormat.ARGB32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[width * height];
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
                        pixels[gy * width + x + gx] = c.a > 0 ? new Color32(255, 255, 255, c.a) : new Color32(0, 0, 0, 0);
                    }
                x += glyph.width + spacing;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            cache[key] = texture;
            return texture;
        }
    }
}
