Shader "Hidden/Probe/ImplicitPlanarBase"
{
    Properties { _ProbeCapture("Capture", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ProbeCapture);
            SAMPLER(sampler_ProbeCapture);
            float4 Vert(float3 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            half4 Frag() : SV_Target
            {
                return half4(.1,.1,.1,1);
            }
            ENDHLSL
        }
    }
}
