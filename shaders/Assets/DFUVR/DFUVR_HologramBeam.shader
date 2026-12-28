// The light the automap's console throws up to its hologram: the cone, and the bright rim of the map's level in the
// globe. Added to what's behind, faded by the vertex colours' alpha; uv x runs round it (0 to 1) for its slowly turning streaks.
Shader "DFUVR/HologramBeam"
{
    Properties
    {
        _Color ("Colour", Color) = (1,1,1,1)
        _Streaks ("How strong its streaks are", Float) = 0.28
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZTest LEqual
        ZWrite Off
        Blend SrcAlpha One
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Streaks;
            float4 _DFUVRHoloSlice;     // y: seconds

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float around : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.around = v.uv.x * 6.2831853;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _DFUVRHoloSlice.y;
                float streaks = 1 - _Streaks + _Streaks * sin(i.around * 14 + t * 0.7) * sin(i.around * 5 - t * 0.4 + 1.3);
                half facing = abs(dot(normalize(i.normal), normalize(i.view)));
                return fixed4(_Color.rgb, _Color.a * i.color.a * streaks * (0.35 + 0.65 * facing));
            }
            ENDCG
        }
    }
}
