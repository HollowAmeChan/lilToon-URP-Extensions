using System;
using lilToon.URP.Extensions.CharacterShadow;
using lilToon.URP.Extensions.RTShadow;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Shadows
{
    [Serializable]
    public sealed class HoShadowsDebugModeParameter : VolumeParameter<HoShadowsDebugMode>
    {
        public HoShadowsDebugModeParameter(HoShadowsDebugMode value, bool overrideState = false)
            : base(value, overrideState) { }
    }

    [Serializable, VolumeComponentMenu(HoVolumeNames.Shadows)]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
#if UNITY_6000_3_OR_NEWER
    [DisplayInfo(name = HoVolumeNames.Shadows)]
#endif
    public sealed class HoShadowsVolume : VolumeComponent, IPostProcessComponent
    {
        public HoShadowsVolume()
        {
#if !UNITY_6000_3_OR_NEWER
            displayName = HoVolumeNames.Shadows;
#endif
        }

        [InspectorName("启用屏幕阴影"), Tooltip("逐相机控制 Ho Shadows 的解析与发布。关闭时保留 URP 自身的阴影生产及材质的烘焙阴影。")]
        public BoolParameter enable = new(true);

        [InspectorName("附加灯预算"), Tooltip("Full 最多解析的原生点光及聚光数。0 停止发布逐灯屏幕结果。")]
        public NoInterpClampedIntParameter additionalLightBudget = new(4, 0, 16);

        [InspectorName("早队列透明接收")]
        public BoolParameter earlyTransparentShadows = new(true);
        [InspectorName("常规透明接收")]
        public BoolParameter transparentEyeShadows = new(true);
        [InspectorName("加权 OIT 接收")]
        public BoolParameter weightedOitShadows = new(true);

        [InspectorName("角色局部阴影")]
        public BoolParameter characterShadows = new(true);
        [InspectorName("单角色分辨率")]
        public HoCharacterShadowResolutionParameter characterResolution = new(HoCharacterShadowResolution.R2048);
        [InspectorName("角色阴影软边（纹素）"), Tooltip("以角色图块纹素为单位的固定 PCF 半径。适用于软阴影灯。")]
        public ClampedFloatParameter characterSoftnessRadius = new(HoShadowsCharacterSettings.DefaultPcfRadius, 1, 2);

        [InspectorName("光线追踪阴影"), Tooltip("显式关闭时，Full 不接收当前相机的 RT 阴影。独立 Ho-RTShadow 由自身控制生产。托管 RT 仍需开启 Feature 的 RT 总开关。")]
        public BoolParameter rayTracedShadows = new(true);
        [InspectorName("RT 阴影重建")]
        public HoRTShadowReconstructionParameter rayTracedReconstruction = new(HoRTShadowReconstruction.Raw);
        [InspectorName("主光角直径（度）")]
        public ClampedFloatParameter rayTracedAngularDiameter = new(0, 0, 8);
        [InspectorName("原始参考样本数")]
        public ClampedIntParameter rayTracedSamplesPerPixel = new(1, 1, 4096);
        [InspectorName("同帧估计数")]
        public ClampedIntParameter rayTracedSingleFrameEstimates = new(1, 1, 256);
        [InspectorName("采样种子")]
        public IntParameter rayTracedSamplingSeed = new(0);

        [InspectorName("调试模式")]
        public HoShadowsDebugModeParameter debugMode = new(HoShadowsDebugMode.Off);
        [InspectorName("附加灯结果槽"), Tooltip("按当前相机已解析的槽位选择，从 0 开始。灯集合变化时槽位可变。")]
        public NoInterpClampedIntParameter debugLightSlot = new(0, 0, 15);
        [InspectorName("场景视图")]
        public BoolParameter debugInSceneView = new(true);
        [InspectorName("游戏视图")]
        public BoolParameter debugInGameView = new(false);

        public bool IsActive() => enable.value;
        public bool IsTileCompatible() => false;

        internal static HoShadowsVolume GetActive(VolumeStack stack)
        {
            var volume = stack?.GetComponent<HoShadowsVolume>();
            return volume != null && volume.active ? volume : null;
        }

        internal static T Value<T>(VolumeParameter<T> parameter, T fallback) =>
            parameter != null && parameter.overrideState ? parameter.value : fallback;

        internal bool HasDebugOverride => debugMode.overrideState;

        internal static bool ResolveRayTracedEnable(VolumeStack stack, bool fallback)
        {
            var legacy = stack?.GetComponent<HoRTShadowVolume>();
            var volume = GetActive(stack);
            bool legacyEnabled = legacy != null && legacy.active ? Value(legacy.enable, fallback) : fallback;
            return Value(volume?.enable, true) && Value(volume?.rayTracedShadows, legacyEnabled);
        }

        internal void ApplyRayTracedSettings(HoRTShadowSettings settings, ref int overrides)
        {
            Apply(rayTracedShadows, ref settings.enabled, ref overrides);
            if (!Value(enable, true)) settings.enabled = false;
            Apply(rayTracedReconstruction, ref settings.reconstruction, ref overrides);
            Apply(rayTracedAngularDiameter, ref settings.angularDiameter, ref overrides);
            Apply(rayTracedSamplesPerPixel, ref settings.samplesPerPixel, ref overrides);
            Apply(rayTracedSingleFrameEstimates, ref settings.singleFrameEstimates, ref overrides);
            Apply(rayTracedSamplingSeed, ref settings.samplingSeed, ref overrides);
            if (HasDebugOverride) settings.debugMode = HoRTShadowDebugMode.Off;
        }

        private static void Apply<T>(VolumeParameter<T> parameter, ref T destination, ref int overrides)
        {
            if (!parameter.overrideState) return;
            destination = parameter.value;
            overrides++;
        }
    }
}
