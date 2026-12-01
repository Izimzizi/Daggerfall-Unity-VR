using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DFUVR
{
    // Hand-editable pixel art for the sprite weapons, in BepInEx/plugins/SpriteWeapons/:
    //   <Weapon>.png  the weapon's art in Daggerfall's undyed colours (transparent background)
    //   <Weapon>.txt  grip=x,y / point=x,y / length=metres (pixel coordinates from the top-left corner)
    //
    // Export writes the game's original art there for touching up by hand (never overwriting a file that
    // exists). When a PNG is there the held weapon is built from it, else from the game's picture as it is
    // (with the gap where the paper doll's hand is). Colours are
    // mapped back onto Daggerfall's palette (exact match, else the nearest colour), then dyed like DFU
    // dyes items, so material and dye variants still work from one edited image.
    //
    // The files are derived from Daggerfall's own art, so they live in the player's game folder and
    // aren't part of the repository or the release package.
    public static class SpriteArt
    {
        public static string Folder { get { return Path.Combine(Paths.PluginPath, "SpriteWeapons"); } }
        // A blade's scabbard: <Weapon>_scabbard.png, the same size as <Weapon>.png and lying over it
        public const string ScabbardSuffix = "_scabbard";

        // Template, archive and record whose art a weapon uses. One-handed weapons use their second image
        // (record + 1, drawn diagonally and not cut off by the paper-doll window), except the katana, whose
        // second image points away from the viewer. The tanto's images show no handle, so it uses the wakizashi's.
        public static bool SourceImage(Weapons weapon, out int archive, out int record)
        {
            return SourceImage((int)weapon, out archive, out record);
        }

        // Weapons and shields are the items with art here
        public static bool IsWeapon(int template) { return Enum.IsDefined(typeof(Weapons), template); }
        public static bool IsShield(int template) { return template >= (int)Armor.Buckler && template <= (int)Armor.Tower_Shield; }

        // The file name of an item's art: the Weapons or Armor name (Longsword, Kite_Shield)
        public static string ArtName(int template)
        {
            return IsWeapon(template) ? ((Weapons)template).ToString() : ((Armor)template).ToString();
        }

        public static bool SourceImage(int template, out int archive, out int record)
        {
            ItemHelper helper = DaggerfallUnity.Instance.ItemHelper;
            if (!IsWeapon(template))
            {
                // Shields: their one paper-doll picture, face on
                var t = helper.GetItemTemplate(template);
                archive = t.playerTextureArchive;
                record = t.playerTextureRecord;
                return archive > 0;
            }
            Weapons weapon = (Weapons)template;
            ItemTemplateRef reference = new ItemTemplateRef(helper, weapon == Weapons.Tanto ? Weapons.Wakazashi : weapon);
            archive = reference.archive;
            record = reference.record;
            if (reference.oneHanded && weapon != Weapons.Katana)
                record += 1;
            return archive > 0;
        }

        struct ItemTemplateRef
        {
            public int archive, record;
            public bool oneHanded;
            public ItemTemplateRef(ItemHelper helper, Weapons weapon)
            {
                var t = helper.GetItemTemplate((int)weapon);   // Weapons values are template indices
                archive = t.playerTextureArchive;
                record = t.playerTextureRecord;
                oneHanded = t.isOneHanded;
            }
        }

        // The game's image for a weapon as palette indices (top-down rows), undyed
        public static DFBitmap LoadGameImage(Weapons weapon) { return LoadGameImage((int)weapon); }

        public static DFBitmap LoadGameImage(int weapon)
        {
            int archive, record;
            if (!SourceImage(weapon, out archive, out record))
                return null;
            ImageData data = ImageReader.GetImageData(TextureFile.IndexToFileName(archive), record, 0, true, false);
            return data.dfBitmap != null && data.dfBitmap.Data != null && data.dfBitmap.Width > 0 ? data.dfBitmap : null;
        }

        static string PngPath(int template, string suffix = "") { return Path.Combine(Folder, ArtName(template) + suffix + ".png"); }
        static string TxtPath(int template) { return Path.Combine(Folder, ArtName(template) + ".txt"); }
        static string PngPath(Weapons weapon) { return PngPath((int)weapon); }
        static string TxtPath(Weapons weapon) { return TxtPath((int)weapon); }

        public static bool HasOverride(int weapon, string suffix = "")
        {
            return File.Exists(PngPath(weapon, suffix));
        }

        // Loads an edited image as palette indices (top-down rows), dyed (not for artifacts). suffix picks
        // another picture of the item (a shield's "_back").
        public static bool TryLoad(int weapon, DyeColors dye, bool artifact, out DFBitmap bitmap, string suffix = "")
        {
            bitmap = null;
            if (!HasOverride(weapon, suffix))
                return false;
            try
            {
                DFBitmap game = LoadGameImage(weapon);
                if (game == null)
                    return false;
                DFPalette palette = game.Palette;

                byte[] bytes = File.ReadAllBytes(PngPath(weapon, suffix));
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes))
                {
                    // Pixel editors' project files (Pixelorama .pxo, Aseprite) saved under the .png name
                    bool archive = bytes.Length > 2 && bytes[0] == 'P' && bytes[1] == 'K';
                    Plugin.LoggerInstance.LogWarning("Couldn't read " + PngPath(weapon, suffix) + (archive
                        ? ": it's an editor's project file, not a PNG. Export it as PNG (Pixelorama: File > Export) and save the project under another name."
                        : ": not a PNG image") + " The game's own picture is used instead.");
                    UnityEngine.Object.Destroy(texture);
                    return false;
                }
                int w = texture.width, h = texture.height;
                Color32[] colours = texture.GetPixels32();   // bottom-up rows
                UnityEngine.Object.Destroy(texture);

                bitmap = new DFBitmap(w, h);
                bitmap.Palette = palette;
                var lookup = new Dictionary<int, byte>();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color32 c = colours[(h - 1 - y) * w + x];
                        bitmap.Data[y * w + x] = c.a < 128 ? (byte)0 : NearestIndex(palette, c, lookup);
                    }
                if (!artifact)
                    bitmap = ImageProcessing.ChangeDye(bitmap, dye, DyeTargets.WeaponsAndArmor);
                return true;
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Couldn't load the edited art for " + weapon + ": " + e.Message);
                bitmap = null;
                return false;
            }
        }

        // The key=value lines of a weapon's .txt. Points are top-down pixel coordinates, returned as pixel centres.
        public class Sidecar
        {
            readonly Dictionary<string, string> values = new Dictionary<string, string>();

            public Sidecar(string path)
            {
                if (path == null || !File.Exists(path))
                    return;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.StartsWith("#") || eq < 0)
                        continue;
                    values[line.Substring(0, eq).Trim().ToLowerInvariant()] = line.Substring(eq + 1).Trim();
                }
            }

            public bool Has(string key) { return values.ContainsKey(key); }

            // NaN when missing or malformed
            public Vector2 Point(string key)
            {
                string value;
                return values.TryGetValue(key, out value) ? ParsePoint(value) : new Vector2(float.NaN, float.NaN);
            }

            public string Text(string key, string fallback)
            {
                string value;
                return values.TryGetValue(key, out value) && value.Length > 0 ? value.ToLowerInvariant() : fallback;
            }

            public float Number(string key, float fallback)
            {
                string value;
                float n;
                return values.TryGetValue(key, out value) && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out n) ? n : fallback;
            }
        }

        public static Sidecar ReadSidecar(int weapon)
        {
            try { return new Sidecar(TxtPath(weapon)); }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogWarning("Couldn't read " + TxtPath(weapon) + ": " + e.Message);
                return new Sidecar(null);
            }
        }

        // Pixel x,y (top-left origin) to the pixel's centre
        static Vector2 ParsePoint(string value)
        {
            string[] parts = value.Split(',');
            float x, y;
            if (parts.Length == 2 &&
                float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
                float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                return new Vector2(x + 0.5f, y + 0.5f);
            return new Vector2(float.NaN, float.NaN);
        }

        // Index 0 is transparent and 255 is the paper doll's mask, so neither is used for a colour
        static byte NearestIndex(DFPalette palette, Color32 c, Dictionary<int, byte> lookup)
        {
            int key = c.r << 16 | c.g << 8 | c.b;
            byte index;
            if (lookup.TryGetValue(key, out index))
                return index;
            int best = int.MaxValue;
            index = 1;
            for (int i = 1; i < 255; i++)
            {
                int dr = palette.GetRed(i) - c.r, dg = palette.GetGreen(i) - c.g, db = palette.GetBlue(i) - c.b;
                int d = dr * dr + dg * dg + db * db;
                if (d < best) { best = d; index = (byte)i; if (d == 0) break; }
            }
            lookup[key] = index;
            return index;
        }

        // Writes every weapon's original art, its .txt, the palette and a short readme. Existing files are kept.
        public static string ExportAll()
        {
            Directory.CreateDirectory(Folder);
            int written = 0, kept = 0;
            DFPalette palette = null;
            foreach (Armor shield in DebugWeapons.Shields)
            {
                if (File.Exists(PngPath((int)shield)))
                {
                    kept++;
                    continue;
                }
                try
                {
                    DFBitmap game = LoadGameImage((int)shield);
                    if (game == null)
                        continue;
                    palette = game.Palette;
                    // Straightened, the way it's shown, with its generated back to touch up as well
                    DFBitmap front = ShieldArt.Straighten(game, ShieldArt.DefaultShape((int)shield), ShieldArt.DefaultTrim((int)shield), ShieldArt.DefaultMirrorAt((int)shield));
                    int top, bottom;
                    ShieldArt.OpaqueRows(front, out top, out bottom);
                    DFBitmap back = ShieldArt.Back(front, SpriteWeapon.ShieldHeight((int)shield) / Mathf.Max(1, bottom - top + 1));
                    WritePng(front, PngPath((int)shield));
                    if (!File.Exists(PngPath((int)shield, "_back")))
                        WritePng(back, PngPath((int)shield, "_back"));
                    if (!File.Exists(TxtPath((int)shield)))
                        File.WriteAllText(TxtPath((int)shield), ShieldText(shield, front.Width, front.Height));
                    written++;
                }
                catch (Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Export of " + shield + " failed: " + e.Message);
                }
            }
            foreach (Weapons weapon in DebugWeapons.All)
            {
                if (File.Exists(PngPath(weapon)))
                {
                    kept++;
                    continue;
                }
                try
                {
                    DFBitmap game = LoadGameImage(weapon);
                    if (game == null)
                        continue;
                    palette = game.Palette;
                    // The original image, as the game has it
                    Texture2D texture = new Texture2D(game.Width, game.Height, TextureFormat.RGBA32, false);
                    texture.SetPixels32(game.GetColor32(0));   // bottom-up rows, index 0 transparent
                    texture.Apply(false);
                    File.WriteAllBytes(PngPath(weapon), texture.EncodeToPNG());
                    UnityEngine.Object.Destroy(texture);

                    // A starting grip and direction, to correct by hand
                    Vector2 grip, tip;
                    float length;
                    SpriteWeapon.Describe(weapon, game.GetColor32(0), game.Width, game.Height, out grip, out tip, out length);
                    if (!File.Exists(TxtPath(weapon)))
                        File.WriteAllText(TxtPath(weapon), DescriptionText(weapon, grip, tip, length));
                    written++;
                }
                catch (Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Export of " + weapon + " failed: " + e.Message);
                }
            }
            // Scabbards, generated over the weapon's picture as it is now (edited or the game's), undyed
            int scabbards = 0;
            foreach (Weapons weapon in DebugWeapons.All)
            {
                if (!SpriteWeapon.IsBlade(weapon) || File.Exists(PngPath((int)weapon, ScabbardSuffix)))
                    continue;
                try
                {
                    DFBitmap picture;
                    if (!TryLoad((int)weapon, DyeColors.Iron, true, out picture))
                        picture = LoadGameImage(weapon);
                    if (picture == null)
                        continue;
                    Color32[] art = SpriteWeapon.ExportScabbard(weapon, picture.GetColor32(0), picture.Width, picture.Height);
                    if (art == null)
                        continue;
                    Texture2D texture = new Texture2D(picture.Width, picture.Height, TextureFormat.RGBA32, false);
                    texture.SetPixels32(art);   // bottom-up rows
                    texture.Apply(false);
                    File.WriteAllBytes(PngPath((int)weapon, ScabbardSuffix), texture.EncodeToPNG());
                    UnityEngine.Object.Destroy(texture);
                    scabbards++;
                }
                catch (Exception e)
                {
                    Plugin.LoggerInstance.LogWarning("Export of the " + weapon + " scabbard failed: " + e.Message);
                }
            }
            if (palette != null)
                WritePalette(palette);
            WriteReadme();
            string message = "Exported " + written + " weapons and " + scabbards + " scabbards to " + Folder + (kept > 0 ? " (" + kept + " existing kept)" : "");
            Plugin.LoggerInstance.LogInfo(message);
            return message;
        }

        // The chain and head of the game's flail picture (TEXTURE.234 record 8, 107x91)
        public const string FlailText =
            "# chain: the pixel where the chain hangs from the handle. head: the top of the head (where the chain\r\n" +
            "# meets it). Everything past the head point swings as the head; the pixels between swing as the chain.\r\n" +
            "# links: how many pieces the chain bends in (optional, default about one per 14 pixels).\r\n" +
            "chain=11,19\r\n" +
            "head=11,73\r\n" +
            "links=4\r\n";

        // The limb tips of the game's bow pictures. The lower tips are cut off by the paper doll, so they lie
        // outside the picture: past its right edge, where the string would end.
        public static string BowText(string top, string bottom)
        {
            return "# top / bottom: the limb tips the string is tied to (may lie outside the picture). The string's\r\n" +
                "# pixels between them are drawn live, and the limbs on either side of the grip bend when it's drawn.\r\n" +
                "# draw: how far the string pulls back, in metres (optional).\r\n" +
                "top=" + top + "\r\n" +
                "bottom=" + bottom + "\r\n";
        }

        static void WritePng(DFBitmap bitmap, string path)
        {
            Texture2D texture = new Texture2D(bitmap.Width, bitmap.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(bitmap.GetColor32(0));
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
        }

        static string ShieldText(Armor shield, int w, int h)
        {
            return "# " + shield + ". Pixel coordinates: x to the right, y down from the top-left corner of the PNG.\r\n" +
                "# The PNG is the face, already straightened; " + shield + "_back.png is the side facing you (same size).\r\n" +
                "# Delete the _back.png to get the generated wooden back again.\r\n" +
                "# grip: the pixel the hand holds (optional, default the middle of the shield). Picture's right = towards the elbow.\r\n" +
                "# height: real height in metres, top to bottom of the picture's shield.\r\n" +
                "# shape: buckler, round, kite or tower remaps the picture into that outline; none uses it as drawn.\r\n" +
                "# curve: how far the shield wraps around your arm, in degrees across its width (0 = flat).\r\n" +
                "# mirror: left or right copies that half over the other, for a symmetric face; none keeps both.\r\n" +
                "grip=" + (w / 2) + "," + (h / 2) + "\r\n" +
                string.Format(CultureInfo.InvariantCulture, "height={0:0.00}\r\n", SpriteWeapon.ShieldHeight((int)shield)) +
                "shape=none\r\n" +
                string.Format(CultureInfo.InvariantCulture, "curve={0:0}\r\n", ShieldArt.DefaultCurve((int)shield)) +
                "mirror=none\r\n";
        }

        static string DescriptionText(Weapons weapon, Vector2 grip, Vector2 tip, float length)
        {
            bool isBow = weapon == Weapons.Short_Bow || weapon == Weapons.Long_Bow;
            var sb = new StringBuilder();
            sb.AppendLine("# " + weapon + ". Pixel coordinates: x to the right, y down from the top-left corner of the PNG.");
            sb.AppendLine("# grip: the pixel the hand holds.");
            sb.AppendLine(isBow
                ? "# point: any pixel from the grip towards the upper limb (sets which way the bow stands)."
                : "# point: any pixel from the grip towards the tip or head (sets which way the weapon points).");
            sb.AppendLine("# length: real length in metres, measured along the grip-to-point line across the whole weapon.");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "grip={0},{1}", Mathf.FloorToInt(grip.x), Mathf.FloorToInt(grip.y)));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "point={0},{1}", Mathf.FloorToInt(tip.x), Mathf.FloorToInt(tip.y)));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "length={0:0.00}", length));
            if (weapon == Weapons.Flail)
                sb.Append(FlailText);
            if (weapon == Weapons.Short_Bow)
                sb.Append(BowText("0,0", "89,32"));
            if (weapon == Weapons.Long_Bow)
                sb.Append(BowText("2,0", "145,70"));
            return sb.ToString();
        }

        // GIMP/Aseprite/Krita palette, plus a 16x16 swatch image of the same colours
        static void WritePalette(DFPalette palette)
        {
            var sb = new StringBuilder();
            sb.AppendLine("GIMP Palette");
            sb.AppendLine("Name: Daggerfall ART_PAL");
            sb.AppendLine("Columns: 16");
            sb.AppendLine("#");
            Texture2D swatch = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int i = 0; i < 256; i++)
            {
                byte r = palette.GetRed(i), g = palette.GetGreen(i), b = palette.GetBlue(i);
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,3} {1,3} {2,3}\tIndex {3}", r, g, b, i));
                // Row 0 of the image is the top
                swatch.SetPixel(i % 16, 15 - i / 16, new Color32(r, g, b, (byte)(i == 0 ? 0 : 255)));
            }
            swatch.Apply(false);
            File.WriteAllText(Path.Combine(Folder, "palette.gpl"), sb.ToString());
            File.WriteAllBytes(Path.Combine(Folder, "palette.png"), swatch.EncodeToPNG());
            UnityEngine.Object.Destroy(swatch);
        }

        static void WriteReadme()
        {
            string path = Path.Combine(Folder, "README.txt");
            if (File.Exists(path))
                return;
            File.WriteAllText(path,
                "DFUVR pixel-art weapons\r\n" +
                "=======================\r\n\r\n" +
                "These are Daggerfall's own weapon pictures from the paper doll, untouched: the pixels under the\r\n" +
                "character's hand are missing and some ends are cut off by the paper-doll window. Fix them here.\r\n\r\n" +
                "The held weapon is built from <Weapon>.png here; without one it uses the game's picture as it is.\r\n\r\n" +
                "- Paint with Daggerfall's colours (palette.gpl / palette.png). Other colours are snapped to the\r\n" +
                "  nearest palette colour. The art is undyed: materials (iron, daedric...) recolour it in game.\r\n" +
                "- Transparent pixels are empty. Every opaque pixel becomes a small block.\r\n" +
                "- <Weapon>.txt says where the hand holds it (grip), which way it points (point) and how long it\r\n" +
                "  is in metres (length). Coordinates are pixels from the top-left corner. If you grow the canvas\r\n" +
                "  to the left or top (for example to finish a bow limb), move these coordinates by the same amount.\r\n" +
                "- <Weapon>_scabbard.png is the blade's scabbard. Keep it the same size as <Weapon>.png: it lies\r\n" +
                "  over the weapon's picture (paint it over the blade, a pixel wider all round, so the blade stays\r\n" +
                "  inside). Metal colours there are dyed with the weapon's material. Delete it to get the generated\r\n" +
                "  one again (export once more to have it to edit).\r\n" +
                "- After editing, press \"Reload Pixel Art\" on the Debug: Weapons page.\r\n" +
                "- \"Export Pixel Art\" never overwrites files that are here. Delete a file to export it again.\r\n");
        }
    }
}
