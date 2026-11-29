using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // Keeps the VR UI panel material pointing at DFU's current UI render texture.
    // UIPatch recreates that texture when the screen aspect changes (resolution or window resize).
    public class UITextureBinder : MonoBehaviour
    {
        UserInterfaceRenderTarget target;
        Material material;

        public void Init(UserInterfaceRenderTarget renderTarget, Material panelMaterial)
        {
            target = renderTarget;
            material = panelMaterial;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (target == null || material == null)
                return;
            RenderTexture texture = target.TargetTexture;
            if (texture != null && material.mainTexture != texture)
                material.mainTexture = texture;
        }
    }
}
