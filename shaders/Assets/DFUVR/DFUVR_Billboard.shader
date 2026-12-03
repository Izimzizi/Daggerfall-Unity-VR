// DFUVR: Daggerfall Unity's "Daggerfall/Billboard" (MIT License, Copyright (C) 2009-2016 Gavin Clayton,
// https://github.com/Interkarma/daggerfall-unity) with alpha-to-coverage instead of alpha test (Coverage.cginc).
// Forward only: the mod uses it while the headset renders forward with MSAA, and puts DFU's back otherwise.
// Shadows are DFU's own pass, so they keep the hard cut-out.
//
// It also has a motion-vector pass cut out like the sprite. DFU's has none, so Unity used its default one,
// which writes the whole quad: with temporal anti-aliasing (or DLSS) the wall seen through a moving enemy's
// transparent corners was moved with the enemy and seemed to bend. The mod uses this shader for these
// sprites while the post-process anti-aliasing is temporal too, with _DFUVRCoverage 0 (plain alpha test)
// when alpha-to-coverage isn't wanted.
Shader "DFUVR/Billboard" {
    Properties {
        _Color("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _MainTex("Albedo Map", 2D) = "white" {}
        _BumpMap("Normal Map", 2D) = "bump" {}
        _EmissionMap("Emission Map", 2D) = "white" {}
        _EmissionColor("Emission Color", Color) = (0,0,0)
        [Toggle] _DFUVRCoverage("Alpha To Coverage", Float) = 1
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
        half _DFUVRCoverage;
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
            float4 screenPos;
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
            // Alpha-to-coverage (with MSAA, or dithered for temporal AA), or the plain alpha test (Coverage.cginc)
            o.Alpha = DFUVR_Alpha(albedo.a, IN.uv_MainTex, _Cutoff, _DFUVRCoverage, IN.screenPos);
            // Nothing at all outside the shape (without MSAA, coverage isn't applied)
            clip(o.Alpha - 0.004);
        }
        ENDCG

        UsePass "Daggerfall/Billboard/SHADOWCASTER"

        // Unity's object motion-vector pass (Internal-MotionVectors), with the sprite's alpha test
        Pass {
            Name "MOTIONVECTORS"
            Tags { "LightMode" = "MotionVectors" }
            ZTest LEqual
            ZWrite Off

            CGPROGRAM
            #pragma vertex vertMotion
            #pragma fragment fragMotion
            #pragma target 3.0
            #include "UnityCG.cginc"

            #if defined(USING_STEREO_MATRICES)
                float4x4 _StereoNonJitteredVP[2];
                float4x4 _StereoPreviousVP[2];
            #else
                float4x4 _NonJitteredVP;
                float4x4 _PreviousVP;
            #endif
            float4x4 _PreviousM;
            bool _HasLastPositionData;
            bool _ForceNoMotion;
            float _MotionVectorDepthBias;

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            half _Cutoff;
            // The world's depth this frame (drawn before the motion vectors). Unity's ZTest here doesn't see the
            // walls in front of a sprite, so a sprite behind a building wrote its motion through the wall and
            // TAA/DLAA smeared its outline there; the fragment compares itself with this depth instead
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct appdata {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float3 oldPos : TEXCOORD4;
            };

            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 transferPos : TEXCOORD1;
                float4 transferPosOld : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
            };

            v2f vertMotion(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // Where it is on screen, and its eye depth in z
                o.screenPos = ComputeScreenPos(o.pos);
                o.screenPos.z = -UnityObjectToViewPos(v.vertex).z;
                #if defined(UNITY_REVERSED_Z)
                    o.pos.z -= _MotionVectorDepthBias * o.pos.w;
                #else
                    o.pos.z += _MotionVectorDepthBias * o.pos.w;
                #endif
                float4 oldVertex = _HasLastPositionData ? float4(v.oldPos, 1) : v.vertex;
                #if defined(USING_STEREO_MATRICES)
                    o.transferPos = mul(_StereoNonJitteredVP[unity_StereoEyeIndex], mul(unity_ObjectToWorld, v.vertex));
                    o.transferPosOld = mul(_StereoPreviousVP[unity_StereoEyeIndex], mul(_PreviousM, oldVertex));
                #else
                    o.transferPos = mul(_NonJitteredVP, mul(unity_ObjectToWorld, v.vertex));
                    o.transferPosOld = mul(_PreviousVP, mul(_PreviousM, oldVertex));
                #endif
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            half4 fragMotion(v2f i) : SV_Target
            {
                // Only the sprite's own pixels move; the rest keeps the camera's motion from the depth
                clip(tex2D(_MainTex, i.uv).a * _Color.a - _Cutoff);
                // Hidden behind something nearer in the depth texture: leave it the camera's motion (the sprite is
                // in the depth texture itself, through its shadow pass, so it passes where it's seen)
                float2 screenUV = UnityStereoTransformScreenSpaceTex(i.screenPos.xy / i.screenPos.w);
                float sceneDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, screenUV));
                clip(sceneDepth * 1.01 + 0.05 - i.screenPos.z);
                float3 hPos = i.transferPos.xyz / i.transferPos.w;
                float3 hPosOld = i.transferPosOld.xyz / i.transferPosOld.w;
                float2 vPos = (hPos.xy + 1.0) / 2.0;
                float2 vPosOld = (hPosOld.xy + 1.0) / 2.0;
                #if UNITY_UV_STARTS_AT_TOP
                    vPos.y = 1.0 - vPos.y;
                    vPosOld.y = 1.0 - vPosOld.y;
                #endif
                half2 uvDiff = vPos - vPosOld;
                return lerp(half4(uvDiff, 0, 1), 0, (half)_ForceNoMotion);
            }
            ENDCG
        }
    }
    FallBack Off
}
