using System.Collections.Generic;
using UnityEngine;

namespace DFUVR
{
    // What the finished potion is called, glowing in the vapour over its bottle in Daggerfall's font, in a bow. It's written
    // there as the bottle has come up, stays as long as that's there, and is gone as soon as it's taken. How it comes and goes is
    // one of a few ways, and how fast can be set (both temporary Debug switches), all of them in the writing's own pixels.
    partial class PotionCauldron
    {
        // ---- How it comes and goes ----

        // Fuse: a spark runs along it, lighting it, and later burns it away. Shimmer: its pixels twinkle in and out in no order.
        // Flash: it's there at once, white hot, and cools. Burst: it flies out of the bottle's neck in sparks, and bursts.
        // Letters: they come up out of the brew one after the other, and drift off so
        const int Fuse = 0, Shimmer = 1, Flash = 2, Burst = 3, Letters = 4;
        // How far past the name's end the fuse's spark would be when that has come, cooled too, and gone (of its length)
        const float Lights = 1.35f, Burns = 1.15f;
        static readonly string[] nameEffects = { "Fuse", "Shimmer", "Flash", "Burst", "Letters" };
        // How long after the mixing each starts, as the bottle is nearly up or (the letters) with it, and how long it takes to
        // come and to go at its own speed (seconds)
        static readonly float[] nameWaits = { 0.95f, 0.95f, 0.95f, 0.95f, 0.6f }, nameComes = { 0.34f, 0.3f, 0.32f, 0.26f, 0.9f }, nameGoes = { 0.22f, 0.22f, 0.12f, 0.2f, 0.35f };
        static int nameEffect = Fuse;
        internal static string NameEffectName { get { return nameEffects[nameEffect]; } }

        internal static void StepNameEffect(int step)
        {
            nameEffect = VRSettingsWindow.Cycle(nameEffect, step, nameEffects.Length);
            TryName();
        }

