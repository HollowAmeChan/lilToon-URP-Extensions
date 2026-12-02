using System.Collections.Generic;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    internal sealed partial class HoGeometryBufferPass
    {
        private const GraphicsFormat PackedFormat = GraphicsFormat.R32G32B32A32_SFloat;
        private static readonly List<ShaderTagId> UnifiedTags = new() { new ShaderTagId("HoGeometrySurfaceUnified") };
        private static readonly List<ShaderTagId> CoverageTags = new() { new ShaderTagId("HoGeometryCoverage") };
        private static readonly Color[] UnifiedClearColors = new Color[7];
        private static readonly ProfilingSampler UnifiedSampler = HoDebugPerformanceRegistry.GetSampler("Ho GB Unified Opaque");

        private bool TryRecordUnifiedOpaque(RenderGraph graph, ContextContainer frame, UniversalCameraData camera,
            UniversalLightData lightData, UniversalRenderingData renderingData, int geometrySamples,
            TextureHandle geometryColor, TextureHandle geometryDepth)
        {
            HoSurfaceBufferSettings surface = surfaceSettings;
            var descriptor = camera.cameraTargetDescriptor;
            if (camera.camera == null || camera.renderType != CameraRenderType.Base || !SystemInfo.usesReversedZBuffer
                || surface?.enabled != true || surface.passEvent != settings.passEvent
                || surface.minRenderQueue != settings.minRenderQueue || surface.layerMask.value != settings.layerMask.value
                || surface.maxRenderQueue != (int)RenderQueue.GeometryLast || settings.maxRenderQueue < surface.maxRenderQueue
                || settings.renderScale != HoGeometryBufferRenderScale.Full || geometrySamples != 1 || descriptor.msaaSamples != 1
                || camera.xr.enabled || descriptor.dimension != TextureDimension.Tex2D || descriptor.volumeDepth != 1
                || descriptor.useDynamicScale || descriptor.useDynamicScaleExplicit || camera.camera.rect != new Rect(0, 0, 1, 1)
                || SystemInfo.supportedRenderTargetCount < UnifiedClearColors.Length
                || !SystemInfo.IsFormatSupported(PackedFormat, GraphicsFormatUsage.Render)
                || !SystemInfo.IsFormatSupported(PackedFormat, GraphicsFormatUsage.Sample)
                || HoSurfaceBufferFormatUtility.GetEmissionGraphicsFormat() == GraphicsFormat.None)
                return false;

            var demand = HoAttributeCompositeConsumerRegistry.Freeze(camera.camera);
            if (!surface.alwaysProduce && demand?.NeedsMaterialSurface != true)
                return false;

            var resource = frame.GetOrCreate<HoSurfaceBufferRenderGraphResources>();
            resource.unifiedOpaque = true;
            resource.colorTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor,
                HoSurfaceBufferFormatUtility.GetColorGraphicsFormat(), HoSurfaceBufferShaderConstants.ColorTextureName);
            resource.normalTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor,
                HoSurfaceBufferFormatUtility.GetNormalGraphicsFormat(demand?.NeedsHighPrecisionSurfaceNormal == true),
                HoSurfaceBufferShaderConstants.NormalTextureName);
            resource.materialTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor,
                HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.MaterialTextureName);
            resource.reflectionTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor, PackedFormat, "_HoUnifiedSurfaceData");
            resource.ownerTexture = resource.reflectionTexture;
            resource.depthTexture = resource.reflectionTexture;
            resource.classificationTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor,
                HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.ClassificationTextureName);
            resource.emissionTexture = HoSurfaceBufferPass.CreateTexture(graph, descriptor,
                HoSurfaceBufferFormatUtility.GetEmissionGraphicsFormat(), HoSurfaceBufferShaderConstants.EmissionTextureName);

            var range = new RenderQueueRange { lowerBound = surface.minRenderQueue, upperBound = surface.maxRenderQueue };
            var filter = new FilteringSettings(range, surface.layerMask.value);
            var drawing = RenderingUtils.CreateDrawingSettings(UnifiedTags, renderingData, camera, lightData,
                SortingCriteria.CommonOpaque);

            using var builder = graph.AddRasterRenderPass<PassData>("Ho GB Unified Opaque", out var data, UnifiedSampler);
            data.geometryRendererList = graph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filter));
            builder.UseRendererList(data.geometryRendererList);

            builder.SetRenderAttachment(resource.colorTexture, 0, AccessFlags.Write);
            builder.SetRenderAttachment(resource.normalTexture, 1, AccessFlags.Write);
            builder.SetRenderAttachment(resource.materialTexture, 2, AccessFlags.Write);
            builder.SetRenderAttachment(resource.reflectionTexture, 3, AccessFlags.Write);
            builder.SetRenderAttachment(resource.classificationTexture, 4, AccessFlags.Write);
            builder.SetRenderAttachment(resource.emissionTexture, 5, AccessFlags.Write);
            builder.SetRenderAttachment(geometryColor, 6, AccessFlags.Write);
            builder.SetRenderAttachmentDepth(geometryDepth, AccessFlags.Write);

            builder.SetGlobalTextureAfterPass(resource.colorTexture, HoSurfaceBufferShaderConstants.ColorTextureId);
            builder.SetGlobalTextureAfterPass(resource.normalTexture, HoSurfaceBufferShaderConstants.NormalTextureId);
            builder.SetGlobalTextureAfterPass(resource.materialTexture, HoSurfaceBufferShaderConstants.MaterialTextureId);
            builder.SetGlobalTextureAfterPass(resource.reflectionTexture, HoSurfaceBufferShaderConstants.ReflectionTextureId);
            builder.SetGlobalTextureAfterPass(resource.ownerTexture, HoSurfaceBufferShaderConstants.OwnerTextureId);
            builder.SetGlobalTextureAfterPass(resource.depthTexture, HoSurfaceBufferShaderConstants.DepthTextureId);
            builder.SetGlobalTextureAfterPass(resource.classificationTexture, HoSurfaceBufferShaderConstants.ClassificationTextureId);
            builder.SetGlobalTextureAfterPass(resource.emissionTexture, HoSurfaceBufferShaderConstants.EmissionTextureId);
            builder.SetGlobalTextureAfterPass(geometryColor, HoGeometryBufferShaderConstants.NormalDepthTextureId);
            builder.SetGlobalTextureAfterPass(geometryDepth, HoGeometryBufferShaderConstants.DepthTextureId);

            builder.AllowGlobalStateModification(true);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
            {
                context.cmd.ClearRenderTarget(RTClearFlags.All, UnifiedClearColors, 1.0f, 0);
                context.cmd.DrawRendererList(pass.geometryRendererList);
                context.cmd.SetGlobalFloat(HoGeometryBufferShaderConstants.ValidId, 1.0f);
                context.cmd.SetGlobalFloat(HoGeometryBufferShaderConstants.CoverageTextureValidId, 0.0f);
                context.cmd.SetGlobalFloat(HoSurfaceBufferShaderConstants.ActiveId, 1.0f);
                context.cmd.SetGlobalFloat(HoSurfaceBufferShaderConstants.UnifiedPackingId, 1.0f);
            });
            return true;
        }

        private static void RecordAuthoredGeometryCoverage(RenderGraph graph, RendererListParams parameters,
            TextureHandle color, TextureHandle depth)
        {
            // Material opt-in is set at authoring/migration before culling. The list
            // selects only that pass and writes only geometry, including in early queues.
            using var builder = graph.AddRasterRenderPass<OutlineNormalDepthPassData>(
                "Ho GB Authored Geometry Coverage", out var pass, ProfilingSampler);
            pass.rendererList = graph.CreateRendererList(parameters);
            builder.UseRendererList(pass.rendererList);
            builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
            builder.SetRenderAttachmentDepth(depth, AccessFlags.ReadWrite);
            builder.SetGlobalTextureAfterPass(color, HoGeometryBufferShaderConstants.NormalDepthTextureId);
            builder.SetGlobalTextureAfterPass(depth, HoGeometryBufferShaderConstants.DepthTextureId);
            builder.SetRenderFunc(static (OutlineNormalDepthPassData data, RasterGraphContext context) =>
                context.cmd.DrawRendererList(data.rendererList));
        }
    }
}
