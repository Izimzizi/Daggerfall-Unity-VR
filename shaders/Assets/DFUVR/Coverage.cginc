// DFUVR: alpha for alpha-to-coverage on Daggerfall's cut-out sprites.
//
// DFU's sprite shaders cut their outline out at _Cutoff (alpha test), which aliases: MSAA only smooths the
// edges of triangles, not an edge inside a texture. With AlphaToMask On the alpha written decides how many of
// the pixel's MSAA samples are covered, so the cut-out edge gets the same smoothing as geometry. The alpha is
// sharpened to about one pixel wide around _Cutoff (so the shape stays the alpha-tested one, only smoothed),
// and raised a little at lower mip levels, where averaging makes thin parts like branches fade. Further away,
// where the texture is shown smaller than its pixels, the mip's averaged alpha is used as it is (partial
// coverage), which stays steady where a sharpened edge would flicker from one pixel to the next.

#ifndef DFUVR_COVERAGE_INCLUDED
#define DFUVR_COVERAGE_INCLUDED

float4 _MainTex_TexelSize;

half DFUVR_MipLevel(float2 uv)
{
    float2 dx = ddx(uv * _MainTex_TexelSize.zw);
    float2 dy = ddy(uv * _MainTex_TexelSize.zw);
    return max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
}

half DFUVR_CoverageAlpha(half alpha, float2 uv, half cutoff)
{
    half mip = DFUVR_MipLevel(uv);
    alpha *= 1.0 + mip * 0.25;
    half sharp = saturate((alpha - cutoff) / max(fwidth(alpha), 0.0001) + 0.5);
    half soft = saturate(alpha - cutoff + 0.5);
    return lerp(sharp, soft, saturate(mip - 1.0));
}

#endif
