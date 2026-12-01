#ifndef HO_CHARACTER_REGION_MASKS_INCLUDED
#define HO_CHARACTER_REGION_MASKS_INCLUDED

#include "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/ObjectBuffer/Shaders/HoObjectBufferPalette.hlsl"

StructuredBuffer<uint> _HoCharacterRegionMasks;
float _HoCharacterRegionMasksEnabled;

uint HoCharacterRegionMask(uint identity)
{
    if (identity == 0u) return 0u;
    if (_HoCharacterRegionMasksEnabled > 0.5)
    {
        uint mask = _HoCharacterRegionMasks[identity];
        if (mask != 0u) return mask & 255u;
    }
    return HoObjectBufferLoadPart(identity).tags;
}

#endif
