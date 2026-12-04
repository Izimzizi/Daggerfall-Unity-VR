using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // A RawImage for the world menus' pixel art: it draws DFArt's smooth copy of its texture (DFArt.Smooth),
    // so the steps between pixels don't crawl, while `texture` stays the original for everything that
    // measures it or compares it. It also writes depth where it isn't see-through (VRShaders.UIDepth), so the
    // menu laser is hidden behind the menus.
    public class PixelImage : RawImage
    {
        static Material depthMaterial;

        public override Material defaultMaterial
        {
            get
            {
                if (depthMaterial == null && VRShaders.UIDepth != null)
                    depthMaterial = new Material(VRShaders.UIDepth) { name = "DFUVR Menu Picture" };
                return depthMaterial != null ? depthMaterial : base.defaultMaterial;
            }
        }

        public override Texture mainTexture
        {
            get { return DFArt.Smooth(base.mainTexture); }
        }
    }
}
