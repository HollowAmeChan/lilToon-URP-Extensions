using System.Collections.Generic;
using UnityEngine;

namespace lilToon.URP.Extensions.PlanarReflection
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/lilToon URP/Ho 平面反射探针")]
    public sealed class HoPlanarReflectionProbe : MonoBehaviour
    {
        [SerializeField, InspectorName("接收面")]
        private List<HoPlanarReflectionReceiver> receivers = new List<HoPlanarReflectionReceiver>();

        [SerializeField, InspectorName("影响半径"), Tooltip("世界单位。X、Z 为面内范围，Y 为镜面两侧的影响厚度。")]
        private Vector3 influenceExtents = new Vector3(10f, 0.1f, 10f);

        [SerializeField, Min(0f), InspectorName("最大接收距离"), Tooltip("从相机到接收面的距离。0 表示不限。")]
        private float maxViewDistance = 100f;

        [SerializeField, InspectorName("优先级")] private int priority;
        [SerializeField, InspectorName("反射场景视图")] private bool reflectSceneView = true;
        [SerializeField, Min(1), InspectorName("更新帧间隔")] private int frameInterval = 1;
        [SerializeField, InspectorName("捕获时隐藏接收面")] private bool hideReceiversInCapture = true;
        [SerializeField, InspectorName("捕获设置")]
        private HoPlanarReflectionCaptureSettings captureSettings = HoPlanarReflectionCaptureSettings.Default;

        internal IReadOnlyList<HoPlanarReflectionReceiver> Receivers => receivers;
        internal Vector3 InfluenceExtents => Vector3.Max(influenceExtents, Vector3.one * 0.001f);
        internal float MaxViewDistance => maxViewDistance;
        internal int Priority => priority;
        internal bool ReflectSceneView => reflectSceneView;
        internal int FrameInterval => Mathf.Max(1, frameInterval);
        internal bool HideReceiversInCapture => hideReceiversInCapture;
        internal HoPlanarReflectionCaptureSettings CaptureSettings => captureSettings;

        internal Bounds InfluenceBounds
        {
            get
            {
                Vector3 extents = InfluenceExtents;
                Vector3 size = Abs(transform.right) * extents.x + Abs(transform.up) * extents.y
                    + Abs(transform.forward) * extents.z;
                return new Bounds(transform.position, size * 2f);
            }
        }

        private void OnEnable()
        {
            SynchronizeReceivers();
            HoPlanarReflectionProbeScheduler.Register(this);
        }

        private void OnDisable() => HoPlanarReflectionProbeScheduler.Unregister(this);

        [ContextMenu("从来源材质同步")]
        public void SynchronizeReceivers()
        {
            foreach (HoPlanarReflectionReceiver receiver in receivers)
                receiver?.Synchronize();
        }

        private void OnDrawGizmosSelected()
        {
            Matrix4x4 previous = Gizmos.matrix;
            Color color = Gizmos.color;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(Vector3.zero, InfluenceExtents * 2f);
            Gizmos.DrawLine(Vector3.zero, Vector3.up * Mathf.Max(0.25f, InfluenceExtents.y));
            Gizmos.color = color;
            Gizmos.matrix = previous;
        }

        private static Vector3 Abs(Vector3 value) =>
            new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }
}
