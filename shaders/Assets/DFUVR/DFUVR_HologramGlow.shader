// Light in the automap's hologram (the beams over the player and the entrance): added to what's behind, faded by the
// vertex colours' alpha and near the hologram's edges.
Shader "DFUVR/HologramGlow"
{
    Properties
    {
        _Color ("Colour", Color) = (1,1,1,1)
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
            #pragma target 4.0
            #pragma vertex HoloVert
            #pragma fragment frag
            #include "Hologram.cginc"

            fixed4 _Color;

            fixed4 frag(HoloV2F i) : SV_Target
            {
                float inside = HoloInside(i.root);
                clip(inside);
                // Brighter seen through its middle
                half facing = abs(dot(normalize(i.normal), normalize(i.view)));
                return fixed4(_Color.rgb, _Color.a * i.color.a * saturate(inside / 0.012) * (0.25 + 0.75 * facing));
            }
            ENDCG
        }
    }
}
