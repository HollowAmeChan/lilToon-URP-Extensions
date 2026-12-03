using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    [Serializable]
    public sealed class HoGeometryBufferSettings
    {
        [HideInInspector] // Retained for serialized Renderer Data migration.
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

        [InspectorName("Render Scale")]
        public HoGeometryBufferRenderScale renderScale = HoGeometryBufferRenderScale.Full;

        [HideInInspector]
        public bool enableSkyBuffer;

        [InspectorName("Sky Render Scale")]
        public HoGeometryBufferRenderScale skyRenderScale = HoGeometryBufferRenderScale.Half;

        [InspectorName("Sky Pass Event")]
        public RenderPassEvent skyPassEvent = RenderPassEvent.AfterRenderingSkybox;

        [InspectorName("Sky Capture Shader")]
        public Shader skyCaptureShader;

        [InspectorName("Debug Shader")]
        public Shader debugShader;

        [HideInInspector]
        public HoGeometryBufferDebugMode debugMode = HoGeometryBufferDebugMode.Off;

        [HideInInspector]
        public bool debugInSceneView = true;

        [HideInInspector]
        public bool debugInGameView;

        [HideInInspector]
        [Min(0.0f)]
        public float debugDepthNear = 0.0f;

        [HideInInspector]
        [Min(0.0001f)]
        public float debugDepthFar = 25.0f;
    }

    public enum HoGeometryBufferRenderScale
    {
        [InspectorName("Full")]
        Full = 1,
        [InspectorName("Half")]
        Half = 2,
        [InspectorName("Quarter")]
        Quarter = 4
    }
}
