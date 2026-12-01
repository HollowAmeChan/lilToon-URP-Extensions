#ifndef HO_CHARACTER_REFERENCE_FRAME_INCLUDED
#define HO_CHARACTER_REFERENCE_FRAME_INCLUDED
// Matches HoReferenceFrameData: 64 bytes. Row 0 and unavailable frames are invalid.
struct HoCharacterObjectFrame { float4 originValid; float4 forward; float4 right; float4 up; };
StructuredBuffer<HoCharacterObjectFrame> _HoCharacterReferenceFrames;
StructuredBuffer<uint> _HoCharacterIdentityFrameSlots;
uint _HoCharacterReferenceFrameCount;
float4 _HoCharacterObserverPosition;

bool HoCharacterIdentityFrameValid(uint identityId)
{
    if(identityId == 0u || identityId >= 65536u)return false;
    uint slot = _HoCharacterIdentityFrameSlots[identityId];
    return slot > 0u && slot < _HoCharacterReferenceFrameCount && _HoCharacterReferenceFrames[slot].originValid.w > 0.5;
}
float2 HoCharacterObjectViewAngles(uint identityId, float3 observerPosition)
{
    if (!HoCharacterIdentityFrameValid(identityId)) return 0.0;
    HoCharacterObjectFrame frame = _HoCharacterReferenceFrames[_HoCharacterIdentityFrameSlots[identityId]];
    if (frame.originValid.w < 0.5) return 0.0;
    float3 direction = observerPosition - frame.originValid.xyz;
    if (dot(direction, direction) < 1e-8) return 0.0;
    direction = normalize(direction);
    float forward = dot(direction, frame.forward.xyz);
    // Preserve the existing eye consumer's atan2 convention (including orthographic views).
    return float2(atan2(dot(direction, frame.right.xyz), forward),
        atan2(dot(direction, frame.up.xyz), forward)) * 57.29577951308232;
}
#endif
