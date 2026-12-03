using System;
using UnityEngine;

namespace lilToon.URP.Extensions.PostProcessing
{
    [Serializable]
    public sealed class ImageProcessStackSettings
    {
        [Tooltip("自定义材质图层未指定 Shader 时使用。在 Volume 中启用图像处理。")]
        public Shader defaultLayerShader;
    }
}
