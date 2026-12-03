// DFUVR: Daggerfall Unity's "Daggerfall/Billboard" (MIT License, Copyright (C) 2009-2016 Gavin Clayton,
// https://github.com/Interkarma/daggerfall-unity) with alpha-to-coverage instead of alpha test (Coverage.cginc).
// Forward only: the mod uses it while the headset renders forward with MSAA, and puts DFU's back otherwise.
// Shadows are DFU's own pass, so they keep the hard cut-out.
Shader "DFUVR/Billboard" {
    Properties {
        _Color("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _MainTex("Albedo Map", 2D) = "white" {}
        _BumpMap("Normal Map", 2D) = "bump" {}
        _EmissionMap("Emission Map", 2D) = "white" {}
        _EmissionColor("Emission Color", Color) = (0,0,0)
    }
    SubShader {
        Tags { "Queue" = "AlphaTest" "IgnoreProjector" = "True" "RenderType" = "TransparentCutout" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        LOD 200
        AlphaToMask On

        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert keepalpha exclude_path:deferred exclude_path:prepass
        #pragma multi_compile_local __ _NORMALMAP
        #pragma multi_compile_local __ _EMISSION
        #include "Coverage.cginc"

        half4 _Color;
        half _Cutoff;
        sampler2D _MainTex;
        #ifdef _NORMALMAP
            sampler2D _BumpMap;
        #endif
        #ifdef _EMISSION
            sampler2D _EmissionMap;
            half4 _EmissionColor;
        #endif

        struct Input {
            float2 uv_MainTex;
            #ifdef _NORMALMAP
                float2 uv_BumpMap;
            #endif
            #ifdef _EMISSION
                float2 uv_EmissionMap;
            #endif
        };

        void surf (Input IN, inout SurfaceOutput o)
        {
            half4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            #ifdef _NORMALMAP
                o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_BumpMap));
            #endif
            #ifdef _EMISSION
                half3 emission = tex2D(_EmissionMap, IN.uv_EmissionMap).rgb * _EmissionColor;
                o.Albedo = albedo.rgb - emission;
                o.Emission = emission;
            #else
                o.Albedo = albedo.rgb;
            #endif
            o.Alpha = DFUVR_CoverageAlpha(albedo.a, IN.uv_MainTex, _Cutoff);
            // Nothing at all outside the shape (without MSAA, coverage isn't applied)
            clip(o.Alpha - 0.004);
        }
        ENDCG

        UsePass "Daggerfall/Billboard/SHADOWCASTER"
    }
    FallBack Off
}
