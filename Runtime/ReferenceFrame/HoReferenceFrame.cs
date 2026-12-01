using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace lilToon.URP.Extensions.ReferenceFrame
{
    // Local-axis choices. The producer has no camera or object-identity state.
    public enum HoReferenceAxis
    {
        [InspectorName("+Y (Up)")] Up = 0,
        [InspectorName("-Y (Down)")] Down = 1,
        [InspectorName("+X (Right)")] Right = 2,
        [InspectorName("-X (Left)")] Left = 3,
        [InspectorName("+Z (Forward)")] Forward = 4,
        [InspectorName("-Z (Backward)")] Backward = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HoReferenceFrameData : IEquatable<HoReferenceFrameData>
    {
        public Vector4 originValid;
        public Vector4 forward;
        public Vector4 right;
        public Vector4 up;
        public bool IsValid => originValid.w > 0.5f;
        public bool Equals(HoReferenceFrameData other) => originValid.Equals(other.originValid)
            && forward.Equals(other.forward) && right.Equals(other.right) && up.Equals(other.up);
    }

    /// <summary>Dynamic object/bone frame. Camera-relative evaluation belongs to its consumer.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Ho Reference Frame")]
    [MovedFrom(true, "lilToon.URP.Extensions.GeometryData", null, "HoGeometryDataReferenceFrame")]
    public sealed class HoReferenceFrame : MonoBehaviour
    {
        [InspectorName("方向来源（骨骼 Transform）")]
        [Tooltip("提供世界原点与方向，例如 Head 骨骼。它是方向来源，作用对象在下面的 Renderer 列表中指定。")]
        public Transform reference;
        [InspectorName("前轴")] public HoReferenceAxis forwardAxis = HoReferenceAxis.Forward;
        [InspectorName("右轴")] public HoReferenceAxis rightAxis = HoReferenceAxis.Right;
        [InspectorName("上轴")] public HoReferenceAxis upAxis = HoReferenceAxis.Up;
        [InspectorName("作用 Renderer")]
        [Tooltip("扁平列表，支持 SkinnedMeshRenderer 与 MeshRenderer，不需要别名或 OB 引用。空列表只尝试同对象上的 Renderer，不自动扩展整个角色。")]
        public List<Renderer> targetRenderers = new List<Renderer>();
        private void OnEnable() => HoReferenceFrameRegistry.Register(this);
        private void OnDisable() => HoReferenceFrameRegistry.Unregister(this);
        public bool TryGetFrame(out HoReferenceFrameData data)
        {
            data = default;
            if (!isActiveAndEnabled) return false;
            return Sample(reference, forwardAxis, rightAxis, upAxis, out data);
        }
        public IEnumerable<Renderer> GetTargetRenderers()
        {
            if (targetRenderers.Count == 0)
            {
                if (TryGetComponent<Renderer>(out var renderer)) yield return renderer;
                yield break;
            }
            foreach (var renderer in targetRenderers) if (renderer != null) yield return renderer;
        }

        public static bool Sample(Transform source, HoReferenceAxis forwardAxis,
            HoReferenceAxis rightAxis, HoReferenceAxis upAxis, out HoReferenceFrameData data)
        {
            data = default;
            if (source == null) return false;
            Vector3 position = source.position;
            data.originValid = new Vector4(position.x, position.y, position.z, 1);
            data.forward = Axis(source, forwardAxis).normalized;
            data.right = Axis(source, rightAxis).normalized;
            data.up = Axis(source, upAxis).normalized;
            return true;
        }

        private static Vector3 Axis(Transform source, HoReferenceAxis axis)
        {
            switch (axis)
            {
                case HoReferenceAxis.Up: return source.up;
                case HoReferenceAxis.Down: return -source.up;
                case HoReferenceAxis.Right: return source.right;
                case HoReferenceAxis.Left: return -source.right;
                case HoReferenceAxis.Forward: return source.forward;
                default: return -source.forward;
            }
        }
    }
}
