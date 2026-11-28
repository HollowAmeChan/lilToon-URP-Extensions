Shader "Hidden/HoShadows/Debug"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_FLOAT(_HoShadowsDebugDepth);
            TEXTURE2D(_HoShadowsDebugMain);
            TEXTURE2D(_HoShadowsDebugCharacter);
            TEXTURE2D_ARRAY(_HoShadowsDebugAdditional);
            TEXTURE2D_ARRAY(_HoShadowsDebugRayTraced);

            // Mode, selected native array slice, ray-traced array slice, available inputs.
            float4 _HoShadowsDebugSettings;
            float4 _HoShadowsDebugTextureSize;

            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            half4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                const half4 unavailable = half4(0.42, 0.035, 0.31, 1.0);
                const half4 sky = half4(0.035, 0.035, 0.035, 1.0);
                const half4 nativeColor = half4(0.13, 0.43, 0.92, 1.0);
                const half4 localCharacter = half4(0.96, 0.44, 0.08, 1.0);
                const half4 rayTraced = half4(0.05, 0.82, 0.55, 1.0);

                int mode = (int)_HoShadowsDebugSettings.x;
                int additionalSlice = (int)_HoShadowsDebugSettings.y;
                int raySlice = (int)_HoShadowsDebugSettings.z;
                uint available = (uint)_HoShadowsDebugSettings.w;
                bool sourceView = mode == 2 || mode == 4 || mode == 6;
                UNITY_BRANCH if ((available & 1u) == 0u)
                    return unavailable;

                uint2 size = (uint2)_HoShadowsDebugTextureSize.xy;
                uint2 pixel = min((uint2)(positionCS.xy * _HoShadowsDebugTextureSize.zw * size), size - 1u);
                float depth = LOAD_TEXTURE2D(_HoShadowsDebugDepth, pixel).r;
                if (depth == UNITY_RAW_FAR_CLIP_VALUE)
                    return sky;

                UNITY_BRANCH if (raySlice >= 0)
                {
                    float4 ray = LOAD_TEXTURE2D_ARRAY(_HoShadowsDebugRayTraced, pixel, raySlice);
                    if (ray.g >= 0.5 && ray.b >= 1.0)
                        return sourceView ? rayTraced : half4(saturate(ray.rrr), 1.0);
                }

                UNITY_BRANCH if (additionalSlice >= 0)
                {
                    half visibility = saturate(LOAD_TEXTURE2D_ARRAY(_HoShadowsDebugAdditional, pixel, additionalSlice).r);
                    return sourceView ? nativeColor : half4(visibility.xxx, 1.0);
                }

                UNITY_BRANCH if ((available & 2u) == 0u)
                    return unavailable;
                half visibility = saturate(LOAD_TEXTURE2D(_HoShadowsDebugMain, pixel).r);
                half blend = 0.0;
                UNITY_BRANCH if ((available & 4u) != 0u)
                {
                    float4 character = LOAD_TEXTURE2D(_HoShadowsDebugCharacter, pixel);
                    if (character.b >= 1.0)
                    {
                        blend = saturate(character.g);
                        visibility = lerp(visibility, saturate(character.r), blend);
                    }
                }
                return sourceView ? lerp(nativeColor, localCharacter, blend) : half4(visibility.xxx, 1.0);
            }
            ENDHLSL
        }
    }
}
