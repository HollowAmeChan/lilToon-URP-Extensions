#pragma warning disable CS0618

using System;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    /// <summary>Owns the separate material surface draws and supplies authored data to Region Mask.</summary>
    internal sealed class HoGeometryBufferSurface : IDisposable
    {
        private readonly HoGeometryBufferRendererFeature owner;
        private readonly HoSurfaceBufferSettings runtimeSettings = new HoSurfaceBufferSettings();
        private readonly HoSurfaceBufferPass pass;
        private readonly HoSurfaceBufferSemanticPass semanticPass;
        private readonly HoSurfaceBufferCorrelatedSemanticPass correlatedPass;
        private readonly HoSurfaceBufferDebugPass debugPass;
        private Material debugMaterial;
        private Shader debugShader;
        private bool warnedMissingDebugShader;
        private static bool warnedMrtCapacity;
        private static bool warnedSemanticMrtCapacity;

        private bool wasEnqueued;

        internal HoGeometryBufferSurface(HoGeometryBufferRendererFeature owner)
        {
            this.owner = owner;
            HoAttributeCompositeConsumerRegistry.EnsureInitialized();
            pass = new HoSurfaceBufferPass();
            semanticPass = new HoSurfaceBufferSemanticPass();
            correlatedPass = new HoSurfaceBufferCorrelatedSemanticPass();
            debugPass = new HoSurfaceBufferDebugPass();
#if UNITY_EDITOR
            PrepareCorrelatedWriters(null);
#endif
        }

        internal void SetupRenderPasses(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            if (wasEnqueued && debugMaterial != null && WantsDebugView(runtimeSettings, renderingData.cameraData.cameraType))
                debugPass.Setup(runtimeSettings, debugMaterial, renderer.cameraColorTargetHandle);
        }

        internal void ResetCameraState(Camera camera)
        {
            if (!wasEnqueued && owner.SurfaceSettings?.enabled != true)
                return;

            ResetOutputGlobals();
#if UNITY_EDITOR
            // Culling snapshots the material shader pass availability.
            PrepareCorrelatedWriters(camera);
#endif
        }

#if UNITY_EDITOR
        private void PrepareCorrelatedWriters(Camera camera)
        {
            HoSurfaceBufferSettings settings = owner.SurfaceSettings;
            if (owner.isActive && settings != null && settings.enabled && settings.enableSemanticLanes &&
                settings.enableCorrelatedSemantics &&
                (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 ||
                 SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12))
            {
                correlatedPass.PrepareWriterVariants(settings, camera);
            }
        }
#endif

        internal void Enqueue(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            HoSurfaceBufferSettings settings = owner.SurfaceSettings;
            if (settings?.enabled != true)
            {
                if (!wasEnqueued)
                    return;
                HoAttributeCompositeConsumerRegistry.Remove(owner, camera);
                StopOutput(camera, "Material surface output disabled");
                return;
            }

            HoAttributeCompositeConsumerRegistry.Remove(owner, camera);
            HoSurfaceBufferSettings activeSettings = ResolveSettings(settings);

            int minQueue = activeSettings.minRenderQueue;
            int maxQueue = Mathf.Max(minQueue, activeSettings.maxRenderQueue);

            // 7 个 MRT 是硬要求（六张数值图 + owner）。平台不够就**整条不跑并报错**，不静默降级
            // （SB 架构 §5 的同一条纪律）：少绑附件时 D3D 会直接丢掉整个 draw，表现正是"什么都没写"。
            if (SystemInfo.supportedRenderTargetCount < HoSurfaceBufferShaderConstants.ValueAttachmentCount
                || HoSurfaceBufferFormatUtility.GetEmissionGraphicsFormat() == UnityEngine.Experimental.Rendering.GraphicsFormat.None)
            {
                if (!warnedMrtCapacity)
                {
                    warnedMrtCapacity = true;
                    Debug.LogError($"[Ho Geometry Buffer / Material Surface] 本平台只支持 {SystemInfo.supportedRenderTargetCount} 个 MRT，" +
                                   $"数值面需要 {HoSurfaceBufferShaderConstants.ValueAttachmentCount} 个（六张数值图 + owner）和 HDR 自发光格式：整条不跑。");
                }

                StopOutput(renderingData.cameraData.camera, "Surface attachment capacity unsupported");
                return;
            }

            wasEnqueued = true;
            var filteringSettings = new FilteringSettings(
                new RenderQueueRange { lowerBound = minQueue, upperBound = maxQueue },
                activeSettings.layerMask.value);

            pass.Setup(activeSettings, filteringSettings);
            HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, pass, HoGeometryBufferDebugViewInfo.Performance);

            // Authored qualifier inputs have their own attachments and can fall back to Region Mask identity.
            if (activeSettings.enableSemanticLanes)
            {
                if (SystemInfo.supportedRenderTargetCount < HoSurfaceBufferShaderConstants.SemanticAttachmentCount)
                {
                    if (!warnedSemanticMrtCapacity)
                    {
                        warnedSemanticMrtCapacity = true;
                        Debug.LogError($"[Ho Geometry Buffer / Material Surface] 本平台只支持 {SystemInfo.supportedRenderTargetCount} 个 MRT，" +
                                       $"语义 lane 需要 {HoSurfaceBufferShaderConstants.SemanticAttachmentCount} 个（owner + 4 张 lane 图）：" +
                                       $"材质限定将使用 Region Mask 的物体覆盖率。");
                    }

                    HoSurfaceBufferSemanticPass.ResetGlobalState();
                    HoSurfaceSemanticPrecisionDiagnostics.Publish(renderingData.cameraData.camera, 0, "Semantic attachment capacity unsupported");
                }
                else
                {
                    semanticPass.Setup(activeSettings, filteringSettings);
                    HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, semanticPass, HoGeometryBufferDebugViewInfo.Performance);
                    if (activeSettings.enableCorrelatedSemantics)
                    {
                        correlatedPass.Setup(activeSettings, filteringSettings, renderingData.cameraData.camera);
                        HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, correlatedPass, HoGeometryBufferDebugViewInfo.Performance);
                    }
                    else
                    {
                        HoSurfaceSemanticPrecisionDiagnostics.Publish(renderingData.cameraData.camera, 0, "Correlated semantics disabled");
                    }
                }
            }
            else
            {
                HoSurfaceBufferSemanticPass.ResetGlobalState();
                HoSurfaceSemanticPrecisionDiagnostics.Publish(renderingData.cameraData.camera, 0, "Surface semantics disabled");
            }

            if (WantsDebugView(activeSettings, renderingData.cameraData.cameraType))
            {
                EnsureDebugMaterial();
                if (debugMaterial != null)
                {
                    HoACDemandResources demand = HoACDemandResources.Identity;
                    if (activeSettings.debugMode == HoSurfaceBufferDebugMode.All)
                        demand |= HoACDemandResources.LegacySemantic | HoACDemandResources.SurfaceAttributes | HoACDemandResources.SurfaceColor | HoACDemandResources.SurfaceNormal;
                    else if (activeSettings.debugMode == HoSurfaceBufferDebugMode.SemanticLanes || activeSettings.debugMode == HoSurfaceBufferDebugMode.SemanticOwner)
                        demand |= HoACDemandResources.LegacySemantic;
                    else demand |= HoACDemandResources.SurfaceAttributes | HoACDemandResources.SurfaceColor | HoACDemandResources.SurfaceNormal;
                    HoAttributeCompositeConsumerRegistry.DeclareForCamera(renderingData.cameraData.camera, owner, "Geometry Buffer Material Surface Debug",
                        Array.Empty<HoACQueryDescriptor>(), null, demand, 0,
                        (demand & HoACDemandResources.LegacySemantic) != 0 ? 255u : 0u);
                    debugPass.Setup(activeSettings, debugMaterial, null);
                    debugPass.Enqueue(renderer, renderingData.cameraData.camera, HoGeometryBufferDebugViewInfo.Performance);
                }
            }
            else debugPass.ReleaseDebugResources();
        }

        public void Dispose()
        {
            HoAttributeCompositeConsumerRegistry.Remove(owner);
            if (wasEnqueued)
                ResetOutputGlobals();
            pass.Dispose();
            semanticPass.Dispose();
            correlatedPass.Dispose();
            debugPass.ReleaseDebugResources();
            CoreUtils.Destroy(debugMaterial);
        }

        private void StopOutput(Camera camera, string reason)
        {
            wasEnqueued = false;
            pass.ReleaseCompatibilityResources();
            semanticPass.ReleaseCompatibilityResources();
            debugPass.ReleaseDebugResources();
            ResetOutputGlobals();
            HoSurfaceSemanticPrecisionDiagnostics.Publish(camera, 0, reason);
        }

        private static void ResetOutputGlobals()
        {
            HoSurfaceBufferPass.ResetGlobalState();
            HoSurfaceBufferSemanticPass.ResetGlobalState();
        }

        private HoSurfaceBufferSettings ResolveSettings(HoSurfaceBufferSettings settings)
        {
            runtimeSettings.CopyFrom(settings);
            HoSurfaceBufferVolume volume = GetVolumeComponent();
            if (volume == null || !volume.IsActive())
            {
                return runtimeSettings;
            }

            runtimeSettings.debugMode = volume.debugMode.value;
            runtimeSettings.debugInSceneView = volume.debugInSceneView.value;
            runtimeSettings.debugInGameView = volume.debugInGameView.value;
            return runtimeSettings;
        }

        private static HoSurfaceBufferVolume GetVolumeComponent()
        {
            VolumeStack stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            return stack != null ? stack.GetComponent<HoSurfaceBufferVolume>() : null;
        }

        private static bool WantsDebugView(HoSurfaceBufferSettings activeSettings, CameraType cameraType)
        {
            if (activeSettings.debugMode == HoSurfaceBufferDebugMode.Off)
            {
                return false;
            }

            bool isSceneView = cameraType == CameraType.SceneView;
            return isSceneView ? activeSettings.debugInSceneView : activeSettings.debugInGameView;
        }

        private void EnsureDebugMaterial()
        {
            Shader shader = Shader.Find(HoSurfaceBufferShaderConstants.DebugShaderName);
            if (debugMaterial != null && debugShader == shader)
            {
                return;
            }

            CoreUtils.Destroy(debugMaterial);
            debugMaterial = null;
            debugShader = shader;
            if (shader == null)
            {
                if (!warnedMissingDebugShader)
                {
                    warnedMissingDebugShader = true;
                    Debug.LogWarning($"[Ho Geometry Buffer / Material Surface] 找不到 shader '{HoSurfaceBufferShaderConstants.DebugShaderName}'，调试视图会跳过。");
                }

                return;
            }

            debugMaterial = CoreUtils.CreateEngineMaterial(shader);
        }
    }
}
