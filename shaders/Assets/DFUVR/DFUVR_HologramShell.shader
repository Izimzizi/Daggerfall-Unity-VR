// The glass of the automap's crystal globe (AutomapConsole): its far side (_Kind 0, before what's in it: smoky, so the
// map stands out from a bright room) and its near side (1, after it: bright only towards its edge, and where it
// mirrors the light), with fine lines that show it turn. The mesh is a ball of radius 1 (ConsoleModel.Ball).
Shader "DFUVR/HologramShell"
{
    Properties
    {
        _Color ("Light", Color) = (0.35,0.75,1,1)
        _Kind ("Far side, near side", Float) = 0
        _Lines ("How strong its lines are", Float) = 1
        _Cull ("Cull", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull [_Cull]
        ZTest LEqual
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Kind, _Lines;
            float4x4 _DFUVRHoloToRoot;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 world : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                o.world = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                return o;
            }

            // Three great circles at right angles and the six halfway between them: the same from every side, so the
            // ball can turn any way
            float Circles(float3 p)
            {
                float3 a = abs(p);
                float3 b = min(abs(p.xyz + p.yzx), abs(p.xyz - p.yzx)) * 0.70710678;
                float width = max(length(fwidth(p)) * 0.7, 0.0022);
                float square = 1 - smoothstep(width * 0.5, width * 1.5, min(a.x, min(a.y, a.z)));
                float slant = 1 - smoothstep(width * 0.5, width * 1.5, min(b.x, min(b.y, b.z)));
                return max(square, slant * 0.55);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 middle = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 view = normalize(mul((float3x3)_DFUVRHoloToRoot, _WorldSpaceCameraPos - i.world));
                float3 normal = normalize(mul((float3x3)_DFUVRHoloToRoot, i.world - middle));
                half facing = abs(dot(normal, view)), edge = pow(1 - facing, 3);
                half lines = Circles(normalize(i.local)) * _Lines;
                // Over the player's left shoulder, as in Hologram.cginc
                float3 light = normalize(float3(-0.45, 0.8, -0.4));
                if (_Kind < 0.5)
                {
                    // Light gathered at the bottom of the glass, away from where it comes in
                    half gathered = pow(saturate(dot(normal, -light)), 3) * 0.22;
                    half3 c = _Color.rgb * (edge * 0.3 + lines * 0.2 + gathered + 0.02);
                    return fixed4(c * _Color.a, (0.5 - 0.2 * edge) * _Color.a);
                }
                float mirrored = saturate(dot(reflect(-view, normal), normalize(float3(-0.75, 0.55, 0.45))));
                // (from further behind, so it lies near its edge and not over the map)
                half glint = pow(mirrored, 140) * 0.6 + pow(mirrored, 14) * 0.08;
                half3 near = _Color.rgb * (edge * 0.75 + lines * (0.045 + 0.4 * edge)) + glint;
                return fixed4(near * _Color.a, saturate(edge * 0.25 + glint) * _Color.a);
            }
            ENDCG
        }
    }
}
