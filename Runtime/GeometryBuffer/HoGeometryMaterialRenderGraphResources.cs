using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    // Render Graph resources published by the authored Geometry Buffer material draw.
    internal sealed class HoGeometryMaterialRenderGraphResources : ContextItem
    {
        public TextureHandle colorTexture;
        public TextureHandle emissionTexture;
        public TextureHandle depthTexture;
        public TextureHandle normalTexture;
        public TextureHandle materialTexture;
        public TextureHandle reflectionTexture;
        public TextureHandle classificationTexture;
        public TextureHandle ownerTexture;

        public bool HasRequiredTextures => colorTexture.IsValid() && emissionTexture.IsValid()
            && normalTexture.IsValid() && materialTexture.IsValid() && reflectionTexture.IsValid()
            && classificationTexture.IsValid() && ownerTexture.IsValid() && depthTexture.IsValid();

        public override void Reset()
        {
            colorTexture = default;
            emissionTexture = default;
            depthTexture = default;
            normalTexture = default;
            materialTexture = default;
            reflectionTexture = default;
            classificationTexture = default;
            ownerTexture = default;
        }

        internal static void ResetGlobalState()
        {
            Shader.SetGlobalFloat(HoSurfaceBufferShaderConstants.ActiveId, 0.0f);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ColorTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.EmissionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.DepthTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.NormalTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.MaterialTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ReflectionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ClassificationTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.OwnerTextureId, Texture2D.blackTexture);
        }
        internal static TextureHandle CreateTexture(RenderGraph renderGraph, RenderTextureDescriptor cameraTextureDescriptor, GraphicsFormat format, string name)
        {
            TextureDesc descriptor = new TextureDesc(cameraTextureDescriptor.width, cameraTextureDescriptor.height)
            {
                name = name,
                format = format,
                dimension = cameraTextureDescriptor.dimension,
                slices = cameraTextureDescriptor.volumeDepth,
                depthBufferBits = 0,
                // 数值图单采样：材质值属于最近的那个面（SB 架构 §1.2），MSAA resolve 会把两个面平均掉。
                msaaSamples = MSAASamples.None,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                bindTextureMS = false,
                useDynamicScale = cameraTextureDescriptor.useDynamicScale,
                useDynamicScaleExplicit = cameraTextureDescriptor.useDynamicScaleExplicit,
                vrUsage = cameraTextureDescriptor.vrUsage
            };
            return renderGraph.CreateTexture(descriptor);
        }

    }
}
