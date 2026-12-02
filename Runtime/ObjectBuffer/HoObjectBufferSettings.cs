using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    [Serializable]
    public sealed class HoObjectBufferSettings
    {
        [InspectorName("Enabled")]
        public bool enabled = true;

        [InspectorName("Layer Mask")]
        public LayerMask layerMask = -1;

        [InspectorName("Min Render Queue")]
        public int minRenderQueue = 0;

        [InspectorName("Max Render Queue")]
        public int maxRenderQueue = (int)RenderQueue.Overlay - 1;

        [InspectorName("Pass Event")]
        public RenderPassEvent passEvent = RenderPassEvent.BeforeRenderingOpaques;

        [InspectorName("Debug Pass Event")]
        [HideInInspector] // Legacy serialized value; presentation is fixed by HoDebugRenderPass.
        public RenderPassEvent debugPassEvent = RenderPassEvent.AfterRenderingPostProcessing;

        [InspectorName("MSAA Samples")]
        [Tooltip("ID pass 自建的 MSAA 采样数。**与相机的 MSAA 设置无关**：覆盖率是本 feature 的产品功能，" +
                 "相机把 AA 关掉时它也必须照常产出（OB 架构 决策 7）。")]
        public HoObjectBufferSampleCount sampleCount = HoObjectBufferSampleCount.Four;

        [InspectorName("Use Fallback Material")]
        public bool useFallbackMaterial = true;

        [InspectorName("Fallback Shader")]
        public Shader fallbackShader;

        [InspectorName("Debug Shader")]
        public Shader debugShader;

        [InspectorName("Debug Mode")]
        public HoObjectBufferDebugMode debugMode = HoObjectBufferDebugMode.Off;

        [InspectorName("Debug In Scene View")]
        public bool debugInSceneView = true;

        [InspectorName("Debug In Game View")]
        public bool debugInGameView;

        public int RequestedSampleCount => Mathf.Max(1, (int)sampleCount);

        internal int RequestedSelectionLayerCount => 0;

        internal void CopyFrom(HoObjectBufferSettings source)
        {
            enabled = source != null && source.enabled;
            if (source == null)
                return;

            layerMask = source.layerMask;
            minRenderQueue = source.minRenderQueue;
            maxRenderQueue = source.maxRenderQueue;
            passEvent = source.passEvent;
            debugPassEvent = source.debugPassEvent;
            sampleCount = source.sampleCount;
            useFallbackMaterial = source.useFallbackMaterial;
            fallbackShader = source.fallbackShader;
            debugShader = source.debugShader;
            debugMode = source.debugMode;
            debugInSceneView = source.debugInSceneView;
            debugInGameView = source.debugInGameView;
        }
    }
}
