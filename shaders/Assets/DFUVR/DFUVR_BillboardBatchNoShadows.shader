// DFUVR: Daggerfall Unity's "Daggerfall/BillboardBatchNoShadows" (MIT License, Copyright (C) 2009-2016 Gavin Clayton,
// https://github.com/Interkarma/daggerfall-unity), for VR:
//  - alpha-to-coverage instead of alpha test (Coverage.cginc) while the headset renders forward with MSAA
//    (_DFUVRCoverage 1); a plain alpha test otherwise (0);
//  - the sprites turn towards the head's position instead of with the head's turning when the mod asks
//    (Billboard.cginc, _DFUVRHeadPos);
//  - a ShadowCaster pass of its own, turned and cut out like the sprite. Unity draws the camera's depth
//    texture with it, which temporal anti-aliasing (TAA, DLAA) reprojects the picture by. DFU's has none (its fallback's
//    doesn't turn the sprites, so trees were missing from the depth texture and swayed under TAA and DLAA);
//    this one draws only the depth texture, never a light's shadow map, so the sprites still cast no shadows.
// The mod switches DFU's materials to it (VRShaders) and back.
Shader "DFUVR/BillboardBatchNoShadows" {
    Properties {
        _Color("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _MainTex("Albedo Map", 2D) = "white" {}
        _BumpMap("Normal Map", 2D) = "bump" {}
        _EmissionMap("Emission Map", 2D) = "white" {}
        _EmissionColor("Emission Color", Color) = (0,0,0)
        _UpVector ("Up Vector (XYZ)", Vector) = (0,1,0,0)
        [Toggle] _DFUVRCoverage("Alpha To Coverage", Float) = 1
    }
    SubShader {
        Tags { "Queue" = "AlphaTest" "IgnoreProjector" = "True" "RenderType" = "TransparentCutout" }
        LOD 200
        AlphaToMask On

        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert keepalpha vertex:vert exclude_path:prepass
        #include "Coverage.cginc"
        #include "Billboard.cginc"

        half4 _Color;
        half _Cutoff;
        half _DFUVRCoverage;
        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _EmissionMap;
        half4 _EmissionColor;
        float3 _UpVector;

        struct Input {
            float2 uv_MainTex;
            float4 screenPos;
            float2 uv_BumpMap;
            float2 uv_EmissionMap;
        };

        void vert (inout appdata_full v)
        {
            DFUVR_BillboardCorner(v.vertex, v.tangent, _UpVector);
            // Transform billboard normal for lighting support (as DFU's)
            v.normal = mul((float3x3)UNITY_MATRIX_V, v.normal);
        }

        void surf (Input IN, inout SurfaceOutput o)
        {
            half4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            half3 emission = tex2D(_EmissionMap, IN.uv_EmissionMap).rgb * _EmissionColor;
            o.Albedo = albedo.rgb - emission;
            // Alpha-to-coverage (with MSAA, or dithered for temporal AA), or the plain alpha test (Coverage.cginc)
            o.Alpha = DFUVR_Alpha(albedo.a, IN.uv_MainTex, _Cutoff, _DFUVRCoverage, IN.screenPos);
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_BumpMap));
            o.Emission = emission;
            // Nothing at all outside the shape (without MSAA, coverage isn't applied)
            clip(o.Alpha - 0.004);
        }
        ENDCG

        // Without the surface passes' alpha-to-coverage: the shadow pass's colour isn't an alpha
        Pass {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            AlphaToMask Off
            ZWrite On ZTest LEqual

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #include "Billboard.cginc"

            half4 _Color;
            half _Cutoff;
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float3 _UpVector;

            struct v2f {
                V2F_SHADOW_CASTER;
                float2 uv : TEXCOORD1;
            };

            v2f vertShadow (appdata_full v)
            {
                v2f o;
                // The sprite faces the viewer: that's its normal for the shadow's normal bias
                v.normal = mul((float3x3)unity_WorldToObject, DFUVR_BillboardCorner(v.vertex, v.tangent, _UpVector));
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                // Depth only: no shadow (every vertex on one point, so nothing is drawn)
                if (DFUVR_InShadowMap()) o.pos = float4(0, 0, 0, 1);
                return o;
            }

            float4 fragShadow (v2f i) : SV_Target
            {
                clip(tex2D(_MainTex, i.uv).a * _Color.a - _Cutoff);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    FallBack Off
}
