// The automap's hologram: the level's or the town's models standing in the console's globe, in their own
// textures (mipmapped and blended whatever filter the game gives them, since they're a hundredth of their size). Drawn
// twice: once writing only depth (_ColorMask 0, _DepthOnly 1), then its colours, so what's behind its
// nearest surface never shows through. Also its solid markers (_Level 0: no texture, never cut at the slice).
// Daggerfall Unity's own keywords say how what's above the slice shows (nothing, wireframe or see-through).
Shader "DFUVR/Hologram"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Level ("The level's or town's models", Float) = 1
        _DepthOnly ("Only depth", Float) = 0
        _ColorMask ("Colour mask", Float) = 15
        _ZWrite ("Depth write", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Back
        ZTest LEqual
        ZWrite [_ZWrite]
        ColorMask [_ColorMask]
        Blend SrcAlpha OneMinusSrcAlpha
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex HoloVert
            #pragma fragment frag
            #pragma multi_compile __ AUTOMAP_RENDER_MODE_WIREFRAME AUTOMAP_RENDER_MODE_TRANSPARENT
            #include "Hologram.cginc"

            Texture2D _MainTex;
            SamplerState sampler_trilinear_repeat;
            fixed4 _Color;
            float _Level, _DepthOnly;
            // The town's building types (their footprints in Daggerfall Unity's automap colours, alpha how strongly
            // they show), at map xz * scale; on when w is 1
            sampler2D _DFUVRHoloTypes;
            float4 _DFUVRHoloTypeScale;
            // The building pointed at: map to its unit box (1 in [3][3] while there is one)
            float4x4 _DFUVRHoloPick;

            fixed4 frag(HoloV2F i) : SV_Target
            {
                float inside = HoloInside(i.root);
                clip(inside);
                float above = i.map.y - _DFUVRHoloSlice.x;
                bool level = _Level > 0.5, ghost = level && above > 0;
                #if !defined(AUTOMAP_RENDER_MODE_WIREFRAME) && !defined(AUTOMAP_RENDER_MODE_TRANSPARENT)
                if (ghost) discard;
                #endif
                if (_DepthOnly > 0.5)
                {
                    if (ghost) discard;
                    return 0;
                }

                half3 color = _Color.rgb;
                float cut = 1;
                if (level)
                {
                    color *= _MainTex.Sample(sampler_trilinear_repeat, i.uv).rgb;
                    // Water in the dungeon block (data x its height)
                    if (i.map.y <= i.data.x) color = lerp(color, half3(0.06, 0.34, 0.5), 0.45);
                    if (_DFUVRHoloTypeScale.w > 0.5)
                    {
                        // A little into the building from its wall, so walls on a footprint's edge get its colour
                        float2 at = i.map.xz - normalize(mul((float3x3)_DFUVRHoloToMap, i.normal) + float3(0, 1e-4, 0)).xz * 0.7;
                        fixed4 type = tex2Dlod(_DFUVRHoloTypes, float4(at * _DFUVRHoloTypeScale.xy, 0, 0));
                        half lum = dot(color, half3(0.3, 0.59, 0.11));
                        color = lerp(color, type.rgb * (0.4 + 1.2 * lum), type.a);
                    }
                    // Not been to this time (data y): grey, as on Daggerfall Unity's map
                    color = lerp(color, dot(color, half3(0.3, 0.59, 0.11)).xxx * 0.85, i.data.y);
                    // Deeper parts darker, as on Daggerfall Unity's map
                    if (_DFUVRHoloTypeScale.w < 0.5) color *= 1 - clamp(-above / 24, 0, 0.6);
                    cut = abs(above) * _DFUVRHoloBall.w;
                }
                color *= HoloLight(i.normal) * (level ? 1.25 : 1.1);
                if (level && _DFUVRHoloPick[3][3] > 0.5)
                {
                    float3 box = abs(mul(_DFUVRHoloPick, float4(i.map, 1)).xyz);
                    if (max(box.x, max(box.y, box.z)) <= 1) color = color * 1.25 + _DFUVRHoloGlow.rgb * 0.22;
                }
                fixed4 c = HoloFinish(color, i, inside, cut, level ? 1 : 0);
                #if defined(AUTOMAP_RENDER_MODE_WIREFRAME)
                if (ghost) c.a = 0.05 + 0.4 * (1 - smoothstep(0.0002, 0.0013, cut));
                #elif defined(AUTOMAP_RENDER_MODE_TRANSPARENT)
                if (ghost) c.a = 0.14 + 0.4 * (1 - smoothstep(0.0002, 0.0013, cut));
                #endif
                if (!level) c.a = 1;
                return c;
            }
            ENDCG
        }
    }
}
