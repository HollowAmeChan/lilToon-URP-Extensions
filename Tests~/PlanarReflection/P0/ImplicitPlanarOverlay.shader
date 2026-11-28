Shader "Hidden/Probe/ImplicitPlanarOverlay"
{
    Properties { _ProbeCapture("Capture", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            ZTest Equal
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ProbeCapture);
            SAMPLER(sampler_ProbeCapture);
            float4 Vert(float3 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            half4 Frag() : SV_Target
            {
                return half4(SAMPLE_TEXTURE2D(_ProbeCapture, sampler_ProbeCapture, float2(.5, .5)).rgb,0);
            }
            ENDHLSL
        }
    }
}
