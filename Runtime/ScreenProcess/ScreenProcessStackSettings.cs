using System;
using UnityEngine;

namespace lilToon.URP.Extensions.PostProcessing
{
    [Serializable]
    public sealed class ScreenProcessStackSettings
    {
        [Tooltip("自定义材质图层未指定 Shader 时使用。在 Volume 中启用屏幕处理。")]
        public Shader defaultLayerShader;

        [Tooltip("区域遮罩不可用时，投影备用遮罩包含的对象层。")]
        public LayerMask subjectLayerMask = -1;

        [Tooltip("投影备用遮罩包含的最低渲染队列。")]
        public int subjectMinRenderQueue = 0;

        [Tooltip("投影备用遮罩包含的最高渲染队列。")]
        public int subjectMaxRenderQueue = (int)UnityEngine.Rendering.RenderQueue.GeometryLast;

        [Tooltip("覆盖绘制投影备用遮罩时使用的 Shader。")]
        public Shader subjectMaskShader;
    }
}
