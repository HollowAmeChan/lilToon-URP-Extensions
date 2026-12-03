using System;
using lilToon.URP.Extensions.AttributeComposite;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    [Serializable]
    public sealed class HoObjectBufferDebugModeParameter : VolumeParameter<HoObjectBufferDebugMode>
    {
        public HoObjectBufferDebugModeParameter(HoObjectBufferDebugMode value, bool overrideState = false)
            : base(value, overrideState)
        {
        }

        public override void Interp(HoObjectBufferDebugMode from, HoObjectBufferDebugMode to, float t)
        {
            value = t > 0.0f ? to : from;
        }
    }

    [Serializable]
    [VolumeComponentMenu(HoVolumeNames.ObjectBuffer)]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
#if UNITY_6000_3_OR_NEWER
    [DisplayInfo(name = HoVolumeNames.ObjectBuffer)]
#endif
    public sealed class HoObjectBufferVolume : VolumeComponent, IPostProcessComponent
    {
        public HoObjectBufferVolume()
        {
#if !UNITY_6000_3_OR_NEWER
            displayName = HoVolumeNames.ObjectBuffer;
#endif
        }

        [InspectorName("启用")]
        public BoolParameter enable = new BoolParameter(false);

        [InspectorName("发布选区查询"), Tooltip("供后续效果按名称查询遮罩。仅需身份缓冲时可以关闭。")]
        public BoolParameter publishQueries = new BoolParameter(true);

        [InspectorName("调试模式")]
        public HoObjectBufferDebugModeParameter debugMode = new HoObjectBufferDebugModeParameter(HoObjectBufferDebugMode.Off);

        [InspectorName("场景视图")]
        public BoolParameter debugInSceneView = new BoolParameter(true);

        [InspectorName("游戏视图")]
        public BoolParameter debugInGameView = new BoolParameter(false);

        [InspectorName("遮罩调试模式")]
        public HoAttributeCompositeDebugModeParameter maskDebugMode =
            new HoAttributeCompositeDebugModeParameter(HoAttributeCompositeDebugMode.Off);

        [Tooltip("选择当前已登记的分类。彩色总览中点击名称可突出显示，重叠选区或语义会混色。")]
        public HoACDebugCategoryParameter maskDebugCategory = new HoACDebugCategoryParameter(HoACDebugCategory.Parts);

        public HoACSemanticNameParameter maskDebugTarget = new HoACSemanticNameParameter(string.Empty);

        [Tooltip("单项遮罩与对照诊断使用材质限定的稳定名称。")]
        public HoACSemanticNameParameter maskDebugSemanticName = new HoACSemanticNameParameter("Face");

        [Tooltip("按 Region Mask 组件登记的具名选区查询其屏幕覆盖率。")]
        public HoACSemanticNameParameter maskDebugSelectionName = new HoACSemanticNameParameter("Selection");

        public NoInterpClampedIntParameter maskDebugGroupId = new NoInterpClampedIntParameter(1, 1, 255);
        public BoolParameter maskDebugInSceneView = new BoolParameter(true);
        public BoolParameter maskDebugInGameView = new BoolParameter(true);

        public bool IsActive()
        {
            return enable.value;
        }

        public bool IsTileCompatible()
        {
            return false;
        }
    }
}
