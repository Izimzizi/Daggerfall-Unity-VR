using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using HarmonyLib;
using UnityEngine;

namespace DFUVR
{
    // Wrist HUD, shown in and out of menus: health/fatigue/magicka bars on the left forearm. The compass appears at the top of the
    // view while the player does the lookout gesture (a hand held flat in front of the forehead).
    // Each is a quad showing a cut-out of DFU's UI render texture, where DFU draws its HUD while no
    // window is open.
    // The cut-outs come from DFU's own HUD layout every frame, so they follow the UI resolution and
    // the large HUD setting. Hidden while a window is open (the texture shows the window then).
    public class WristHUD : MonoBehaviour
    {
        // Largest size of each display (meters); the shown area's aspect decides the rest
        static readonly Vector2 HealthBox = new Vector2(0.1f, 0.06f);
        static readonly Vector2 CompassBox = new Vector2(0.32f, 0.09f);
        // Where the lookout compass sits, in the head's space: in the upper part of the view
        static readonly Vector3 LookoutCompassPosition = new Vector3(0f, 0.17f, 0.7f);

        // Lookout gesture: a controller in this box in the head's space (meters; x right, y up, z forward)
        // for LookoutHold seconds. The exit box is larger, so it doesn't flicker at the edges.
        static readonly Bounds LookoutEnter = new Bounds(new Vector3(0f, 0.12f, 0.11f), new Vector3(0.36f, 0.20f, 0.26f));
        static readonly Bounds LookoutExit = new Bounds(new Vector3(0f, 0.12f, 0.12f), new Vector3(0.44f, 0.30f, 0.36f));
        const float LookoutHold = 0.25f;
        const float FadeSpeed = 8f;

        float lookoutTimer;
        bool lookout;
        float compassAlpha;

        static readonly AccessTools.FieldRef<HUDLarge, Panel> largeCompassRef = AccessTools.FieldRefAccess<HUDLarge, Panel>("compassPanel");
        static readonly AccessTools.FieldRef<HUDLarge, HUDVitals> largeVitalsRef = AccessTools.FieldRefAccess<HUDLarge, HUDVitals>("vitals");

        Display health, compass;
        UserInterfaceRenderTarget renderTarget;

        class Display
        {
            public GameObject quad;
            public Mesh mesh;
            public Material material;
            public Vector2 box;
            Rect shownArea;

