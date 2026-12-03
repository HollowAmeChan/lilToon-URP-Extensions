using System;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>Owns the material qualifier passes used by Region Mask compositing.</summary>
    internal sealed class HoRegionMaskMaterialSemantics : IDisposable
    {
        private readonly HoRegionMaskSemanticCapturePass capture = new();
        private readonly HoRegionMaskCorrelatedSemanticPass correlated = new();
        private ScriptableRenderer settingsRenderer;
        private HoGeometryBufferRendererFeature geometry;
        private static bool warnedAttachmentCapacity;

#if UNITY_EDITOR
        internal void PrepareWriters(Camera camera)
        {
            if (camera == null)
                return;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 &&
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12)
                return;

            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline == null)
                return;

            var renderer = camera.cameraType != CameraType.SceneView &&
                camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData)
                ? cameraData.scriptableRenderer
                : pipeline.scriptableRenderer;
            var settings = ResolveSettings(renderer);
            if (settings != null && settings.enabled && settings.enableSemanticLanes && settings.enableCorrelatedSemantics)
                correlated.PrepareWriterVariants(settings, camera);
        }
#endif

        internal void Enqueue(ScriptableRenderer renderer, Camera camera)
        {
            var settings = ResolveSettings(renderer);
            if (settings == null || !settings.enabled || !settings.enableSemanticLanes)
            {
                capture.ReleaseCompatibilityResources();
                HoRegionMaskSemanticPrecisionDiagnostics.Publish(camera, 0, "Surface semantics disabled");
                return;
            }

            if (SystemInfo.supportedRenderTargetCount < HoRegionMaskSemanticShaderConstants.SemanticAttachmentCount)
            {
                capture.ReleaseCompatibilityResources();
                if (!warnedAttachmentCapacity)
                {
                    warnedAttachmentCapacity = true;
                    Debug.LogWarning("[Ho Region Mask] 材质限定需要五个 MRT，当前平台使用物体覆盖率。");
                }

                HoRegionMaskSemanticPrecisionDiagnostics.Publish(camera, 0, "Semantic attachment capacity unsupported");
                return;
            }

            var queue = new RenderQueueRange
            {
                lowerBound = settings.minRenderQueue,
                upperBound = Mathf.Max(settings.minRenderQueue, settings.maxRenderQueue)
            };
            var filtering = new FilteringSettings(queue, settings.layerMask.value);
            capture.Setup(settings, filtering);
            HoDebugPerformanceRegistry.EnqueuePass(renderer, camera, capture, HoObjectBufferDebugViewInfo.Performance);
            if (settings.enableCorrelatedSemantics)
            {
                correlated.Setup(settings, filtering, camera);
                HoDebugPerformanceRegistry.EnqueuePass(renderer, camera, correlated, HoObjectBufferDebugViewInfo.Performance);
            }
            else
            {
                HoRegionMaskSemanticPrecisionDiagnostics.Publish(camera, 0, "Correlated semantics disabled");
            }
        }

        private HoSurfaceBufferSettings ResolveSettings(ScriptableRenderer renderer)
        {
            if (renderer == null)
                return null;
            if (!ReferenceEquals(renderer, settingsRenderer))
            {
                settingsRenderer = renderer;
                geometry = FindGeometryFeature(renderer);
            }

            return geometry != null && geometry.isActive ? geometry.SurfaceSettings : null;
        }

        private static HoGeometryBufferRendererFeature FindGeometryFeature(ScriptableRenderer renderer)
        {
            // Read the existing serialized material settings on this renderer. Never create another renderer
            // to inspect its data, as camera stacks can select different renderer slots.
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline == null)
                return null;

            var renderers = pipeline.renderers;
            var data = pipeline.rendererDataList;
            int count = Mathf.Min(renderers.Length, data.Length);
            for (int i = 0; i < count; i++)
            {
                if (!ReferenceEquals(renderers[i], renderer) || data[i] == null)
                    continue;

                foreach (var feature in data[i].rendererFeatures)
                {
                    if (feature is HoGeometryBufferRendererFeature geometryFeature)
                        return geometryFeature;
                }
                break;
            }

            return null;
        }

        public void Dispose()
        {
            capture.Dispose();
            correlated.Dispose();
        }
    }
}
