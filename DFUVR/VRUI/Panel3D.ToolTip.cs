using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // DFU's tooltips under 3D menus. Drawn into the UI texture, they'd lie on whatever is under them, bent over
    // raised keys and platforms, so while the window is shown in 3D ToolTip3D draws them into a texture of their
    // own, shown flat on a quad ToolTipLift in front of the panel's face, above every raised part
    public partial class Panel3D
    {
        // Whether a window is shown in 3D this frame
        internal static bool Shown;
        // How far in front of the panel's face tooltips are (metres; above the plate, keys and platforms)
        const float ToolTipLift = 0.02f;
        // Queue: with the glass, after the panel and keys
        const int ToolTipQueue = 3002;
        GameObject toolTipQuad;
        Mesh toolTipMesh;
        Material toolTipMaterial;

        void UpdateToolTip()
        {
            Texture texture = ToolTip3D.Texture;
            bool show = texture != null && ToolTip3D.Rects.Count > 0;
            if (show && toolTipMaterial == null)
                toolTipMaterial = VRShaders.MenuMaterial("DFUVR Tooltips", ToolTipQueue);
            if (!show || toolTipMaterial == null)
            {
                if (toolTipQuad != null && toolTipQuad.activeSelf) toolTipQuad.SetActive(false);
                return;
            }
            toolTipMaterial.mainTexture = texture;
            if (toolTipQuad == null) toolTipQuad = NewMeshObject("Tooltips", toolTipMaterial, out toolTipMesh);
            if (!toolTipQuad.activeSelf) toolTipQuad.SetActive(true);
            float z = FaceZ() - ToolTipLift;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (Rect r in ToolTip3D.Rects)
            {
                Vector3 a, b;
                Vector2 ua, ub;
                // Off the shown part of the panel too: a tooltip can reach past the window
                ToRoot(r.xMin, r.yMin, out a, out ua);
                ToRoot(r.xMax, r.yMax, out b, out ub);
                int v = vertices.Count;
                vertices.Add(new Vector3(a.x, a.y, z)); vertices.Add(new Vector3(b.x, a.y, z));
                vertices.Add(new Vector3(b.x, b.y, z)); vertices.Add(new Vector3(a.x, b.y, z));
                uvs.Add(ua); uvs.Add(new Vector2(ub.x, ua.y)); uvs.Add(ub); uvs.Add(new Vector2(ua.x, ub.y));
                bool facing = (b.x - a.x) * (b.y - a.y) > 0f;
                triangles.AddRange(facing ? new[] { v, v + 2, v + 1, v, v + 3, v + 2 } : new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }
            SetMesh(toolTipMesh, vertices, uvs, triangles);
        }
    }

    // Holds DFU's tooltip drawing back while a window is shown in 3D, and draws them after DaggerfallUI.OnGUI
    // into a texture of their own (the UI texture's size, so layout pixels map the same), for Panel3D's quad
    [HarmonyPatch(typeof(ToolTip), nameof(ToolTip.Draw), new System.Type[0])]
    static class ToolTip3D
    {
        static bool drawing;
        internal static bool repaintSeen;
        static RenderTexture texture;
        static readonly List<ToolTip> pending = new List<ToolTip>();
        // The tooltips drawn in the last repaint (layout pixels)
        internal static readonly List<Rect> Rects = new List<Rect>();
        static readonly AccessTools.FieldRef<ToolTip, bool> drawToolTip = AccessTools.FieldRefAccess<ToolTip, bool>("drawToolTip");

        internal static Texture Texture { get { return texture; } }

        static bool Prefix(ToolTip __instance)
        {
            if (drawing || !Panel3D.Shown) return true;
            if (!pending.Contains(__instance)) pending.Add(__instance);
            return false;
        }

        // Called after DaggerfallUI.OnGUI; only in the repaint pass (DFU clears its render target there)
        internal static void DrawHeld(DaggerfallUI ui)
        {
            if (!repaintSeen) return;
            repaintSeen = false;
            Rects.Clear();
            RenderTexture main = ui.CustomRenderTarget != null ? ui.CustomRenderTarget.TargetTexture : null;
            if (pending.Count == 0 || main == null || !Panel3D.Shown)
            {
                pending.Clear();
                return;
            }
            if (texture == null || texture.width != main.width || texture.height != main.height)
            {
                if (texture != null) texture.Release();
                texture = new RenderTexture(main.width, main.height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "DFUVR Tooltips", filterMode = main.filterMode,
                };
                texture.Create();
            }
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(true, true, Color.clear);
            drawing = true;
            try
            {
                foreach (ToolTip tip in pending)
                {
                    if (tip == null || !tip.Enabled || !drawToolTip(tip)) continue;
                    Rects.Add(tip.Rectangle);
                    tip.Draw();
                }
            }
            finally
            {
                drawing = false;
                RenderTexture.active = previous;
                pending.Clear();
            }
        }
    }

    [HarmonyPatch(typeof(UserInterfaceRenderTarget), nameof(UserInterfaceRenderTarget.Clear), new System.Type[0])]
    static class ToolTip3DRepaintPatch
    {
        static void Postfix() { ToolTip3D.repaintSeen = true; }
    }

    [HarmonyPatch(typeof(DaggerfallUI), "OnGUI")]
    static class ToolTip3DDrawPatch
    {
        static void Postfix(DaggerfallUI __instance) { ToolTip3D.DrawHeld(__instance); }
    }
}