            public Display(string name, Transform hand, Vector3 localPosition, Quaternion localRotation, Vector2 box, bool overlay = false)
            {
                this.box = box;
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                UICamera.AddUI(quad);
                Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(hand, false);
                quad.transform.localPosition = localPosition;
                quad.transform.localRotation = localRotation;
                MeshFilter filter = quad.GetComponent<MeshFilter>();
                mesh = filter.mesh;
                Shader shader = Shader.Find("UI/Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                material = new Material(shader) { name = name, color = Color.white };
                if (overlay)
                {
                    // Drawn over everything, so the raised hand or controller can't hide it
                    material.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                    material.renderQueue = 4000;
                }
                MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                quad.SetActive(false);
            }

            // area: the part of the UI texture to show, in UV space (0..1, v up)
            public void Show(Texture texture, Rect area, float alpha = 1f)
            {
                if (alpha <= 0.001f)
                {
                    Hide();
                    return;
                }
                if (!Mathf.Approximately(material.color.a, alpha))
                    material.color = new Color(1f, 1f, 1f, alpha);
                if (texture == null || area.width <= 0f || area.height <= 0f)
                {
                    Hide();
                    return;
                }
                if (material.mainTexture != texture) material.mainTexture = texture;
                if (area != shownArea)
                {
                    shownArea = area;
                    // Unity's quad: vertices at +-0.5, UVs follow the vertex positions
                    Vector3[] vertices = mesh.vertices;
                    Vector2[] uvs = new Vector2[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                        uvs[i] = new Vector2(area.x + (vertices[i].x + 0.5f) * area.width, area.y + (vertices[i].y + 0.5f) * area.height);
                    mesh.uv = uvs;

                    // Fit the area's aspect (in layout pixels) inside the box
                    float aspect = area.width * Screen.width / Mathf.Max(area.height * Screen.height, 1e-4f);
                    float width = box.x, height = box.x / aspect;
                    if (height > box.y) { height = box.y; width = box.y * aspect; }
                    quad.transform.localScale = new Vector3(width, height, 1f);
                }
                if (!quad.activeSelf) quad.SetActive(true);
            }

            public void Hide()
            {
                if (quad.activeSelf) quad.SetActive(false);
            }
        }

        Transform head, leftHand, rightHand;

        public static void Spawn(Transform leftHand, Transform rightHand, Transform head)
        {
            GameObject go = new GameObject("WristHUD");
            go.transform.SetParent(leftHand.parent, false);
            WristHUD hud = go.AddComponent<WristHUD>();
            hud.head = head;
            hud.leftHand = leftHand;
            hud.rightHand = rightHand;
            // Same spot as the old camera-filmed HUD: along the inside of the left forearm
            hud.health = new Display("HealthObject", leftHand, new Vector3(0.0183f, 0, -0.1673f), Quaternion.Euler(0, -90, 0), HealthBox);
            // Head-locked while shown; facing the eyes
            hud.compass = new Display("LookoutCompass", head, LookoutCompassPosition, Quaternion.LookRotation(LookoutCompassPosition), CompassBox, true);
        }

        // True while either controller is held in front of the forehead (after a short hold)
        bool UpdateLookout()
        {
            bool inside = false;
            foreach (Transform hand in new[] { leftHand, rightHand })
            {
                if (hand == null || head == null) continue;
                Vector3 local = head.InverseTransformPoint(hand.position);
                if ((lookout ? LookoutExit : LookoutEnter).Contains(local)) inside = true;
            }
            if (!inside)
            {
                lookoutTimer = 0f;
                lookout = false;
            }
            else if (!lookout)
            {
                lookoutTimer += Time.unscaledDeltaTime;
                if (lookoutTimer >= LookoutHold)
                {
                    lookout = true;
                    VRControls.Haptic(VRControls.OffHand, 0.02f, 0.3f);
                    VRControls.Haptic(VRControls.Dominant, 0.02f, 0.3f);
                }
            }
            return lookout;
        }

        void LateUpdate()
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            // While a window is open the HUD isn't in the UI texture (see HideHUDUnderWindowsPatch); it is
            // drawn into a texture of its own for the wrist
            Texture texture = VRUIInput.IsUIOpen() ? HideHUDUnderWindowsPatch.WristTexture : UITexture();
            DaggerfallHUD hud = ui != null ? ui.DaggerfallHUD : null;
            bool hudShowing = hud != null && texture != null && Var.isCalibrated;
            bool lookingOut = UpdateLookout();
            compassAlpha = Mathf.MoveTowards(compassAlpha, hudShowing && lookingOut ? 1f : 0f, FadeSpeed * Time.unscaledDeltaTime);
            if (!hudShowing)
            {
                health.Hide();
                compass.Hide();
                compassAlpha = 0f;
                return;
            }

            // DFU turns the compass with its own camera, which only follows stick turning; the player's
            // view is the VR camera
            if (Var.VRCamera != null)
            {
                if (hud.HUDCompass != null && hud.HUDCompass.CompassCamera != Var.VRCamera)
                    hud.HUDCompass.CompassCamera = Var.VRCamera;
                if (hud.LargeHUD != null && hud.LargeHUD.CompassCamera != Var.VRCamera)
                    hud.LargeHUD.CompassCamera = Var.VRCamera;
            }

            BaseScreenComponent vitals, compassArea;
            if (DaggerfallUnity.Settings.LargeHUD && hud.LargeHUD != null && hud.LargeHUD.Enabled)
            {
                vitals = largeVitalsRef(hud.LargeHUD);
                compassArea = largeCompassRef(hud.LargeHUD);
            }
            else
            {
                vitals = hud.HUDVitals;
                compassArea = hud.HUDCompass;
            }
            health.Show(texture, AreaOf(vitals));
            compass.Show(texture, AreaOf(compassArea), compassAlpha);
        }

        Texture UITexture()
        {
            if (renderTarget == null)
            {
                GameObject vrui = GameObject.Find("VRUI");
                if (vrui != null) renderTarget = vrui.GetComponent<UserInterfaceRenderTarget>();
            }
            return renderTarget != null ? renderTarget.TargetTexture : null;
        }

