#ifndef HO_CHARACTER_REGION_MASKS_INCLUDED
#define HO_CHARACTER_REGION_MASKS_INCLUDED

#include "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/AttributeComposite/Shaders/HoACSurfaceSemantics.hlsl"

uint HoCharacterRegionMask(uint identity)
{
    return HoAC_SurfaceSemanticBits(identity);
}

#endif
