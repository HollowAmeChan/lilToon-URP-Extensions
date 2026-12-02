#ifndef HO_SURFACE_NUMERIC_PACKING_INCLUDED
#define HO_SURFACE_NUMERIC_PACKING_INCLUDED

#include "HoSurfaceBufferCommon.hlsl"

// Unified numeric layout: R = reflectance, GB = owner, A = opaque device depth.
float _HoUnifiedSurfacePacking;

float HoSurfaceNumericDeviceDepth(float4 texel)
{
    return _HoUnifiedSurfacePacking > 0.5 ? texel.a : texel.r;
}

uint HoSurfaceNumericOwner(float4 texel)
{
    return HoSurfaceOwnerDecode(_HoUnifiedSurfacePacking > 0.5 ? texel.gb : texel.rg);
}

float4 HoSurfaceNumericReflection(float4 texel)
{
    return _HoUnifiedSurfacePacking > 0.5 ? float4(texel.r, 0.0, 0.0, 0.0) : texel;
}

#endif