        // A component's screen area in UV space. For a panel with children, the union of its visible
        // children: HUDVitals' own rectangle doesn't match where its bars are drawn.
        static Rect AreaOf(BaseScreenComponent component)
        {
            if (component == null || !component.Enabled || Screen.width <= 0 || Screen.height <= 0)
                return Rect.zero;
            Rect r = component.Rectangle;
            Panel panel = component as Panel;
            if (panel != null && panel.Components.Count > 0)
            {
                bool any = false;
                foreach (BaseScreenComponent child in panel.Components)
                {
                    if (!child.Enabled) continue;
                    Rect c = child.Rectangle;
                    if (c.width < 1f || c.height < 1f) continue;
                    r = any ? Rect.MinMaxRect(Mathf.Min(r.xMin, c.xMin), Mathf.Min(r.yMin, c.yMin), Mathf.Max(r.xMax, c.xMax), Mathf.Max(r.yMax, c.yMax)) : c;
                    any = true;
                }
                if (!any && (r.width < 2f || r.height < 2f)) return Rect.zero;
            }
            if (r.width < 2f || r.height < 2f) return Rect.zero;
            // A little margin so bar outlines aren't cut off
            r = Rect.MinMaxRect(r.xMin - 2f, r.yMin - 2f, r.xMax + 2f, r.yMax + 2f);
            // Layout pixels are top-left based; UVs are bottom-up
            float xMin = Mathf.Clamp01(r.xMin / Screen.width), xMax = Mathf.Clamp01(r.xMax / Screen.width);
            float yMin = Mathf.Clamp01(1f - r.yMax / Screen.height), yMax = Mathf.Clamp01(1f - r.yMin / Screen.height);
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }
    }
}

namespace DFUVR
{
    // DFU draws its HUD under open windows: popups draw the window beneath them (the HUD when nothing
    // else is open), and the large HUD is drawn every frame. In VR that puts a strip of HUD at the
    // bottom of menus, so the HUD isn't drawn into the UI texture while a window is open.
    // The wrist still needs it then, so after DFU has drawn the UI, the HUD is drawn once more into a
    // texture of its own (same size, so the HUD layout's rectangles map onto it the same way).
    [HarmonyPatch(typeof(DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallHUD), nameof(DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallHUD.Draw))]
    public static class HideHUDUnderWindowsPatch
    {
        static bool drawingForWrist;
        internal static bool repaintSeen;
        static RenderTexture wristTexture;

        public static Texture WristTexture { get { return wristTexture; } }

        [HarmonyPrefix]
        static bool Prefix()
        {
            return drawingForWrist || !VRUIInput.IsUIOpen();
        }

        // Called after DaggerfallUI.OnGUI (see WristHUDDrawPatch)
        internal static void DrawForWrist(DaggerfallUI ui)
        {
            // Only in the repaint pass: DFU clears its render target there and nowhere else
            if (!repaintSeen) return;
            repaintSeen = false;
            if (!VRUIInput.IsUIOpen() || ui.DaggerfallHUD == null || ui.CustomRenderTarget == null) return;
            RenderTexture main = ui.CustomRenderTarget.TargetTexture;
            if (main == null) return;
            if (wristTexture == null || wristTexture.width != main.width || wristTexture.height != main.height)
            {
                if (wristTexture != null) wristTexture.Release();
                wristTexture = new RenderTexture(main.width, main.height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "DFUVR Wrist HUD", filterMode = main.filterMode, anisoLevel = main.anisoLevel,
                    useMipMap = true, autoGenerateMips = false,   // made below, like the main one's (UIPatch)
                };
                wristTexture.Create();
                DFArt.Register(wristTexture);
                DFArt.RegisterSmoothFilter(wristTexture);
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = wristTexture;
            GL.Clear(true, true, Color.clear);
            drawingForWrist = true;
            try { ui.DaggerfallHUD.Draw(); }
            finally
            {
                drawingForWrist = false;
                RenderTexture.active = previous;
            }
            wristTexture.GenerateMips();
        }
    }

    [HarmonyPatch(typeof(UserInterfaceRenderTarget), nameof(UserInterfaceRenderTarget.Clear), new System.Type[0])]
    public static class WristHUDRepaintPatch
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            HideHUDUnderWindowsPatch.repaintSeen = true;
        }
    }

    [HarmonyPatch(typeof(DaggerfallUI), "OnGUI")]
    public static class WristHUDDrawPatch
    {
        [HarmonyPostfix]
        static void Postfix(DaggerfallUI __instance)
        {
            HideHUDUnderWindowsPatch.DrawForWrist(__instance);
        }
    }

    // The pause menu draws the HUD's pieces itself, over its own window (large HUD, vitals, active
    // spells, escort faces), when it holds a reference to the HUD. It picks that up in OnPush; clearing
    // it there keeps the HUD off the pause menu like every other window.
    [HarmonyPatch(typeof(DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow), nameof(DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow.OnPush))]
    public static class PauseMenuHUDPatch
    {
        static readonly AccessTools.FieldRef<DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow, DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallHUD> hudRef =
            AccessTools.FieldRefAccess<DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow, DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallHUD>("hud");

        [HarmonyPostfix]
        static void Postfix(DaggerfallWorkshop.Game.UserInterfaceWindows.DaggerfallPauseOptionsWindow __instance)
        {
            hudRef(__instance) = null;
        }
    }
}
