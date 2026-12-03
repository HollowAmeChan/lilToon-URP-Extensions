#ifndef HO_SURFACE_NUMERIC_PACKING_INCLUDED
#define HO_SURFACE_NUMERIC_PACKING_INCLUDED

#include "HoSurfaceBufferCommon.hlsl"

// Unified numeric layout: R = reflectance, GB = owner, A = opaque device depth.
float HoSurfaceNumericDeviceDepth(float4 texel)
{
    return texel.a;
}

uint HoSurfaceNumericOwner(float4 texel)
{
    return HoSurfaceOwnerDecode(texel.gb);
}

float4 HoSurfaceNumericReflection(float4 texel)
{
    return float4(texel.r, 0.0, 0.0, 0.0);
}

#endif
