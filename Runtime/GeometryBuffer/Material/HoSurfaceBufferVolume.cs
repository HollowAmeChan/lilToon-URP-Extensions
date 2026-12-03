using System;
using lilToon.URP.Extensions.GeometryBuffer;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.SurfaceBuffer
{
    [Serializable]
    public sealed class HoSurfaceBufferDebugModeParameter : VolumeParameter<HoSurfaceBufferDebugMode>
    {
        public HoSurfaceBufferDebugModeParameter(HoSurfaceBufferDebugMode value, bool overrideState = false)
            : base(value, overrideState)
        {
        }

        public override void Interp(HoSurfaceBufferDebugMode from, HoSurfaceBufferDebugMode to, float t)
        {
            value = t > 0.0f ? to : from;
        }
    }

    /// <summary>Per-camera geometry production and diagnostic views.</summary>
    [Serializable]
    [VolumeComponentMenu(HoVolumeNames.SurfaceBuffer)]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
#if UNITY_6000_3_OR_NEWER
    [DisplayInfo(name = HoVolumeNames.SurfaceBuffer)]
#endif
    public sealed class HoSurfaceBufferVolume : VolumeComponent, IPostProcessComponent
    {
        public HoSurfaceBufferVolume()
        {
#if !UNITY_6000_3_OR_NEWER
            displayName = HoVolumeNames.SurfaceBuffer;
#endif
        }

        [InspectorName("启用"), Tooltip("为当前相机生成几何数据。")]
        public BoolParameter enable = new BoolParameter(false);

        [InspectorName("材质表面"), Tooltip("允许按需生成材质数值和材质语义。")]
        public BoolParameter materialSurface = new BoolParameter(false);

        [InspectorName("天空"), Tooltip("生成供屏幕效果读取的天空纹理。")]
        public BoolParameter sky = new BoolParameter(false);

        [InspectorName("始终输出材质数值"), Tooltip("兼容未声明材质数据需求的效果。")]
        public BoolParameter alwaysProduce = new BoolParameter(false);

        [InspectorName("几何视图")]
        public EnumParameter<HoGeometryBufferDebugMode> geometryDebugMode =
            new EnumParameter<HoGeometryBufferDebugMode>(HoGeometryBufferDebugMode.Off);

        [InspectorName("材质视图")]
        public HoSurfaceBufferDebugModeParameter debugMode =
            new HoSurfaceBufferDebugModeParameter(HoSurfaceBufferDebugMode.Off);

        [InspectorName("深度起点"), Tooltip("深度视图中显示为黑的距离。")]
        public MinFloatParameter debugDepthNear = new MinFloatParameter(0, 0);

        [InspectorName("深度终点"), Tooltip("深度视图中显示为白的距离。")]
        public MinFloatParameter debugDepthFar = new MinFloatParameter(25, 0.0001f);

        [InspectorName("场景视图")]
        public BoolParameter debugInSceneView = new BoolParameter(true);

        [InspectorName("游戏视图")]
        public BoolParameter debugInGameView = new BoolParameter(true);

        public bool IsActive() => HoVolumeActivation.IsEnabled(this, enable);

        public bool IsTileCompatible()
        {
            return false;
        }
    }
}
