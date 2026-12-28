// The stone of the automap's console, its sticks, keys and legend: opaque, lit from above as they turn in the hand (the menus'
// own stone keeps the light painted into it, since they hardly turn), and a little by the light of its ring
// (_Glow, where the vertex colour's alpha says it reaches). _Bright 1 is the ring itself: only its colour.
Shader "DFUVR/ConsoleStone"
{
    Properties
    {
        _MainTex ("Stone", 2D) = "gray" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("The ring's light", Color) = (0,0,0,1)
        _Bright ("Shines by itself", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Cull Back
        ZWrite On
        ZTest LEqual
        Blend Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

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
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color, _Glow;
            float _Bright;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 stone = tex2D(_MainTex, i.uv).rgb;
                if (_Bright > 0.5) return fixed4(_Color.rgb * (0.85 + 0.3 * stone.g), 1);
                half3 n = normalize(i.normal);
                half light = 0.56 + 0.36 * n.y + 0.2 * saturate(dot(n, normalize(i.view)));
                return fixed4(stone * _Color.rgb * i.color.rgb * light + _Glow.rgb * i.color.a * (0.25 + stone.g), 1);
            }
            ENDCG
        }
    }
}
