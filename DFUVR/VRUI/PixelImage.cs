using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    // A RawImage for the world menus' pixel art: it draws DFArt's smooth copy of its texture (DFArt.Smooth),
    // so the steps between pixels don't crawl, while `texture` stays the original for everything that
    // measures it or compares it.
    public class PixelImage : RawImage
    {
        public override Texture mainTexture
        {
            get { return DFArt.Smooth(base.mainTexture); }
        }
    }
}
