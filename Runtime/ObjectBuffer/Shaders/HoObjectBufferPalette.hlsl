#ifndef LIL_HO_OBJECT_BUFFER_PALETTE_INCLUDED
#define LIL_HO_OBJECT_BUFFER_PALETTE_INCLUDED

#include "../../../ShaderLibrary/HoPass/HoObjectSelectionMembership.hlsl"

// palette 访问层。结构布局必须与 Runtime/ObjectBuffer/HoObjectBufferPaletteData.cs 逐字段一致。
// 规则（OB 架构 §5.3）：像素里只有索引、属性永远在表里；越界一律回 unknown 行，
// **绝不 clamp 行号**（rowBase + slot 越界会落到别的角色的行上，读出来看着合法其实是错的）。

// AC 材质语义的固定通道位。场景中的具名选区使用独立的成员表。
#define HO_OBJECT_TAG_CHARACTER_FULL  1u
#define HO_OBJECT_TAG_FACE            2u
#define HO_OBJECT_TAG_FRONT_HAIR      4u
#define HO_OBJECT_TAG_EYE             8u
#define HO_OBJECT_TAG_EYE_REVEAL_AREA 16u
#define HO_OBJECT_TAG_ACCESSORY       32u
#define HO_OBJECT_TAG_BODY            64u
#define HO_OBJECT_TAG_RESERVED        128u

struct HoObjectPartData
{
    uint partId;            // 登记范围 8 位 + 表面槽位 8 位
    uint nameHash;
    uint tags;              // 保留字段，AC 在独立缓冲区发布表面语义
    uint reserved;
    float thickness;
    float curvature;
    float transmittance;
    float roughness;
    float metallic;
    float reflectance;
    float plrStrength;
    uint materialClass;
    float4 displayColor;
};                          // 64 B

struct HoObjectGroupData
{
    uint rowBase;
    uint slotCount;
    uint tags;
    uint reserved;
};                          // 16 B

struct HoObjectSelectionData
{
    uint selectionId;
    uint nameHash;
    uint tags;
    uint reserved;
    float4 displayColor;
};                          // 32 B

// 部件行表（OB 架构里叫"条目表"）：名字与注册表上传时用的全局名保持一致。
StructuredBuffer<HoObjectPartData> _HoObjectBufferEntries;
StructuredBuffer<HoObjectGroupData> _HoObjectBufferGroups;
StructuredBuffer<HoObjectSelectionData> _HoObjectBufferSelections;
float _HoObjectBufferPartCount;
float _HoObjectBufferSelectionCount;
float _HoObjectBufferSelectionLayerCount;

uint HoObjectBufferGroupId(uint partId)
{
    return partId >> 8;
}

uint HoObjectBufferSlotId(uint partId)
{
    return partId & 0xFFu;
}

// ID 是整数身份：比较一律在整数上做，绝不在插值/滤波后的值上做（OB 架构 §6 第 1 条）。
uint HoObjectBufferDecodeId(float encoded)
{
    return (uint)round(saturate(encoded) * 255.0);
}

uint HoObjectBufferDecodeIdExact(float2 encoded)
{
    return (HoObjectBufferDecodeId(encoded.x) << 8) | HoObjectBufferDecodeId(encoded.y);
}

HoObjectPartData HoObjectBufferLoadPartByRow(uint row)
{
    uint count = (uint)max(0.0, _HoObjectBufferPartCount);
    if (count == 0u || row >= count)
    {
        row = 0u;   // unknown 行：显示色是洋红，让"未注册"看得见
    }

    return _HoObjectBufferEntries[row];
}

HoObjectPartData HoObjectBufferLoadPart(uint partId)
{
    if (partId == 0u)
    {
        return HoObjectBufferLoadPartByRow(0u);
    }

    uint groupId = HoObjectBufferGroupId(partId);
    uint slotId = HoObjectBufferSlotId(partId);
    if (groupId == 0u || groupId >= 256u)
    {
        return HoObjectBufferLoadPartByRow(0u);
    }

    HoObjectGroupData group = _HoObjectBufferGroups[groupId];
    if (slotId >= group.slotCount)
    {
        return HoObjectBufferLoadPartByRow(0u);
    }

    return HoObjectBufferLoadPartByRow(group.rowBase + slotId);
}

HoObjectSelectionData HoObjectBufferLoadSelection(uint selectionId)
{
    uint count = (uint)max(0.0, _HoObjectBufferSelectionCount);
    if (selectionId > count)
    {
        selectionId = 0u;   // 0 = 无选择
    }

    return _HoObjectBufferSelections[selectionId];
}


uint2 HoObjectBufferSelectionRange(uint identity)
{
    if (identity < 256u || identity > 65535u || _HoOBSelectionMembershipCount < 1.0)
        return 0u;

    HoObjectGroupData group = _HoObjectBufferGroups[HoObjectBufferGroupId(identity)];
    uint slot = HoObjectBufferSlotId(identity);
    return slot < group.slotCount ? HoOBMembershipRange(group.rowBase + slot) : uint2(0u, 0u);
}

float3 HoSelectionMembershipColor(StructuredBuffer<uint> membership, uint2 range, out bool selected)
{
    float3 color = 0.0;
    uint count = 0u;
    [loop] for (uint i = 0u; i < range.y; ++i)
    {
        HoObjectSelectionData entry = HoObjectBufferLoadSelection(membership[range.x + i]);
        if (entry.reserved != 0u) continue;
        color += entry.displayColor.rgb;
        count += 1u;
    }

    selected = count != 0u;
    return color / max(1u, count);
}

float3 HoObjectBufferSelectionColor(uint identity, out bool selected)
{
    return HoSelectionMembershipColor(_HoOBSelectionMembership, HoObjectBufferSelectionRange(identity), selected);
}
// 同组判断退化成一次高字节比较（OB 架构 §5.1）。热路径不该为隔离判断查表。
bool HoObjectBufferIsSameGroup(uint partIdA, uint partIdB)
{
    return partIdA != 0u && partIdB != 0u && HoObjectBufferGroupId(partIdA) == HoObjectBufferGroupId(partIdB);
}

#endif
