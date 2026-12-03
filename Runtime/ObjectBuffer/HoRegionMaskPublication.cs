#pragma warning disable CS0618

using System;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    /// <summary>Publishes surface queries before draws and resolves screen queries after the buffer producers.</summary>
    internal sealed class HoRegionMaskPublication : IDisposable
    {
        internal const RenderPassEvent FirstScreenResolveEvent =
            (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingOpaques + 1);

        private readonly HoAttributeCompositeSettings runtimeSettings = new HoAttributeCompositeSettings();
        private readonly HoAttributeCompositePass pass;
        private readonly HoACSurfacePublicationPass surfacePublication;
        private readonly HoAttributeCompositeDebugPass debugPass;
        private readonly HoRegionMaskMaterialSemantics materialSemantics = new();
        private Material resolveMaterial;
        private Material debugMaterial;
        private Shader resolveShader;
        private Shader debugShader;
        private bool warnedMissingResolveShader;
        private bool warnedMissingDebugShader;
        private readonly HoObjectBufferRendererFeature owner;

        internal HoRegionMaskPublication(HoObjectBufferRendererFeature owner)
        {
            this.owner = owner;
            HoAttributeCompositeConsumerRegistry.EnsureInitialized();
            pass = new HoAttributeCompositePass();
            surfacePublication = new HoACSurfacePublicationPass();
            debugPass = new HoAttributeCompositeDebugPass();
        }

        internal void SetupRenderPasses(ScriptableRenderer renderer, in RenderingData renderingData)
        {
            // URP creates the camera target after AddRenderPasses. Compatibility debug binds it here.
            if (runtimeSettings.enabled && debugMaterial != null &&
                WantsDebugView(runtimeSettings, renderingData.cameraData.cameraType))
                debugPass.Setup(runtimeSettings, debugMaterial, renderer.cameraColorTargetHandle);
        }

#if UNITY_EDITOR
        internal void PrepareMaterialSemantics(Camera camera) => materialSemantics.PrepareWriters(camera);
#endif

        internal void Enqueue(ScriptableRenderer renderer, in RenderingData renderingData, HoObjectBufferVolume volume,
            RenderPassEvent? identityEvent)
        {
            Camera camera = renderingData.cameraData.camera;
            materialSemantics.Enqueue(renderer, camera);
            HoAttributeCompositeConsumerRegistry.Remove(owner, camera);
            ResolveSettings(owner.MaskSettings, volume);
            if (!runtimeSettings.enabled)
            {
                pass.ReleaseCompatibilityResources();
                debugPass.ReleaseDebugResources();
                return;
            }

            bool wantsDebug = WantsDebugView(runtimeSettings, renderingData.cameraData.cameraType);
            EnsureMaterials(wantsDebug);
            if (resolveMaterial == null)
                return;

            // Region Mask identity and the default Geometry Buffer outputs share BeforeRenderingOpaques.
            // Resolve in the next slot so the surface inputs can be recorded first.
            int firstResolveEvent = (int)FirstScreenResolveEvent;
            if (identityEvent.HasValue)
                firstResolveEvent = Mathf.Max(firstResolveEvent, (int)identityEvent.Value + 1);
            runtimeSettings.passEvent = (RenderPassEvent)Mathf.Max(firstResolveEvent, (int)runtimeSettings.passEvent);

            var performance = HoObjectBufferDebugViewInfo.Performance;
            pass.UploadLaneCatalogIfNeeded();
            HoDebugPerformanceRegistry.EnqueuePass(renderer, camera, surfacePublication, performance);
            pass.Setup(runtimeSettings, resolveMaterial);
            HoDebugPerformanceRegistry.EnqueuePass(renderer, camera, pass, performance);

            if (wantsDebug && debugMaterial != null)
            {
                HoAttributeCompositeDemandDebug.Declare(camera, owner, runtimeSettings);
                debugPass.Setup(runtimeSettings, debugMaterial, null);
                debugPass.Enqueue(renderer, camera, performance);
            }
            else debugPass.ReleaseDebugResources();
        }

        public void Dispose()
        {
            HoAttributeCompositeConsumerRegistry.Remove(owner);
            materialSemantics.Dispose();
            pass.Dispose();
            debugPass.ReleaseDebugResources();
            CoreUtils.Destroy(resolveMaterial);
            CoreUtils.Destroy(debugMaterial);
        }

        private void ResolveSettings(HoAttributeCompositeSettings settings, HoObjectBufferVolume volume)
        {
            runtimeSettings.CopyFrom(settings);
            if (settings == null)
                runtimeSettings.enabled = false;
            if (volume == null || !volume.active)
                return;

            if (volume.enable.overrideState && !volume.enable.value)
                runtimeSettings.enabled = false;
            if (volume.maskDebugMode.overrideState) runtimeSettings.debugMode = volume.maskDebugMode.value;
            if (volume.maskDebugCategory.overrideState) runtimeSettings.debugCategory = volume.maskDebugCategory.value;
            if (volume.maskDebugTarget.overrideState) runtimeSettings.debugTarget = volume.maskDebugTarget.value;
            if (volume.maskDebugSemanticName.overrideState) runtimeSettings.debugSemanticName = volume.maskDebugSemanticName.value;
            if (volume.maskDebugSelectionName.overrideState) runtimeSettings.debugSelectionName = volume.maskDebugSelectionName.value;
            if (volume.maskDebugGroupId.overrideState) runtimeSettings.debugGroupId = volume.maskDebugGroupId.value;
            if (volume.maskDebugInSceneView.overrideState) runtimeSettings.debugInSceneView = volume.maskDebugInSceneView.value;
            if (volume.maskDebugInGameView.overrideState) runtimeSettings.debugInGameView = volume.maskDebugInGameView.value;
        }

        internal static void ResetCameraState(Camera camera)
        {
            HoAttributeCompositePass.ResetGlobalState();
            HoRegionMaskSemanticCapturePass.ResetGlobalState();
            HoRegionMaskSemanticPrecisionDiagnostics.Publish(camera, 0, "Surface producer not recorded");
        }

        private static bool WantsDebugView(HoAttributeCompositeSettings activeSettings, CameraType cameraType)
        {
            if (activeSettings.debugMode == HoAttributeCompositeDebugMode.Off)
            {
                return false;
            }

            bool isSceneView = cameraType == CameraType.SceneView;
            return isSceneView ? activeSettings.debugInSceneView : activeSettings.debugInGameView;
        }

        private void EnsureMaterials(bool includeDebug)
        {
            EnsureMaterial(ref resolveMaterial, ref resolveShader, HoAttributeCompositeShaderConstants.ResolveShaderName, ref warnedMissingResolveShader);
            if (includeDebug)
                EnsureMaterial(ref debugMaterial, ref debugShader, HoAttributeCompositeShaderConstants.DebugShaderName, ref warnedMissingDebugShader);
        }

        private static void EnsureMaterial(ref Material material, ref Shader cachedShader, string shaderName, ref bool warned)
        {
            Shader shader = Shader.Find(shaderName);
            if (material != null && cachedShader == shader)
            {
                return;
            }

            CoreUtils.Destroy(material);
            material = null;
            cachedShader = shader;
            if (shader == null)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning($"[Ho Region Mask] 找不到 shader '{shaderName}'，相关步骤会跳过。");
                }

                return;
            }

            material = CoreUtils.CreateEngineMaterial(shader);
        }
    }
}
