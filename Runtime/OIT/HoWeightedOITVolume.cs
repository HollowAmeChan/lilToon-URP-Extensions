using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.OIT
{
    [Serializable, VolumeComponentMenu(HoVolumeNames.WeightedOIT)]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
#if UNITY_6000_3_OR_NEWER
    [DisplayInfo(name = HoVolumeNames.WeightedOIT)]
#endif
    public sealed class HoWeightedOITVolume : VolumeComponent, IPostProcessComponent
    {
        public HoWeightedOITVolume()
        {
#if !UNITY_6000_3_OR_NEWER
            displayName = HoVolumeNames.WeightedOIT;
#endif
        }

        [InspectorName("启用"), Tooltip("为当前相机合成声明加权透明的材质。")]
        public BoolParameter enable = new(false);

        public bool IsActive() => HoVolumeActivation.IsEnabled(this, enable);
        public bool IsTileCompatible() => false;
    }
}
