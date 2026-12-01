using System.Collections.Generic;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;

namespace lilToon.URP.Extensions.CharacterShadow
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Ho-CharacterShadow")]
    public sealed class HoCharacterShadow : MonoBehaviour
    {
        internal static readonly List<HoCharacterShadow> Active = new List<HoCharacterShadow>();

        [InspectorName("区域遮罩"), Tooltip("为局部主光阴影提供接收选区。")]
        public HoObjectBufferGroup objectGroup;
        [InspectorName("接收整组"), Tooltip("接收该 OB 组的所有部件，包括以后新增的部件。关闭后只接收勾选的部件。")]
        public bool receiveWholeGroup = true;
        [InspectorName("接收部件"), Tooltip("从 OB 组已有部件中勾选。物体在 OB 的「部件 → 渲染器」中配置。指定部件模式下，未勾选任何部件就不接收。")]
        public List<string> receiverParts = new List<string>();
        [HideInInspector] public bool useNamedSelections;
        [HideInInspector] public List<string> receiverSelectionIds = new List<string>();
        [InspectorName("包围盒锚点"), Tooltip("留空时用本物体。Center/Size 在该锚点的本地空间里解释，场景手柄直接编辑这个盒。")]
        public Transform boundsAnchor;
        [InspectorName("中心"), Tooltip("接收盒在锚点本地空间的中心。")]
        public Vector3 center = new Vector3(0, 1, 0);
        [InspectorName("尺寸"), Tooltip("接收盒在锚点本地空间的尺寸。必须覆盖角色的动作范围；自动计算是一次性工具，不会每帧跟随蒙皮。")]
        public Vector3 size = new Vector3(2, 2.5f, 2);
        [InspectorName("边缘回退"), Range(0, 0.25f), Tooltip("包围盒边缘回退普通天光投影的比例，用来软化盒边界的接缝。")]
        public float edgeBlend = 0.05f;

        public Transform Anchor => boundsAnchor != null ? boundsAnchor : transform;
        public bool UsesNamedSelections => useNamedSelections || (objectGroup != null && objectGroup.UsesNamedRegions);
        public Bounds LocalBounds => new Bounds(center, size);
        [System.NonSerialized] public string status = "等待 CS Renderer Feature";
        [System.NonSerialized] public int atlasSlice = -1;
        [System.NonSerialized] public float depthRange;
        [System.NonSerialized] public float worldUnitsPerTexel;

        private void Reset() { objectGroup = GetComponentInParent<HoObjectBufferGroup>(); }
        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() { Active.Remove(this); atlasSlice = -1; status = "已停用"; }
        private void OnValidate()
        {
            size = Vector3.Max(size, Vector3.one * 0.01f);
            edgeBlend = Mathf.Clamp(edgeBlend, 0, 0.25f);
        }

        public void GetReceiverRenderers(List<Renderer> destination)
        {
            destination.Clear();
            if (UsesNamedSelections)
            {
                if (objectGroup != null) objectGroup.GetSelectionRenderers(receiverSelectionIds, destination);
                return;
            }
            if (objectGroup == null || (!receiveWholeGroup && receiverParts.Count == 0)) return;
            objectGroup.GetAssignedRenderers(destination, receiveWholeGroup ? null : receiverParts);
        }

        public void GetWorldCorners(Vector3[] corners)
        {
            Vector3 half = size * 0.5f;
            for (int i = 0; i < 8; i++)
                corners[i] = Anchor.TransformPoint(center + Vector3.Scale(half,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
        }

        private void OnDrawGizmosSelected()
        {
            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Anchor.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.85f, 1, 1);
            Gizmos.DrawWireCube(center, size);
            Gizmos.matrix = previous;
        }
    }
}
