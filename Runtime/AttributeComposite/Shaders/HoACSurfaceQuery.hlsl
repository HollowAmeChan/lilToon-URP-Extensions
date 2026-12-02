#ifndef HO_AC_SURFACE_QUERY_INCLUDED
#define HO_AC_SURFACE_QUERY_INCLUDED

#include "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/ObjectBuffer/Shaders/HoObjectBufferPalette.hlsl"

StructuredBuffer<uint> _HoACRegionMembership;
float4 _HoACRegionInfo; // selection count, surface row count, semantic mappings active, reserved

uint HoAC_SurfaceScope(uint identity)
{
    return HoObjectBufferGroupId(identity);
}

bool HoAC_HasNamedSelection(uint selection)
{
    return selection != 0u && selection <= (uint)_HoACRegionInfo.x;
}

uint2 HoAC_SelectionRange(uint identity)
{
    if (identity < 256u || identity > 65535u || _HoACRegionInfo.y < 1.0) return 0u;
    HoObjectGroupData scope = _HoObjectBufferGroups[HoAC_SurfaceScope(identity)];
    uint slot = HoObjectBufferSlotId(identity);
    uint row = scope.rowBase + slot;
    if (slot >= scope.slotCount || row >= (uint)_HoACRegionInfo.y) return 0u;
    uint baseIndex = row * 2u;
    return uint2(_HoACRegionMembership[baseIndex], _HoACRegionMembership[baseIndex + 1u]);
}

bool HoAC_IdentityInSelection(uint identity, uint selection)
{
    if (!HoAC_HasNamedSelection(selection)) return false;
    uint2 range = HoAC_SelectionRange(identity);
    uint first = range.x, last = first + range.y;
    [loop] while (first < last)
    {
        uint middle = first + ((last - first) >> 1u);
        uint candidate = _HoACRegionMembership[middle];
        if (candidate == selection) return true;
        if (candidate < selection) first = middle + 1u;
        else last = middle;
    }
    return false;
}

bool HoAC_MatchesSurface(uint identity, float4 query)
{
    if (identity == 0u || query.w < 0.5 || _HoACRegionInfo.y < 1.0) return false;
    uint kind = (uint)round(query.x), value = (uint)round(query.y);
    if (kind == 2u) return HoAC_SurfaceScope(identity) == value;
    if (kind == 3u) return identity == value;
    return kind == 7u && HoAC_IdentityInSelection(identity, value);
}

#endif
