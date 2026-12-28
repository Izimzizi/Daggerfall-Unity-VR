// The ground under the town's hologram: the terrain's own tiles (Daggerfall Unity's tilemap and tile texture array,
// read as its Daggerfall/TilemapTextureArray shader does: MIT License, Gavin Clayton and Nystul) on a flat sheet.
Shader "DFUVR/HologramGround"
{
    Properties
    {
        _TileTexArr ("Tile texture array", 2DArray) = "white" {}
        _TilemapTex ("Tilemap", 2D) = "red" {}
        _TilemapDim ("Tilemap dimension", Int) = 128
        _MaxIndex ("Highest tile index", Int) = 255
        _Tiles ("Has tiles", Float) = 1
        _Color ("Colour without them", Color) = (0.32, 0.36, 0.2, 1)
        _Origin ("The terrain's corner in the map (x, z) and one over its size", Vector) = (0, 0, 0.001, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Back
        ZTest LEqual
        ZWrite On
        Blend SrcAlpha OneMinusSrcAlpha
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex HoloVert
            #pragma fragment frag
            #include "Hologram.cginc"

            UNITY_DECLARE_TEX2DARRAY(_TileTexArr);
            float4 _TileTexArr_TexelSize;
            sampler2D _TilemapTex;
            uint _TilemapDim, _MaxIndex;
            float _Tiles;
            fixed4 _Color;
            float4 _Origin;

            static float2x2 rotations[4] =
            {
                float2x2(1.0, 0.0, 0.0, 1.0),
                float2x2(0.0, 1.0, -1.0, 0.0),
                float2x2(-1.0, 0.0, 0.0, -1.0),
                float2x2(0.0, -1.0, 1.0, 0.0)
            };
            static float2 translations[4] = { float2(0.0, 0.0), float2(0.0, 1.0), float2(1.0, 1.0), float2(1.0, 0.0) };

            fixed4 frag(HoloV2F i) : SV_Target
            {
                float inside = HoloInside(i.root);
                clip(inside);
                half3 color = _Color.rgb;
                if (_Tiles > 0.5)
                {
                    float2 at = (i.map.xz - _Origin.xy) * _Origin.z * _TilemapDim;
                    float2 dx = ddx(at) * _TileTexArr_TexelSize.z, dy = ddy(at) * _TileTexArr_TexelSize.w;
                    float mip = max(0, 0.5 * log2(max(max(dot(dx, dx), dot(dy, dy)), 1e-8)));
                    float2 cell = clamp(floor(at), 0, _TilemapDim - 1);
                    uint data = tex2Dlod(_TilemapTex, float4((cell + 0.5) / _TilemapDim, 0, 0)).a * _MaxIndex + 0.5;
                    uint turn = data & 0x3;
                    float2 uv = mul(rotations[turn], frac(at)) + translations[turn];
                    color = UNITY_SAMPLE_TEX2DARRAY_LOD(_TileTexArr, float3(uv, data >> 2), mip).rgb;
                }
                // Duller than the buildings, so they stand out
                color *= HoloLight(i.normal) * 0.8;
                return HoloFinish(color, i, inside, 1, 1);
            }
            ENDCG
        }
    }
}