        // How many times as fast
        static float nameSpeed = 1f;
        internal static string NameSpeedName { get { return nameSpeed.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x"; } }

        internal static void StepNameSpeed(int step)
        {
            nameSpeed = Mathf.Clamp(Mathf.Round(nameSpeed * 10f) + step, 1f, 40f) / 10f;
            TryName();
        }

        // To see it: again over the bottle, or without one for a moment
        static void TryName()
        {
            if (instance == null || instance.grown < 1f || instance.bottle == Bottle.Held || instance.bottle == Bottle.Taken) return;
            instance.ShowName(instance.BottleUp ? instance.named : instance.Chosen != null ? instance.Chosen.DisplayName : "Invisibility");
            instance.nameTried = true;
        }

        bool BottleUp { get { return bottle == Bottle.Rising || bottle == Bottle.There; } }

        // The middle of the bow over the rim, one of the writing's pixels and how deep they are, how wide a name can be, and how
        // much its ends hang (a metre's square)
        const float NameHigh = 0.196f, NamePixel = 0.0023f, NameDeep = 0.0014f, NameWide = 0.215f, NameBend = 1.7f;
        // How long it stays when it's only tried, without a bottle (seconds)
        const float NameStays = 1.8f;
        static readonly Color NameInk = new Color32(255, 246, 190, 255), NameHot = new Color(1.6f, 1.5f, 1.25f);

        Transform vapour, spark;
        Material nameMaterial, vapourMaterial, sparkLight;
        readonly Transform[] vapours = new Transform[3];
        Mesh nameMesh;
        // Its pixels' middles (the bow not yet bent), and the mesh's corners and colours, 24 for each
        readonly List<Vector2> namePixels = new List<Vector2>();
        // Which of its letters each is of; and those: their middles' x there, and where in the brew they come from (the pot's space)
        readonly List<int> nameLetterOf = new List<int>();
        readonly List<float> nameLetters = new List<float>();
        Matrix4x4[] nameLetterAt;
        string named = "";
        Vector3[] nameCorners;
        Color[] nameColours;
        float nameSince, nameLeaves, nameSize = 1f, nameHalf;
        bool nameTried;

        static readonly Vector3[] NameFaces = { Vector3.back, Vector3.left, Vector3.right, Vector3.up, Vector3.down };

        void MakeName()
        {
            vapour = Child("Name", pot);
            nameMaterial = Keep(new Material(floatingLetters) { name = "DFUVR Cauldron Name" });
            vapourMaterial = Light("Vapour", 2997, 0.1f);
            sparkLight = Light("Name's Spark", 2998, 0f);
            for (int i = 0; i < vapours.Length; i++) vapours[i] = AutomapHologram.MeshChild("Vapour", vapour, haloMesh, vapourMaterial).transform;
            spark = AutomapHologram.MeshChild("Spark", vapour, haloMesh, sparkLight).transform;
            nameMesh = Keep(new Mesh { name = "DFUVR Cauldron Name" });
            nameMesh.MarkDynamic();
            AutomapHologram.MeshChild("Writing", vapour, nameMesh, nameMaterial);
            vapour.gameObject.SetActive(false);
        }

        void ShowName(string name)
        {
            List<Vector2Int> ink = PixelCanvas.Letters(0, 0, name);
            int all = PixelCanvas.Width(name), count = ink.Count;
            nameSize = Mathf.Min(1f, NameWide / Mathf.Max(NamePixel, all * NamePixel));
            nameHalf = all * NamePixel * nameSize / 2f;
            namePixels.Clear();
            foreach (Vector2Int p in ink) namePixels.Add(new Vector2((p.x + 0.5f - all / 2f) * NamePixel * nameSize, (4f - p.y) * NamePixel * nameSize));
            nameLetters.Clear();
            nameLetterOf.Clear();
            for (int i = 0; i < count; i++) nameLetterOf.Add(0);
            int x = 0;
            foreach (char c in name)
            {
                int wide = PixelCanvas.Width(c.ToString());
                bool any = false;
                for (int i = 0; i < count; i++)
                    if (ink[i].x >= x && ink[i].x < x + wide)
                    {
                        nameLetterOf[i] = nameLetters.Count;
                        any = true;
                    }
                if (any) nameLetters.Add((x + wide / 2f - all / 2f) * NamePixel * nameSize);
                x += wide + 1;
            }
            nameLetterAt = new Matrix4x4[nameLetters.Count];
            named = name;
            int each = NameFaces.Length * 4;
            nameCorners = new Vector3[count * each];
            nameColours = new Color[count * each];
            var normals = new Vector3[count * each];
            var triangles = new int[count * NameFaces.Length * 6];
            int[] quad = { 0, 1, 2, 0, 2, 3 };
            for (int i = 0; i < count * NameFaces.Length; i++)
            {
                for (int k = 0; k < 4; k++) normals[i * 4 + k] = NameFaces[i % NameFaces.Length];
                for (int k = 0; k < 6; k++) triangles[i * 6 + k] = i * 4 + quad[k];
            }
            nameMesh.Clear();
            nameMesh.vertices = nameCorners;
            nameMesh.normals = normals;
            nameMesh.uv = new Vector2[count * each];
            nameMesh.colors = nameColours;
            nameMesh.triangles = triangles;
            nameSince = 0f;
            nameLeaves = -1f;
            nameTried = false;
        }

        void ForgetName()
        {
            namePixels.Clear();
            vapour.gameObject.SetActive(false);
        }

        void UpdateName(float dt)
        {
            if (namePixels.Count == 0) return;
            nameSince += dt;
            float waits = nameTried ? 0.1f : nameWaits[nameEffect], time = nameComes[nameEffect] / nameSpeed, comes = Mathf.Clamp01((nameSince - waits) / time);
            // Till the bottle's taken
            bool stays = BottleUp || nameTried && nameSince < waits + time + NameStays;
            if (!stays && nameLeaves < 0f) nameLeaves = 0f;
            else if (nameLeaves >= 0f) nameLeaves += dt;
            float goes = nameLeaves < 0f ? 0f : nameLeaves * nameSpeed / nameGoes[nameEffect];
            if (goes >= 1f) { ForgetName(); return; }
            bool on = comes > 0f;
            if (vapour.gameObject.activeSelf != on) vapour.gameObject.SetActive(on);
            if (!on) return;
            vapour.localPosition = Vector3.up * (NameHigh + Mathf.Sin(clock * 1.5f) * 0.0016f);
            vapour.rotation = Quaternion.LookRotation(vapour.position - Var.VRCamera.transform.position, transform.up);
            DrawName(comes, goes);

            // Its glow, as wide as it is (deeper than the letters, so they stand out from it)
            float flares = nameEffect == Flash ? 1f - Ease(comes) : nameEffect == Burst ? (1f - comes) * 0.6f : 0f;
            SetLight(vapourMaterial, Color.Lerp(Color.Lerp(Amber, Golden, 0.25f), Color.white, flares * 0.3f), (0.34f + 0.05f * Mathf.Sin(clock * 2.3f) + 0.22f * flares) * (nameEffect == Flash ? 1f : Ease(comes)) * (1f - goes));
            for (int i = 0; i < vapours.Length; i++)
            {
                float x = (i - 1) * nameHalf * 0.75f;
                vapours[i].localPosition = new Vector3(x, -x * x * NameBend, 0.018f);
                vapours[i].localScale = Vector3.one * (0.055f + nameHalf * 0.35f) * (1f + 0.5f * flares);
            }
            // The fuse's spark
            float runs = goes > 0f ? goes * Burns : comes * Lights, at = Mathf.Lerp(-nameHalf, nameHalf, runs);
            bool lit = nameEffect == Fuse && runs > 0f && runs < 1f;
            if (spark.gameObject.activeSelf != lit) spark.gameObject.SetActive(lit);
            if (!lit) return;
            SetLight(sparkLight, new Color(1f, 0.8f, 0.42f), 0.6f);
            spark.localPosition = new Vector3(at, -at * at * NameBend + Mathf.Sin(runs * 40f) * 0.003f, -0.006f);
            spark.localScale = Vector3.one * (0.013f + 0.003f * Mathf.Sin(clock * 90f));
        }

        void DrawName(float comes, float goes)
        {
            // (while it stays it only shimmers with its light)
            nameMaterial.color = Color.white * (1.22f + 0.1f * Mathf.Sin(clock * 2.3f));
            if (nameEffect == Letters) PlaceLetters(comes, goes);
            Vector3 neck = vapour.InverseTransformPoint(pot.TransformPoint(BottleAt + Vector3.up * BottleHigh * 0.5f));
            int each = NameFaces.Length * 4;
            for (int i = 0; i < namePixels.Count; i++)
            {
                Vector2 p = namePixels[i];
                float along = nameHalf > 0f ? (p.x / nameHalf + 1f) / 2f : 0f, own = Own(i, 5f), size = 1f, hot = 0f;
                Vector3 off = Vector3.zero;
                switch (nameEffect)
                {
                    case Fuse:
                    {
                        float lit = comes * Lights - along, burnt = goes * Burns - along;
                        size = Mathf.Clamp01(lit / 0.06f) * (1f - Mathf.Clamp01(burnt / 0.06f));
                        hot = Mathf.Max(1f - Mathf.Clamp01(lit / 0.35f), goes > 0f ? Mathf.Clamp01(1f + burnt / 0.15f) : 0f);
                        break;
                    }
                    case Shimmer:
                    {
                        float there = (comes * 1.4f - own) / 0.4f, gone = (goes * 1.3f - Own(i, 6f)) / 0.3f;
                        size = Mathf.Clamp01(there) * (1f - Mathf.Clamp01(gone));
                        hot = Mathf.Max(1f - Mathf.Clamp01(there / 1.6f), Mathf.Clamp01(gone * 2f));
                        break;
                    }
                    case Letters:
                        hot = (1f - Risen(nameLetterOf[i], comes)) * 0.5f;
                        break;
                    case Flash:
                        size = 1f - goes;
                        hot = Mathf.Max(1f - comes, goes);
                        break;
                    default:
                    {
                        float e = 1f - (1f - comes) * (1f - comes) * (1f - comes), a = Own(i, 8f) * Mathf.PI * 2f;
                        Vector3 home = new Vector3(p.x, p.y - p.x * p.x * NameBend, 0f), out_ = new Vector3(Mathf.Cos(a), Mathf.Sin(a), -0.4f * own) * (0.02f + 0.035f * own);
                        off = (neck - home) * (1f - e) + out_ * (Mathf.Sin(e * Mathf.PI) * 0.6f + (1f - (1f - goes) * (1f - goes)) * 1.2f);
                        size = Mathf.Lerp(0.55f, 1f, e) * (1f - goes);
                        hot = Mathf.Max(1f - e, goes * 0.7f);
                        break;
                    }
                }
                Color front = Color.LerpUnclamped(NameInk, NameHot, hot), side = front * 0.55f;
                front.a = Mathf.Lerp(0.35f, 1f, hot);
                side.a = Mathf.Lerp(0.1f, 0.8f, hot);
                float half = NamePixel * nameSize / 2f * size;
                for (int f = 0; f < NameFaces.Length; f++)
                {
                    Vector3 n = NameFaces[f], u = new Vector3(n.y, n.z, n.x), v = Vector3.Cross(n, u);
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 c = n + u * (k == 1 || k == 2 ? 1f : -1f) + v * (k >= 2 ? 1f : -1f);
                        float x = p.x + c.x * half, y = p.y + c.y * half;
                        // (bent as a whole, so its pixels stay side by side)
                        var corner = new Vector3(x, y - x * x * NameBend, c.z * NameDeep / 2f * size);
                        nameCorners[i * each + f * 4 + k] = nameEffect == Letters ? nameLetterAt[nameLetterOf[i]].MultiplyPoint3x4(corner) : corner + off;
                        nameColours[i * each + f * 4 + k] = f == 0 ? front : side;
                    }
                }
            }
            nameMesh.vertices = nameCorners;
            nameMesh.colors = nameColours;
            nameMesh.RecalculateBounds();
        }

        // How far up a letter is: each sets off a little after the one before
        float Risen(int i, float comes) { return Mathf.Clamp01((comes - 0.5f * i / Mathf.Max(1, nameLetters.Count - 1)) / 0.5f); }

        // Where each letter is from its place in the bow, on its way up out of the brew or off
        void PlaceLetters(float comes, float goes)
        {
            for (int i = 0; i < nameLetters.Count; i++)
            {
                float middle = nameLetters[i], own = Own(i, 7f), a = Own(i, 5f) * Mathf.PI * 2f, r = Own(i, 6f) * CauldronModel.Rim * 0.5f;
                float up = Risen(i, comes), e = Ease(up), gone = Ease((goes - 0.45f * i / Mathf.Max(1, nameLetters.Count - 1)) / 0.55f), size = Mathf.Clamp01(up * 1.6f) * (1f - gone);
                var home = new Vector3(middle, -middle * middle * NameBend, 0f);
                Vector3 from = vapour.InverseTransformPoint(pot.TransformPoint(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r)));
                // (it sways on its way, as vapour does)
                Vector3 at = Vector3.Lerp(from, home + new Vector3((own - 0.5f) * 0.05f, 0.05f, 0f) * gone, e) + Vector3.right * Mathf.Sin(up * 7f + own * 6.3f) * 0.016f * Mathf.Sin(up * Mathf.PI);
                nameLetterAt[i] = Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, ((1f - e) * 80f + gone * 40f) * (own - 0.5f)), Vector3.one * size) * Matrix4x4.Translate(-home);
            }
        }
    }
}
