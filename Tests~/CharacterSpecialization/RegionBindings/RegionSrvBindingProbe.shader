Shader "Hidden/Ho/Tests/RegionSrvBindingProbe"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"
            StructuredBuffer<uint> _HoCharacterRegionMasks;
            float _HoCharacterRegionMasksEnabled;
            float4 Frag(v2f_img input) : SV_Target
            {
                // Intentionally unconditional. A disabled semantic gate still needs a valid D3D12 SRV.
                uint word = _HoCharacterRegionMasks[0];
                return float4(word == 0u ? 0.25 : 0.75,
                    _HoCharacterRegionMasksEnabled < 0.5 ? 0.25 : 0.75, 0.5, 1.0);
            }
            ENDHLSL
        }
    }
}
