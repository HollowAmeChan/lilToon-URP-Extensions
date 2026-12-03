#pragma warning disable CS0618, CS0672

using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    /// <summary>
    /// Owns mask identity, coverage, named selection and the surface and screen query entry points.
    /// </summary>
    [DisallowMultipleRendererFeature("Ho Region Mask")]
    public sealed class HoObjectBufferRendererFeature : ScriptableRendererFeature
    {
        [SerializeField]
        private HoObjectBufferSettings settings = new HoObjectBufferSettings();
        [SerializeField]
        private HoAttributeCompositeSettings maskSettings = new HoAttributeCompositeSettings();

        private readonly HoObjectBufferSettings runtimeSettings = new HoObjectBufferSettings();
        private readonly HoObjectBufferRenderTargets renderTargets = new HoObjectBufferRenderTargets();
        private HoObjectBufferPass outputPass;
        private HoObjectBufferDebugPass debugPass;
        private HoRegionMaskPublication publication;
        private Material fallbackMaterial;
        private Material resolveMaterial;
        private Material debugMaterial;
        private Shader fallbackShader;
        private Shader resolveShader;
        private Shader debugShader;
        private bool registeredCameraReset;
        private bool warnedMissingFallbackShader;
        private bool warnedMissingResolveShader;
        private bool warnedMissingDebugShader;
        private bool warnedUnsupportedPlatform;
        private bool warnedSelectionLayers;

        public HoObjectBufferSettings Settings => settings;
        public HoAttributeCompositeSettings MaskSettings => maskSettings;

        public override void Create()
        {
            RegisterCameraReset();
            outputPass = new HoObjectBufferPass();
            debugPass?.ReleaseDebugResources();
            debugPass = new HoObjectBufferDebugPass();
            publication?.Dispose();
            publication = new HoRegionMaskPublication(this);
        }

        public override void SetupRenderPasses(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            publication?.SetupRenderPasses(renderer, in renderingData);
            if (ShouldRender(in renderingData) && ShouldDebug(in renderingData))
                debugPass?.Setup(runtimeSettings, renderTargets, renderer.cameraColorTargetHandle, debugMaterial);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            HoObjectBufferVolume volume = ResolveVolume();
            bool rendersIdentity = outputPass != null && ShouldRender(in renderingData);
            if (rendersIdentity)
                EnqueueIdentity(renderer, in renderingData);
            else
                ReleaseCompatibilityResources(true);

            publication?.Enqueue(renderer, in renderingData, volume, rendersIdentity ? outputPass.renderPassEvent : null);
        }

        private void EnqueueIdentity(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            bool shouldDebug = ShouldDebug(in renderingData);
            EnsureMaterials(shouldDebug);

            outputPass.Setup(runtimeSettings, renderTargets, fallbackMaterial, resolveMaterial, runtimeSettings.RequestedSampleCount, ShouldProduceSelections());
            HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, outputPass, HoObjectBufferDebugViewInfo.Performance);

            if (debugPass != null && shouldDebug)
            {
                debugPass.Setup(runtimeSettings, renderTargets, null, debugMaterial);
                debugPass.Enqueue(renderer, renderingData.cameraData.camera, HoObjectBufferDebugViewInfo.Performance);
            }
            else debugPass?.ReleaseDebugResources();
        }

        protected override void Dispose(bool disposing)
        {
            UnregisterCameraReset();
            publication?.Dispose();
            publication = null;
            renderTargets.Release();
            outputPass?.ReleaseCompatibilityResources();
            outputPass = null;
            debugPass?.ReleaseCompatibilityResources();
            debugPass = null;
            CoreUtils.Destroy(fallbackMaterial);
            CoreUtils.Destroy(resolveMaterial);
            CoreUtils.Destroy(debugMaterial);
            fallbackMaterial = null;
            resolveMaterial = null;
            debugMaterial = null;
            fallbackShader = null;
            resolveShader = null;
            debugShader = null;
        }

        private void RegisterCameraReset()
        {
            if (registeredCameraReset)
            {
                return;
            }

            RenderPipelineManager.beginCameraRendering += ResetObjectBufferState;
            registeredCameraReset = true;
        }

        private void UnregisterCameraReset()
        {
            if (!registeredCameraReset)
            {
                return;
            }

            RenderPipelineManager.beginCameraRendering -= ResetObjectBufferState;
            registeredCameraReset = false;
        }

        private void ResetObjectBufferState(ScriptableRenderContext context, Camera camera)
        {
            // Renderer user values must be ready before URP culls and snapshots draw metadata.
            HoObjectBufferRegistry.EnsureBuilt();
            HoObjectBufferPass.ResetGlobalState();
            HoRegionMaskPublication.ResetCameraState(camera);
#if UNITY_EDITOR
            publication?.PrepareMaterialSemantics(camera);
#endif
        }

        private void ReleaseCompatibilityResources(bool resetGlobalState = false)
        {
            outputPass?.ReleaseCompatibilityResources(resetGlobalState);
            renderTargets.Release();
        }

        private bool ShouldRender(in RenderingData renderingData)
        {
            if (!runtimeSettings.enabled)
            {
                return false;
            }

            CameraType cameraType = renderingData.cameraData.cameraType;
            if (cameraType != CameraType.Game && cameraType != CameraType.SceneView)
            {
                return false;
            }

            if (!HoObjectBufferRegistry.SupportsStructuredBuffer)
            {
                // 不静默降级：平台拿不到 StructuredBuffer 时 palette 根本读不了，宁可整条不跑并告警。
                if (!warnedUnsupportedPlatform)
                {
                    warnedUnsupportedPlatform = true;
                    Debug.LogWarning("[Ho-ObjectBuffer] 平台不支持 StructuredBuffer（shader level < 4.5），feature 已停用。");
                }

                return false;
            }

            if (runtimeSettings.RequestedSelectionLayerCount > 2 && !warnedSelectionLayers)
            {
                warnedSelectionLayers = true;
                Debug.LogWarning("[Ho-ObjectBuffer] P1 只实现 2 个选择层/像素（一张选择图）；4 层配置暂按 2 跑。");
            }

            return true;
        }

        private HoObjectBufferVolume ResolveVolume()
        {
            runtimeSettings.CopyFrom(settings);
            VolumeStack stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            HoObjectBufferVolume volume = stack != null ? stack.GetComponent<HoObjectBufferVolume>() : null;
            if (volume == null || !volume.active)
                return null;

            if (volume.enable.overrideState) runtimeSettings.enabled = volume.enable.value;
            if (volume.debugMode.overrideState) runtimeSettings.debugMode = volume.debugMode.value;
            if (volume.debugInSceneView.overrideState) runtimeSettings.debugInSceneView = volume.debugInSceneView.value;
            if (volume.debugInGameView.overrideState) runtimeSettings.debugInGameView = volume.debugInGameView.value;
            return volume;
        }

        private bool ShouldProduceSelections()
        {
            return runtimeSettings.RequestedSelectionLayerCount > 0 &&
                HoObjectBufferRegistry.SelectionCount > 0;
        }

        private bool ShouldDebug(in RenderingData renderingData)
        {
            if (runtimeSettings.debugMode == HoObjectBufferDebugMode.Off)
            {
                return false;
            }

            CameraType cameraType = renderingData.cameraData.cameraType;
            return (cameraType == CameraType.SceneView && runtimeSettings.debugInSceneView)
                || (cameraType == CameraType.Game && runtimeSettings.debugInGameView);
        }

        private void EnsureMaterials(bool includeDebug)
        {
            EnsureFallbackMaterial();
            EnsureResolveMaterial();
            if (includeDebug)
            {
                EnsureDebugMaterial();
            }
        }

        private void EnsureFallbackMaterial()
        {
            Shader shader = runtimeSettings.fallbackShader != null
                ? runtimeSettings.fallbackShader
                : Shader.Find(HoObjectBufferShaderConstants.FallbackShaderName);

            if (fallbackMaterial != null && fallbackShader == shader)
            {
                return;
            }

            CoreUtils.Destroy(fallbackMaterial);
            fallbackMaterial = null;
            fallbackShader = shader;
            if (shader == null)
            {
                if (!warnedMissingFallbackShader)
                {
                    warnedMissingFallbackShader = true;
                    Debug.LogWarning($"[Ho-ObjectBuffer] 找不到 fallback shader '{HoObjectBufferShaderConstants.FallbackShaderName}'，" +
                                     "未带 HoObjectBuffer pass 的材质不会写 ID。");
                }

                return;
            }

            fallbackMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        private void EnsureResolveMaterial()
        {
            Shader shader = Shader.Find(HoObjectBufferShaderConstants.ResolveShaderName);
            if (resolveMaterial != null && resolveShader == shader)
            {
                return;
            }

            CoreUtils.Destroy(resolveMaterial);
            resolveMaterial = null;
            resolveShader = shader;
            if (shader == null)
            {
                if (!warnedMissingResolveShader)
                {
                    warnedMissingResolveShader = true;
                    Debug.LogWarning($"[Ho-ObjectBuffer] 找不到 resolve shader '{HoObjectBufferShaderConstants.ResolveShaderName}'，" +
                                     "MSAA 下无法产生覆盖率。");
                }

                return;
            }

            resolveMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        private void EnsureDebugMaterial()
        {
            Shader shader = runtimeSettings.debugShader != null
                ? runtimeSettings.debugShader
                : Shader.Find(HoObjectBufferShaderConstants.DebugShaderName);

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
                    Debug.LogWarning($"[Ho-ObjectBuffer] 找不到 debug shader '{HoObjectBufferShaderConstants.DebugShaderName}'，调试视图不可用。");
                }

                return;
            }

            debugMaterial = CoreUtils.CreateEngineMaterial(shader);
        }
    }
}
