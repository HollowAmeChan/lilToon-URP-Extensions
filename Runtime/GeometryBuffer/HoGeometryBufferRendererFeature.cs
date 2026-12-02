using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.SurfaceBuffer;
#pragma warning disable CS0618, CS0672

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    [DisallowMultipleRendererFeature("Ho Geometry Buffer")]
    public sealed class HoGeometryBufferRendererFeature : ScriptableRendererFeature
    {
        [SerializeField]
        private HoGeometryBufferSettings settings = new HoGeometryBufferSettings();
        [SerializeField]
        private HoSurfaceBufferSettings surfaceSettings = new HoSurfaceBufferSettings { enabled = false };

        private readonly HoGeometryBufferRenderTargets renderTargets = new HoGeometryBufferRenderTargets();
        private HoGeometryBufferSurface surface;
        private HoGeometryBufferPass outputPass;
        private HoGeometryBufferSkyPass skyPass;
        private HoGeometryBufferDebugPass debugPass;
        private Material fallbackMaterial;
        private Material skyCaptureMaterial;
        private Material debugMaterial;
        private Material resolveMaterial;
        private Shader fallbackShader;
        private Shader skyCaptureShader;
        private Shader debugShader;
        private Shader resolveShader;
        private bool registeredCameraReset;
        private bool warnedMissingFallbackShader;
        private bool warnedMissingSkyCaptureShader;
        private bool warnedMissingDebugShader;
        private bool warnedMissingResolveShader;

        public HoGeometryBufferSettings Settings => settings;
        public HoSurfaceBufferSettings SurfaceSettings => surfaceSettings;

        public override void Create()
        {
            RegisterCameraReset();
            outputPass = new HoGeometryBufferPass();
            skyPass = new HoGeometryBufferSkyPass();
            debugPass?.ReleaseDebugResources();
            debugPass = new HoGeometryBufferDebugPass();
            surface?.Dispose();
            surface = new HoGeometryBufferSurface(this);
        }

        public override void SetupRenderPasses(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            surface?.SetupRenderPasses(renderer, in renderingData);
            if (!ShouldRender(in renderingData))
            {
                ReleaseCompatibilityResources(true);
                return;
            }

            EnsureMaterials(ShouldDebug(in renderingData));
            outputPass?.Setup(settings, renderTargets, fallbackMaterial, resolveMaterial);
            skyPass?.Setup(settings, renderTargets, renderer.cameraColorTargetHandle, skyCaptureMaterial);
            debugPass?.Setup(settings, renderTargets, renderer.cameraColorTargetHandle, debugMaterial);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!ShouldRender(in renderingData))
            {
                ReleaseCompatibilityResources(true);
                surface?.Enqueue(renderer, in renderingData);
                return;
            }

            bool shouldDebug = ShouldDebug(in renderingData);
            EnsureMaterials(shouldDebug);
            if (outputPass != null)
            {
                outputPass.SetupRenderGraph(settings, renderTargets, fallbackMaterial, resolveMaterial);
                HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, outputPass, HoGeometryBufferDebugViewInfo.Performance);
            }

            if (skyPass != null && settings.enableSkyBuffer && skyCaptureMaterial != null)
            {
                skyPass.SetupRenderGraph(settings, renderTargets, skyCaptureMaterial);
                HoDebugPerformanceRegistry.EnqueuePass(renderer, renderingData.cameraData.camera, skyPass, HoGeometryBufferDebugViewInfo.Performance);
            }
            else
            {
                skyPass?.ReleaseCompatibilityResources();
            }

            if (debugPass != null && shouldDebug)
            {
                debugPass.SetupRenderGraph(settings, renderTargets, debugMaterial);
                debugPass.Enqueue(renderer, renderingData.cameraData.camera, HoGeometryBufferDebugViewInfo.Performance);
            }
            else
            {
                debugPass?.ReleaseCompatibilityResources();
            }

            surface?.Enqueue(renderer, in renderingData);
        }

        protected override void Dispose(bool disposing)
        {
            UnregisterCameraReset();
            surface?.Dispose();
            surface = null;
            renderTargets.Release();
            outputPass = null;
            skyPass?.ReleaseCompatibilityResources();
            skyPass = null;
            debugPass?.Dispose();
            debugPass = null;
            CoreUtils.Destroy(fallbackMaterial);
            CoreUtils.Destroy(skyCaptureMaterial);
            CoreUtils.Destroy(debugMaterial);
            CoreUtils.Destroy(resolveMaterial);
            fallbackMaterial = null;
            skyCaptureMaterial = null;
            debugMaterial = null;
            resolveMaterial = null;
            fallbackShader = null;
            skyCaptureShader = null;
            debugShader = null;
            resolveShader = null;
        }

        private void RegisterCameraReset()
        {
            if (registeredCameraReset)
            {
                return;
            }

            RenderPipelineManager.beginCameraRendering += ResetGeometryBufferState;
            registeredCameraReset = true;
        }

        private void UnregisterCameraReset()
        {
            if (!registeredCameraReset)
            {
                return;
            }

            RenderPipelineManager.beginCameraRendering -= ResetGeometryBufferState;
            registeredCameraReset = false;
        }

        private void ResetGeometryBufferState(ScriptableRenderContext context, Camera camera)
        {
            HoGeometryBufferPass.ResetGlobalState();
            surface?.ResetCameraState(camera);
        }

        private void ReleaseCompatibilityResources(bool resetGlobalState = false)
        {
            outputPass?.ReleaseCompatibilityResources(resetGlobalState);
            skyPass?.ReleaseCompatibilityResources();
            debugPass?.ReleaseCompatibilityResources();
            renderTargets.Release();
        }

        private bool ShouldRender(in RenderingData renderingData)
        {
            if (settings == null || !settings.enabled)
            {
                return false;
            }

            CameraType cameraType = renderingData.cameraData.cameraType;
            return cameraType == CameraType.Game || cameraType == CameraType.SceneView;
        }

        private bool ShouldDebug(in RenderingData renderingData)
        {
            if (settings == null || settings.debugMode == HoGeometryBufferDebugMode.Off)
            {
                return false;
            }

            CameraType cameraType = renderingData.cameraData.cameraType;
            return (cameraType == CameraType.SceneView && settings.debugInSceneView)
                || (cameraType == CameraType.Game && settings.debugInGameView);
        }

        private void EnsureMaterials(bool includeDebug)
        {
            EnsureFallbackMaterial();
            EnsureResolveMaterial();
            if (settings != null && settings.enableSkyBuffer)
            {
                EnsureSkyCaptureMaterial();
            }

            if (includeDebug)
            {
                EnsureDebugMaterial();
            }
        }

        private void EnsureFallbackMaterial()
        {
            Shader shader = settings != null && settings.fallbackShader != null
                ? settings.fallbackShader
                : Shader.Find(HoGeometryBufferShaderConstants.FallbackShaderName);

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
                    Debug.LogWarning($"GeometryBuffer fallback output is unavailable because shader '{HoGeometryBufferShaderConstants.FallbackShaderName}' could not be found.");
                }

                return;
            }

            fallbackMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        private void EnsureSkyCaptureMaterial()
        {
            Shader shader = settings != null && settings.skyCaptureShader != null
                ? settings.skyCaptureShader
                : Shader.Find(HoGeometryBufferShaderConstants.SkyCaptureShaderName);

            if (skyCaptureMaterial != null && skyCaptureShader == shader)
            {
                return;
            }

            CoreUtils.Destroy(skyCaptureMaterial);
            skyCaptureMaterial = null;
            skyCaptureShader = shader;
            if (shader == null)
            {
                if (!warnedMissingSkyCaptureShader)
                {
                    warnedMissingSkyCaptureShader = true;
                    Debug.LogWarning($"GeometryBuffer sky capture is unavailable because shader '{HoGeometryBufferShaderConstants.SkyCaptureShaderName}' could not be found.");
                }

                return;
            }

            skyCaptureMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        private void EnsureDebugMaterial()
        {
            Shader shader = settings != null && settings.debugShader != null
                ? settings.debugShader
                : Shader.Find(HoGeometryBufferShaderConstants.DebugShaderName);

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
                    Debug.LogWarning($"GeometryBuffer debug view is unavailable because shader '{HoGeometryBufferShaderConstants.DebugShaderName}' could not be found.");
                }

                return;
            }

            debugMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        private void EnsureResolveMaterial()
        {
            Shader shader = Shader.Find(HoGeometryBufferShaderConstants.ResolveShaderName);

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
                    Debug.LogWarning($"GeometryBuffer MSAA resolve is unavailable because shader '{HoGeometryBufferShaderConstants.ResolveShaderName}' could not be found.");
                }

                return;
            }

            resolveMaterial = CoreUtils.CreateEngineMaterial(shader);
        }
    }
}
