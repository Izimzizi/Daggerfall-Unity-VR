// DFUVR: Daggerfall Unity's "Daggerfall/BillboardBatch" (MIT License, Copyright (C) 2009-2016 Gavin Clayton,
// https://github.com/Interkarma/daggerfall-unity) with alpha-to-coverage instead of alpha test (Coverage.cginc).
// Forward only: the mod uses it while the headset renders forward with MSAA, and puts DFU's back otherwise.
Shader "DFUVR/BillboardBatch" {
    Properties {
        _Color("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _MainTex("Albedo Map", 2D) = "white" {}
        _BumpMap("Normal Map", 2D) = "bump" {}
        _EmissionMap("Emission Map", 2D) = "white" {}
        _EmissionColor("Emission Color", Color) = (0,0,0)
        _UpVector ("Up Vector (XYZ)", Vector) = (0,1,0,0)
    }
    SubShader {
        Tags { "Queue" = "AlphaTest" "IgnoreProjector" = "True" "RenderType" = "TransparentCutout" }
        LOD 200
        AlphaToMask On

        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert keepalpha vertex:vert exclude_path:deferred exclude_path:prepass
        #include "Coverage.cginc"

        half4 _Color;
        half _Cutoff;
        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _EmissionMap;
        half4 _EmissionColor;
        float3 _UpVector;

        struct Input {
            float2 uv_MainTex;
            float2 uv_BumpMap;
            float2 uv_EmissionMap;
        };

        void vert (inout appdata_full v)
        {
            // Direction we are viewing the billboard from
            float3 viewDirection = UNITY_MATRIX_V._m02_m12_m22;
            float3 rightVector = normalize(cross(viewDirection, _UpVector));

            // Transform billboard normal for lighting support
            v.normal = mul((float3x3)UNITY_MATRIX_V, v.normal);

            // Offset vertices based on corners scaled by size
            v.vertex.xyz += rightVector * (v.tangent.z - 0.5) * v.tangent.x;
            v.vertex.xyz += _UpVector * (v.tangent.w - 0.5) * v.tangent.y;
        }

        void surf (Input IN, inout SurfaceOutput o)
        {
            half4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            half3 emission = tex2D(_EmissionMap, IN.uv_EmissionMap).rgb * _EmissionColor;
            o.Albedo = albedo.rgb - emission;
            o.Alpha = DFUVR_CoverageAlpha(albedo.a, IN.uv_MainTex, _Cutoff);
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_BumpMap));
            o.Emission = emission;
            clip(o.Alpha - 0.004);
        }
        ENDCG

        UsePass "Daggerfall/BillboardBatch/SHADOWCASTER"
    }
    FallBack Off
}
