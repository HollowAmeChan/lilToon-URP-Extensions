Shader "Hidden/Ho/PLR/Receiver"
{
    Properties
    {
        [HideInInspector] _BaseMap("Base Map", 2D) = "white" {}
        [HideInInspector] _BumpMap("Normal Map", 2D) = "bump" {}
        [HideInInspector] _PBRMap("Packed PBR Map", 2D) = "white" {}
        [HideInInspector] _MetallicGlossMap("Metallic Map", 2D) = "white" {}
        [HideInInspector] _ReflectanceTex("Reflectance Map", 2D) = "white" {}
        [HideInInspector] _SmoothnessTex("Smoothness Map", 2D) = "white" {}
        [HideInInspector] _AOMap("Occlusion Map", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+501" "RenderType" = "Transparent" }

        Pass
        {
            Name "PlanarReflection"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull Off
            ZWrite Off
            ZTest Equal
            Blend One One
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ReceiverVertex
            #pragma fragment ReceiverFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/BRDF.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

            TEXTURE2D(_HoPLRCapture);
            TEXTURE2D(_PBRMap); SAMPLER(sampler_PBRMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_ReflectanceTex); SAMPLER(sampler_ReflectanceTex);
            TEXTURE2D(_SmoothnessTex); SAMPLER(sampler_SmoothnessTex);
            TEXTURE2D(_AOMap); SAMPLER(sampler_AOMap);
            TEXTURE2D_X(_HoAOTexture);
            float _HoAOAvailable;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                float4 _PBRMap_ST;
                float4 _MetallicGlossMap_ST;
                float4 _ReflectanceTex_ST;
                float4 _SmoothnessTex_ST;
                float4 _AOMap_ST;
                half4 _BaseColor;
                float4 _HoPLRSurfacePBR;
                float4 _HoPLRSurfaceFlags;
                float4 _HoPLRSurfaceAO;
                float4x4 _HoPLRCaptureVP;
                float _HoPLRMaxMip;
                float4 _HoPLRPlanePosition;
                float4 _HoPLRPlaneRight;
                float4 _HoPLRPlaneUp;
                float4 _HoPLRPlaneForward;
                float4 _HoPLRInfluenceExtents;
                half4 _HoPLRReflectionTint;
                float4 _HoPLRReflectionResponse;
                float4 _HoPLRReflectionDistance;
                float _HoPLRCull;
                float _HoPLRProjectOnProbePlane;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ReceiverVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.uv;
                return output;
            }

            half3 GetReceiverOcclusion(half3 baked, float2 screenUV)
            {
                float source = _HoPLRSurfaceAO.x;
                bool useBaked = source > 0.5 && (source < 1.5 || source > 2.5);
                half3 occlusion = useBaked ? lerp(1.0h, saturate(baked), saturate(_HoPLRSurfaceAO.y)) : 1.0h;
                if (source <= 1.5)
                    return occlusion;

                occlusion = min(occlusion, GetScreenSpaceAmbientOcclusion(screenUV).indirectAmbientOcclusion);
                UNITY_BRANCH
                if (_HoPLRSurfaceFlags.w < 0.5 && _HoAOAvailable > 0.5 && _HoPLRSurfaceAO.z > 0.0)
                {
                    float2 aoUV = UnityStereoTransformScreenSpaceTex(screenUV);
                    half visibility = SAMPLE_TEXTURE2D_X(_HoAOTexture, sampler_LinearClamp, aoUV).r;
                    occlusion = min(occlusion, lerp(1.0h, visibility, saturate(_HoPLRSurfaceAO.z)));
                }
                return occlusion;
            }

            half4 ReceiverFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half faceSign = IS_FRONT_VFACE(face, 1.0h, -1.0h);
                if ((_HoPLRCull > 1.5 && faceSign < 0.0h) ||
                    (_HoPLRCull > 0.5 && _HoPLRCull < 1.5 && faceSign > 0.0h))
                    return 0;

                float3 planeOffset = input.positionWS - _HoPLRPlanePosition.xyz;
                float signedHeight = dot(planeOffset, _HoPLRPlaneUp.xyz);
                float3 planeLocal = abs(float3(dot(planeOffset, _HoPLRPlaneRight.xyz),
                    signedHeight, dot(planeOffset, _HoPLRPlaneForward.xyz)));
                float3 influence = planeLocal / max(_HoPLRInfluenceExtents.xyz, 0.0001);
                if (any(influence > 1.0))
                    return 0;
                half normalAlignment = abs(dot(NormalizeNormalPerPixel(input.normalWS), _HoPLRPlaneUp.xyz));
                half planeWeight = (1.0h - smoothstep(0.8h, 1.0h, influence.y)) *
                    smoothstep(0.7h, 0.95h, normalAlignment);
                if (planeWeight <= 0.0h)
                    return 0;

                float3 samplePosition = input.positionWS;
                UNITY_BRANCH
                if (_HoPLRProjectOnProbePlane > 0.5)
                {
                    float3 viewRay = GetWorldSpaceViewDir(input.positionWS);
                    float rayNormal = dot(viewRay, _HoPLRPlaneUp.xyz);
                    if (abs(rayNormal) > 0.0001)
                        samplePosition -= viewRay * (signedHeight / rayNormal);
                }
                float4 projected = mul(_HoPLRCaptureVP, float4(samplePosition, 1.0));
                if (projected.w <= 0.00001)
                    return 0;

                float2 captureUV = projected.xy / projected.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
                captureUV.y = 1.0 - captureUV.y;
#endif
                if (_HoPLRReflectionResponse.w > 0.5)
                    captureUV.y = 1.0 - captureUV.y;
                if (any(captureUV < 0.0) || any(captureUV > 1.0))
                    return 0;

                half metallic, reflectance, smoothness;
                half3 bakedAO;
                UNITY_BRANCH
                if (_HoPLRSurfaceFlags.x > 0.5)
                {
                    half4 packed = SAMPLE_TEXTURE2D(_PBRMap, sampler_PBRMap, TRANSFORM_TEX(input.uv, _PBRMap));
                    metallic = packed.r;
                    reflectance = packed.g;
                    bakedAO = packed.bbb;
                    smoothness = packed.a;
                }
                else
                {
                    metallic = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap,
                        TRANSFORM_TEX(input.uv, _MetallicGlossMap)).r;
                    reflectance = SAMPLE_TEXTURE2D(_ReflectanceTex, sampler_ReflectanceTex,
                        TRANSFORM_TEX(input.uv, _ReflectanceTex)).r;
                    bakedAO = SAMPLE_TEXTURE2D(_AOMap, sampler_AOMap, TRANSFORM_TEX(input.uv, _AOMap)).rgb;
                    smoothness = SAMPLE_TEXTURE2D(_SmoothnessTex, sampler_SmoothnessTex,
                        TRANSFORM_TEX(input.uv, _SmoothnessTex)).r;
                }

                metallic = saturate(metallic * _HoPLRSurfacePBR.x);
                reflectance = saturate(reflectance * _HoPLRSurfacePBR.y);
                smoothness = saturate(smoothness * _HoPLRSurfacePBR.z);
                half minimum = saturate(_HoPLRReflectionResponse.y);
                half smoothnessWeight = minimum >= 1.0h ? step(1.0h, smoothness)
                    : saturate((smoothness - minimum) / (1.0h - minimum));

                float2 distanceToEdge = min(captureUV, 1.0 - captureUV);
                half edgeWeight = _HoPLRReflectionResponse.z > 0.0
                    ? saturate(min(distanceToEdge.x, distanceToEdge.y) * _HoPLRReflectionResponse.z) : 1.0h;
                half distanceWeight = 1.0h;
                if (_HoPLRReflectionDistance.y > _HoPLRReflectionDistance.x)
                {
                    float distanceToCamera = distance(_WorldSpaceCameraPos, input.positionWS);
                    distanceWeight = 1.0 - smoothstep(_HoPLRReflectionDistance.x, _HoPLRReflectionDistance.y, distanceToCamera);
                }

                half weight = saturate(_HoPLRReflectionResponse.x * _HoPLRReflectionTint.a
                    * smoothnessWeight * edgeWeight * distanceWeight) * planeWeight;
                if (weight <= 0.0h)
                    return 0;

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(input.uv, _BaseMap)).rgb * _BaseColor.rgb;
                half3 normalWS = input.normalWS;
                UNITY_BRANCH
                if (_HoPLRSurfaceFlags.y > 0.5)
                {
                    half4 packedNormal = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, TRANSFORM_TEX(input.uv, _BumpMap));
#if BUMP_SCALE_NOT_SUPPORTED
                    half3 normalTS = UnpackNormal(packedNormal);
#else
                    half3 normalTS = UnpackNormalScale(packedNormal, _HoPLRSurfacePBR.w);
#endif
                    half3 bitangent = input.tangentWS.w * cross(normalWS, input.tangentWS.xyz);
                    normalWS = TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, normalWS));
                }
                normalWS = NormalizeNormalPerPixel(normalWS) * (_HoPLRSurfaceFlags.z > 0.5 ? faceSign : 1.0h);

                half alpha = 1.0h;
                half oneMinusReflectivity = (1.0h - reflectance) * (1.0h - metallic);
                half3 specular = lerp(reflectance.xxx, albedo, metallic);
                BRDFData brdf;
                InitializeBRDFDataDirect(albedo, albedo * oneMinusReflectivity, specular,
                    1.0h - oneMinusReflectivity, oneMinusReflectivity, smoothness, alpha, brdf);
                half fresnel = Pow4(1.0h - saturate(dot(normalWS, GetWorldSpaceNormalizeViewDir(input.positionWS))));
                float mip = brdf.perceptualRoughness * _HoPLRMaxMip;
                half3 radiance = SAMPLE_TEXTURE2D_LOD(_HoPLRCapture, sampler_LinearClamp, captureUV, mip).rgb;
                half3 occlusion = GetReceiverOcclusion(bakedAO, GetNormalizedScreenSpaceUV(input.positionCS));
                half3 contribution = radiance * _HoPLRReflectionTint.rgb * weight * _HoPLRSurfaceAO.w *
                    EnvironmentBRDFSpecular(brdf, fresnel) * occlusion;

                half fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), 0.0h);
                return half4(MixFogColor(contribution, half3(0.0h, 0.0h, 0.0h), fogCoord), 0.0h);
            }
            ENDHLSL
        }
    }
}
