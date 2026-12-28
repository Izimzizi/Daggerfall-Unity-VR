// Writing in chalk (ChalkSheet.cs), drawn into a texture once each time it's changed. Pass 0 draws its strokes into a mask,
// the chalk's colour times how much of it there is. Pass 1 makes that chalk: its edges crumble, the grain of what it's written
// on shows through it, and dust lies round it. Pass 2 is a hand going over it: it smears and comes off.
Shader "DFUVR/Chalk"
{
    Properties
    {
        _MainTex ("The mask", 2D) = "black" {}
        _Under ("What it's written on", 2D) = "black" {}
        // Its colour when nothing is under it (alpha 1): then the picture is only the chalk, see-through elsewhere
        _Ink ("Only chalk", Color) = (1,1,1,0)
        _Seed ("Which grain", Float) = 0
        // Texels in a pixel of the canvas
        _Scale ("Scale", Float) = 8
        // What a hand goes over (left, top, right, bottom in the canvas's pixels), how far (in uv), and how much comes off
        _Swept ("Swept", Vector) = (0,0,0,0)
        _Went ("Went", Vector) = (0,0,0,0)
        _Much ("Much", Float) = 0
    }

    CGINCLUDE
    #pragma target 4.0
    #include "UnityCG.cginc"

    sampler2D _MainTex, _Under;
    float4 _MainTex_TexelSize;
    fixed4 _Ink;
    float _Seed, _Scale, _Much;
    float4 _Swept, _Went;

    struct Mark
    {
        float4 vertex : POSITION;
        float2 uv : TEXCOORD0;
        float2 more : TEXCOORD1;
        fixed4 color : COLOR;
    };

    struct MarkOut
    {
        float4 pos : SV_POSITION;
        float2 uv : TEXCOORD0;
        float2 more : TEXCOORD1;
        fixed4 color : COLOR;
    };

    MarkOut MarkVert(Mark v)
    {
        MarkOut o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.more = v.more;
        o.color = v.color;
        return o;
    }

    // A stroke: uv is along and across it, more its length and half its width, in the canvas's pixels
    float4 StrokeFrag(MarkOut i) : SV_Target
    {
        float beyond = i.uv.x - clamp(i.uv.x, 0, i.more.x);
        float a = saturate(0.5 - (length(float2(beyond, i.uv.y)) - i.more.y) * _Scale);
        return float4(i.color.rgb, 1) * a;
    }

    float Hash(float2 p)
    {
        float3 q = frac(float3(p.xyx) * 0.1031);
        q += dot(q, q.yzx + 33.33);
        return frac((q.x + q.y) * q.z);
    }

    // Noise with bumps a unit large, spread about evenly over 0 to 1
    float Noise(float2 p)
    {
        // (turned, so its grid isn't the picture's)
        p = float2(p.x * 0.8 - p.y * 0.6, p.x * 0.6 + p.y * 0.8);
        float2 i = floor(p), f = frac(p);
        f = f * f * (3 - 2 * f);
        float n = lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
        return smoothstep(0.08, 0.92, n);
    }

    // The mask, blurred: one of its smaller sizes, smoothly between its texels
    float4 Soft(float2 uv, float size)
    {
        float2 full = max(1, floor(_MainTex_TexelSize.zw / exp2(size))), p = uv * full - 0.5, f = frac(p);
        p -= f;
        float2 w0 = (1 - f) * (1 - f) * (1 - f) / 6, w1 = (4 - 6 * f * f + 3 * f * f * f) / 6, w3 = f * f * f / 6, w2 = 1 - w0 - w1 - w3;
        float2 a = w0 + w1, b = w2 + w3, from = (p - 0.5 + w1 / a) / full, to = (p + 1.5 + w3 / b) / full;
        return (tex2Dlod(_MainTex, float4(from, 0, size)) * a.x + tex2Dlod(_MainTex, float4(to.x, from.y, 0, size)) * b.x) * a.y
            + (tex2Dlod(_MainTex, float4(from.x, to.y, 0, size)) * a.x + tex2Dlod(_MainTex, float4(to, 0, size)) * b.x) * b.y;
    }

    float4 ChalkFrag(v2f_img i) : SV_Target
    {
        // (the sizes below are for 8 texels to a pixel)
        float2 at = i.uv * _MainTex_TexelSize.zw * 8 / _Scale + _Seed * float2(131.7, 71.3), texel = _MainTex_TexelSize.xy;
        float2 off = (float2(Noise(at / 5.7 + 11.3), Noise(at / 5.7 + 57.1)) - 0.5) * 3 * _Scale / 8 * texel;
        float2 uv = i.uv + off;
        float4 mask = 0.25 * (tex2Dlod(_MainTex, float4(uv + texel * float2(0.7, 0.7), 0, 0)) + tex2Dlod(_MainTex, float4(uv + texel * float2(-0.7, 0.7), 0, 0))
            + tex2Dlod(_MainTex, float4(uv + texel * float2(0.7, -0.7), 0, 0)) + tex2Dlod(_MainTex, float4(uv + texel * float2(-0.7, -0.7), 0, 0)));
        float body = saturate(mask.a * 1.15);
        float grain = 0.5 * Noise(at / 2.7 + 3.1) + 0.32 * Noise(at / 6.6 + 91.7) + 0.18 * Noise(float2(at.x / 18, at.y / 2.7) + 23.9);
        grain = smoothstep(0.14, 0.86, grain);
        float a = saturate((body * 1.1 - grain) * 2.6) * saturate(body * 1.6);
        float4 near = Soft(i.uv, 3), far = Soft(i.uv, 5);
        float dust = saturate(near.a * 0.2 + far.a * 0.12) * (0.6 + 0.4 * grain);
        a = saturate(max(a * 0.96, dust));
        if (_Ink.a > 0.5) return float4(_Ink.rgb, a);
        // (what's nearest gives its colour to the dust)
        float4 colour = mask * 64 + near + far * 0.02;
        return float4(lerp(tex2D(_Under, i.uv).rgb, colour.rgb / max(colour.a, 1e-4), colour.a > 1e-4 ? a : 0), 1);
    }

    // uv is where it is in the picture, more in the canvas's pixels
    float4 WipeFrag(MarkOut i) : SV_Target
    {
        // A hand is round, and takes less off towards its edge
        float2 size = (_Swept.zw - _Swept.xy) / 2, q = abs(i.more - (_Swept.xy + _Swept.zw) / 2) / max(size, 1e-3);
        q *= q;
        float inside = (1 - sqrt(sqrt(dot(q, q)))) * min(size.x, size.y) - 3 * Noise(i.more * 0.11);
        float on = smoothstep(0, 11, inside);
        float3 was = tex2Dlod(_MainTex, float4(i.uv, 0, 0)).rgb, drawn = 0;
        for (int k = 0; k < 8; k++) drawn += tex2Dlod(_MainTex, float4(i.uv - _Went.xy * (k + 0.5) / 8 * 1.5, 0, 0)).rgb;
        return float4(lerp(was, lerp(drawn / 8, tex2D(_Under, i.uv).rgb, _Much), on), 1);
    }
    ENDCG

    SubShader
    {
        Cull Off
        ZTest Always
        ZWrite Off
        Lighting Off

        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex MarkVert
            #pragma fragment StrokeFrag
            ENDCG
        }
        Pass
        {
            Blend Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment ChalkFrag
            ENDCG
        }
        Pass
        {
            Blend Off
            CGPROGRAM
            #pragma vertex MarkVert
            #pragma fragment WipeFrag
            ENDCG
        }
    }
}
