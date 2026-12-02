#ifndef HO_AC_SURFACE_SEMANTICS_INCLUDED
#define HO_AC_SURFACE_SEMANTICS_INCLUDED

#include "HoACSurfaceQuery.hlsl"

// Keep the ABI used by existing material writers. AC publishes the bindings before they execute.
StructuredBuffer<uint> _HoCharacterRegionMasks;
float _HoCharacterRegionMasksEnabled;

uint HoAC_SurfaceSemanticBits(uint identity)
{
    if (identity == 0u || identity > 65535u) return 0u;
    [branch] if (_HoCharacterRegionMasksEnabled > 0.5)
    {
        uint mask = _HoCharacterRegionMasks[identity];
        if (mask != 0u) return mask & 255u;
    }
    return 0u;
}

#endif
