// Shared by the automap's hologram (DFUVR/Hologram, HologramGround, HologramGlow). The mod sets the globals once a
// frame (AutomapVR.cs). "Root" is the hologram's own space in the player's metres: from the middle of the map's level in
// the globe, y up, z away from the player (leaned towards the eyes); "map" is the automap's, in
// Daggerfall's metres.
#ifndef DFUVR_HOLOGRAM_INCLUDED
#define DFUVR_HOLOGRAM_INCLUDED

#include "UnityCG.cginc"

float4x4 _DFUVRHoloToRoot;  // world to root
float4x4 _DFUVRHoloToMap;   // root to map
float4 _DFUVRHoloBall;      // the globe's radius, its middle's height, how much of it the hologram fills, a map metre's height in root metres
float4 _DFUVRHoloSlice;     // the height everything above is cut away at, seconds, scanlines' strength, root metres per map metre
float4 _DFUVRHoloTint;      // colour, saturation
float4 _DFUVRHoloGlow;      // the light on its edges, opacity
float4 _DFUVRHoloPulse;     // map x and z of the player, the ring's radius (map metres), strength

struct HoloV2F
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 root : TEXCOORD1;
    float3 map : TEXCOORD2;
    float3 normal : TEXCOORD3;  // root space
    float3 view : TEXCOORD4;    // toward the eye, root space
    float2 data : TEXCOORD5;
    fixed4 color : COLOR;
    UNITY_VERTEX_OUTPUT_STEREO
};

struct HoloAppdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
    float2 data : TEXCOORD1;
    fixed4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

HoloV2F HoloVert(HoloAppdata v)
{
    HoloV2F o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float4 world = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1));
    o.pos = UnityObjectToClipPos(v.vertex);
    o.uv = v.uv;
    o.root = mul(_DFUVRHoloToRoot, world).xyz;
    o.map = mul(_DFUVRHoloToMap, float4(o.root, 1)).xyz;
    o.normal = mul((float3x3)_DFUVRHoloToRoot, UnityObjectToWorldNormal(v.normal));
    o.view = mul((float3x3)_DFUVRHoloToRoot, _WorldSpaceCameraPos - world.xyz);
    o.data = v.data;
    o.color = v.color;
    return o;
}

// How far inside the globe a point is (root metres, negative outside). HologramFrame (HologramView.cs) has the same.
float HoloInside(float3 root)
{
    return _DFUVRHoloBall.x * _DFUVRHoloBall.z - length(root - float3(0, _DFUVRHoloBall.y, 0));
}

// Light from above, over the player's left shoulder
half HoloLight(float3 normal)
{
    float3 toLight = normalize(float3(-0.45, 0.8, -0.4));
    return 0.42 + 0.7 * saturate(dot(normalize(normal), toLight));
}

// The hologram's own look over a lit colour: its tint, the light where it's cut, faint
// lines across it and the ring spreading from the player. cut: how far under the cutting height, in root metres;
// tinted: 0 for markers, which keep their own colour
fixed4 HoloFinish(half3 color, HoloV2F i, float inside, float cut, half tinted)
{
    half gray = dot(color, half3(0.3, 0.59, 0.11));
    color = lerp(color, lerp(gray.xxx, color, _DFUVRHoloTint.a) * _DFUVRHoloTint.rgb, tinted);
    // Edge-on surfaces catch the light
    half rim = pow(1 - saturate(abs(dot(normalize(i.normal), normalize(i.view)))), 4);
    color += _DFUVRHoloGlow.rgb * rim * 0.18;
    half edge = 1 - smoothstep(0.0003, 0.0016, inside);
    edge = max(edge, 0.85 * (1 - smoothstep(0.0002, 0.0013, cut)));
    float ringAt = (distance(i.map.xz, _DFUVRHoloPulse.xy) - _DFUVRHoloPulse.z) * _DFUVRHoloBall.w / 0.005;
    half ring = exp(-ringAt * ringAt) * _DFUVRHoloPulse.w;
    half lines = 1 - _DFUVRHoloSlice.z * (0.5 + 0.5 * sin(i.root.y * 2200 - _DFUVRHoloSlice.y * 2.5));
    color *= lines;
    color = lerp(color, _DFUVRHoloGlow.rgb, saturate(edge * 0.8));
    color += _DFUVRHoloGlow.rgb * (edge * 0.35 + ring);
    return fixed4(color, saturate(_DFUVRHoloGlow.a + edge));
}
#endif
