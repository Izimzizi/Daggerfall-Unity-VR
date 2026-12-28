using UnityEngine;

namespace DFUVR
{
    // What the chalk by the potion maker's cauldron is written on, painted at Daggerfall's pixels: its slate
    // (PotionCauldron.Pages.cs), dark stone with the dust of what was wiped off it. The writing itself is a ChalkSheet's.
    static class ChalkArt
    {
        public static readonly Color32 Chalk = new Color32(236, 236, 228, 255), Yellow = new Color32(244, 216, 112, 255), Green = new Color32(150, 226, 138, 255), Dim = new Color32(148, 154, 154, 255);

        // Bare slate all over the canvas
        public static void Face(PixelCanvas c, int seed)
        {
            for (int y = 0; y < c.height; y++)
                for (int x = 0; x < c.width; x++)
                {
                    float grain = Mathf.PerlinNoise(x * 0.35f + seed, y * 0.06f) * 9f + Mathf.PerlinNoise(x * 0.9f, y * 0.9f + seed) * 6f;
                    float dust = Mathf.Max(0f, Mathf.PerlinNoise(x * 0.035f + seed * 3.3f, y * 0.05f + 7f) - 0.45f) * 70f;
                    int v = (int)((grain + dust) / 4f) * 4;
                    c.Set(x, y, new Color32((byte)(38 + v), (byte)(44 + v), (byte)(47 + v), 255));
                }
        }
    }
}
