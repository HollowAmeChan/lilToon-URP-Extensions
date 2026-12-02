using System;
using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    [Serializable]
    public sealed class HoObjectBufferSelectionEntry
    {
        [InspectorName("选区名称")]
        public string name = "新选区";

        [HideInInspector]
        public string localId = Guid.NewGuid().ToString("N");

        [InspectorName("共享名称")]
        [Tooltip("多个区域遮罩发布同一共享名称时，场景级查询会合并这些选区。")]
        public string sharedName;

        [InspectorName("调试色")]
        public Color displayColor = new(.2f, .6f, 1f, 1f);

        [InspectorName("包含子级")]
        public bool includeChildren = true;

        [InspectorName("成员")]
        [Tooltip("成员以已登记的 Renderer 为单位，同一个表面可以加入多个选区。")]
        public UnityEngine.Object[] renderers;
    }
}
