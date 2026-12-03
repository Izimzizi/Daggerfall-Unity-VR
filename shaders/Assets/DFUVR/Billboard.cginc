// DFUVR: how Daggerfall's batched sprites (trees, plants, rocks: DFU's BillboardBatch shaders) turn to the viewer.
//
// DFU's batch shaders turn every sprite to the direction the camera looks (its view matrix), which on a flat
// screen is invisible. In VR every small turn of the head, even the sway of a step, turns every tree about its
// trunk. With _DFUVRHeadPos.w set (VRShaders, Settings.txt line 17) they turn towards the head's position
// instead (the centre between the eyes, so both eyes and the shadows see the same tree): turning the head turns
// nothing, and walking past a tree turns it slowly, like a sprite in Daggerfall. Without it, DFU's way.
//
// Each sprite's four vertices sit at its centre; tangent.xy is its size, tangent.zw the corner (0 or 1).

#ifndef DFUVR_BILLBOARD_INCLUDED
#define DFUVR_BILLBOARD_INCLUDED

#include "UnityCG.cginc"

float4 _DFUVRHeadPos;

// Moves the vertex to its corner; returns the direction the sprite faces (towards the viewer, world space)
float3 DFUVR_BillboardCorner(inout float4 vertex, float4 tangent, float3 up)
{
    // DFU's (exactly as its shaders have it): back towards the camera, as far as turning about up goes
    float3 facing = UNITY_MATRIX_V._m02_m12_m22;
    if (_DFUVRHeadPos.w > 0.5)
    {
        float3 centre = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
        float3 toHead = _DFUVRHeadPos.xyz - centre;
        toHead -= up * dot(toHead, up);
        if (dot(toHead, toHead) > 1e-6) facing = normalize(toHead);
    }
    float3 rightVector = normalize(cross(facing, up));
    vertex.xyz += rightVector * (tangent.z - 0.5) * tangent.x;
    vertex.xyz += up * (tangent.w - 0.5) * tangent.y;
    return facing;
}

// In a ShadowCaster pass: drawing a light's shadow map, not the camera's depth texture (Unity draws that with
// the same pass, with no shadow bias and a perspective projection)
bool DFUVR_InShadowMap()
{
    #if defined(SHADOWS_CUBE)
        return true;
    #else
        return any(unity_LightShadowBias != 0) || UNITY_MATRIX_P._m33 == 1.0;
    #endif
}

#endif
