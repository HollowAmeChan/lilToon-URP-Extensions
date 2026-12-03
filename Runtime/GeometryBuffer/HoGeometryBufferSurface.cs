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
    /// <summary>Registers material diagnostics and resets per-camera material bindings.</summary>
    internal sealed class HoGeometryBufferSurface : IDisposable
    {
        private readonly HoGeometryBufferRendererFeature owner;
        private readonly HoSurfaceBufferDebugPass debugPass;
        private Material debugMaterial;
        private Shader debugShader;
        private bool warnedMissingDebugShader;
        private HoSurfaceBufferSettings debugSettings;
        private bool wasEnqueued;

        internal HoGeometryBufferSurface(HoGeometryBufferRendererFeature owner)
        {
            this.owner = owner;
            HoAttributeCompositeConsumerRegistry.EnsureInitialized();
            debugPass = new HoSurfaceBufferDebugPass();
        }

        internal void SetupRenderPasses(ScriptableRenderer renderer)
        {
            if (debugSettings != null)
                debugPass.Setup(debugSettings, debugMaterial, renderer.cameraColorTargetHandle);
        }

        internal void ResetCameraState()
        {
            if (wasEnqueued)
                ResetOutputGlobals();
        }

        internal void Enqueue(ScriptableRenderer renderer, in RenderingData renderingData,
            HoSurfaceBufferSettings activeSettings, bool allowDebug)
        {
            Camera camera = renderingData.cameraData.camera;
            debugSettings = null;
            if (activeSettings == null)
            {
                if (!wasEnqueued)
                    return;
                HoAttributeCompositeConsumerRegistry.Remove(owner, camera);
                StopOutput();
                return;
            }

            HoAttributeCompositeConsumerRegistry.Remove(owner, camera);
            wasEnqueued = true;

            if (allowDebug && WantsDebugView(activeSettings, renderingData.cameraData.cameraType))
            {
                EnsureDebugMaterial();
                if (debugMaterial != null)
                {
                    HoACDemandResources demand = HoACDemandResources.Identity;
                    if (activeSettings.debugMode == HoSurfaceBufferDebugMode.All)
                        demand |= HoACDemandResources.LegacySemantic | HoACDemandResources.MaterialSurface;
                    else if (HoSurfaceBufferDebugPass.IsSemanticOnly(activeSettings.debugMode))
                        demand |= HoACDemandResources.LegacySemantic;
                    else demand |= HoACDemandResources.MaterialSurface;
                    HoAttributeCompositeConsumerRegistry.DeclareForCamera(renderingData.cameraData.camera, owner, "Geometry Buffer Material Surface Debug",
                        Array.Empty<HoACQueryDescriptor>(), null, demand, 0,
                        (demand & HoACDemandResources.LegacySemantic) != 0 ? 255u : 0u);
                    debugSettings = activeSettings;
                    debugPass.Setup(debugSettings, debugMaterial, null);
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
            debugPass.ReleaseDebugResources();
            CoreUtils.Destroy(debugMaterial);
        }

        private void StopOutput()
        {
            wasEnqueued = false;
            debugPass.ReleaseDebugResources();
            ResetOutputGlobals();
        }

        private static void ResetOutputGlobals()
        {
            HoGeometryMaterialRenderGraphResources.ResetGlobalState();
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
