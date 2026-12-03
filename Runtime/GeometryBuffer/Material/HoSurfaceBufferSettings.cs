using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.SurfaceBuffer
{
    /// <summary>Geometry Buffer 材质调试模式。数值与 Volume 序列化及调试 shader 一致。</summary>
    public enum HoSurfaceBufferDebugMode
    {
        [InspectorName("Off")]
        Off = 0,
        [InspectorName("Color")]
        Color,
        [InspectorName("Normal")]
        Normal,
        [InspectorName("Material")]
        Material,
        [InspectorName("Reflection")]
        Reflection,
        [InspectorName("Classification")]
        Classification,
        [InspectorName("Owner")]
        Owner,
        [InspectorName("Class Id")]
        ClassId,
        /// <summary>语义 lane 的 owner（与数值面同一个身份）：绿 = 与 OB 层 0 一致 / 橙 = 不一致 / 红 = 没人写 / 洋红 = OB 没产出。</summary>
        [InspectorName("Semantic Owner")]
        SemanticOwner,
        /// <summary>8 条语义 lane 铺成 4×2 网格：每格一个 lane，通道 = (SemanticId÷255, value, 写了没有)；未写画暗红。</summary>
        [InspectorName("Semantic Lanes")]
        SemanticLanes,
        [InspectorName("Emission")]
        Emission = 10,
        [InspectorName("Depth")]
        Depth = 11,
        [InspectorName("Geometry Association")]
        GeometryAssociation = 12,
        [InspectorName("Geometry Normal")]
        GeometryNormal = 13,
        [UnityEngine.InspectorName("All")]
        All = 255
    }

    [Serializable]
    public sealed class HoSurfaceBufferSettings
    {
        [HideInInspector] // Runtime snapshots overwrite these legacy Renderer Data values.
        public bool enabled = true;

        [HideInInspector]
        public bool alwaysProduce;

        /// <summary>允许 Region Mask 捕获材质限定使用的语义权重。</summary>
        public bool enableSemanticLanes = true;

        [Tooltip("RenderGraph 语义关联归约；只为支持 Scalar V1 pass 且采样域匹配的材质发布 W/V。")]
        public bool enableCorrelatedSemantics = true;

        public LayerMask layerMask = -1;

        public int minRenderQueue;

        /// <summary>数值生产要求上不透明队列末尾 GeometryLast。</summary>
        public int maxRenderQueue = (int)RenderQueue.GeometryLast;

        /// <summary>须与 Geometry Buffer 事件一致。</summary>
        public RenderPassEvent passEvent = RenderPassEvent.BeforeRenderingOpaques;

        [HideInInspector] // Legacy serialized value; presentation is fixed by HoDebugRenderPass.
        public RenderPassEvent debugPassEvent = RenderPassEvent.AfterRenderingPostProcessing;

        [NonSerialized]
        public HoSurfaceBufferDebugMode debugMode = HoSurfaceBufferDebugMode.Off;

        [NonSerialized]
        public bool debugInSceneView = true;

        [NonSerialized]
        public bool debugInGameView = true;

        public void CopyFrom(HoSurfaceBufferSettings source)
        {
            if (source == null)
            {
                return;
            }

            enabled = source.enabled;
            alwaysProduce = source.alwaysProduce;
            enableSemanticLanes = source.enableSemanticLanes;
            enableCorrelatedSemantics = source.enableCorrelatedSemantics;
            layerMask = source.layerMask;
            minRenderQueue = source.minRenderQueue;
            maxRenderQueue = source.maxRenderQueue;
            passEvent = source.passEvent;
            debugPassEvent = source.debugPassEvent;
            debugMode = source.debugMode;
            debugInSceneView = source.debugInSceneView;
            debugInGameView = source.debugInGameView;
        }
    }
}
