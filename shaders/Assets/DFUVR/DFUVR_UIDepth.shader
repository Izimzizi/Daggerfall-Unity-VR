// The VR menus' pictures (the game panel, Panel3D's key tops, the world menus' images): drawn exactly like
// Unity's UI/Default, then a second pass writes depth (no colour) wherever the picture isn't see-through, so
// the menu laser, and anything else drawn after, is hidden behind them from any side. The depth pass comes
// after the colour and is pushed slightly away (Offset), so pictures and labels laid on the same plane later
// still draw over it.
Shader "DFUVR/UIDepth"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _DepthCutoff ("Depth alpha cutoff", Range(0, 1)) = 0.05

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZTest [unity_GUIZTestMode]

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "UnityUI.cginc"

        #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
        #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

        struct appdata_t
        {
            float4 vertex : POSITION;
            float4 color : COLOR;
            float2 texcoord : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2f
        {
            float4 vertex : SV_POSITION;
            fixed4 color : COLOR;
            float2 texcoord : TEXCOORD0;
            float4 worldPosition : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        sampler2D _MainTex;
        fixed4 _Color;
        fixed4 _TextureSampleAdd;
        float4 _ClipRect;
        float4 _MainTex_ST;
        fixed _DepthCutoff;

        v2f vert(appdata_t v)
        {
            v2f OUT;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
            OUT.worldPosition = v.vertex;
            OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
            OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
            OUT.color = v.color * _Color;
            return OUT;
        }

        fixed4 picture(v2f IN)
        {
            half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;
            #ifdef UNITY_UI_CLIP_RECT
            color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
            #endif
            return color;
        }

        fixed4 fragColor(v2f IN) : SV_Target
        {
            half4 color = picture(IN);
            #ifdef UNITY_UI_ALPHACLIP
            clip(color.a - 0.001);
            #endif
            return color;
        }

        fixed4 fragDepth(v2f IN) : SV_Target
        {
            clip(picture(IN).a - _DepthCutoff);
            return 0;
        }
        ENDCG

        Pass
        {
            Name "Default"
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask [_ColorMask]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragColor
            #pragma target 2.0
            ENDCG
        }

        Pass
        {
            Name "Depth"
            ZWrite On
            ColorMask 0
            Offset 1, 2

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma target 2.0
            ENDCG
        }
    }
}
