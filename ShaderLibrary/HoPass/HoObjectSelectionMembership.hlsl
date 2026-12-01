#ifndef HO_OBJECT_SELECTION_MEMBERSHIP_INCLUDED
#define HO_OBJECT_SELECTION_MEMBERSHIP_INCLUDED

// A pair (offset, count) per palette row, followed by sorted selection IDs.
StructuredBuffer<uint> _HoOBSelectionMembership;
float _HoOBSelectionMembershipCount;

uint2 HoOBMembershipRange(uint row)
{
    if (row >= (uint)_HoOBSelectionMembershipCount)
        return 0u;
    return uint2(_HoOBSelectionMembership[row * 2u], _HoOBSelectionMembership[row * 2u + 1u]);
}

bool HoOBMembershipContains(uint2 range, uint selectionId)
{
    uint first = range.x, last = first + range.y;
    [loop] while (first < last)
    {
        uint middle = first + ((last - first) >> 1u);
        uint candidate = _HoOBSelectionMembership[middle];
        if (candidate == selectionId) return true;
        if (candidate < selectionId) first = middle + 1u;
        else last = middle;
    }
    return false;
}

#endif
