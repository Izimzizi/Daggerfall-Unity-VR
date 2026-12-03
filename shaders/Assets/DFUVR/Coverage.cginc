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

// The mod's frame count (0-63, VRShaders), so the dither below changes every frame
float _DFUVRFrame;

// Interleaved gradient noise for this pixel and frame, in (0, 1)
half DFUVR_Noise(float4 screenPos)
{
    float2 pixel = screenPos.xy / max(screenPos.w, 1e-5) * _ScreenParams.xy + 5.588238 * _DFUVRFrame;
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715)))) * 0.998 + 0.001;
}

// The sprite's alpha by _DFUVRCoverage: 0 DFU's alpha test; 1 alpha-to-coverage (forward with MSAA); 2 the same
// coverage without MSAA under temporal anti-aliasing (TAA, DLAA): each pixel is all or nothing against a threshold
// that changes per pixel and frame, so the anti-aliasing's history averages it into the covered fraction, as MSAA's
// samples would (smoothed edges and the fuller distant foliage of the raised mip alpha)
half DFUVR_Alpha(half alpha, float2 uv, half cutoff, half mode, float4 screenPos)
{
    if (mode < 0.5) return step(cutoff, alpha);
    half coverage = DFUVR_CoverageAlpha(alpha, uv, cutoff);
    if (mode > 1.5) coverage = coverage > DFUVR_Noise(screenPos) ? 1.0 : 0.0;
    return coverage;
}

#endif
