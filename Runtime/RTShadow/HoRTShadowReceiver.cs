using System.Collections.Generic;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;

namespace lilToon.URP.Extensions.RTShadow
{
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Rendering/Ho RT Shadow Receiver")]
    public sealed class HoRTShadowReceiver : MonoBehaviour
    {
        internal static readonly List<HoRTShadowReceiver> Active = new();
        [InspectorName("区域遮罩"), Tooltip("为光追阴影提供接收选区。")]
        public HoObjectBufferGroup objectGroup;
        [HideInInspector] public List<string> receiverSelectionIds = new();
        [InspectorName("接收全部请求灯")] public bool receiveAllLights = true;
        [InspectorName("接收灯")] public List<Light> lights = new();
        private void Reset() { objectGroup = GetComponentInParent<HoObjectBufferGroup>(); }
        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() { Active.Remove(this); }
        public void GetReceiverRenderers(List<Renderer> destination) =>
            HoACSurfaceCatalog.CollectRenderers(objectGroup, receiverSelectionIds, destination);

        internal static uint[] Capture(out int count, Light light = null)
        {
            var bits = new uint[2048]; count = 0;
            var identities = new List<uint>();
            foreach (var declaration in Active)
            {
                if (declaration == null || !declaration.isActiveAndEnabled) continue;
                if (!declaration.receiveAllLights && (light == null || !declaration.lights.Contains(light))) continue;
                var group = declaration.objectGroup;
                if (!HoACSurfaceCatalog.TryGetScope(group, out int scope)) continue;
                HoACSurfaceCatalog.CollectReceiverIdentities(group, scope,
                    declaration.receiverSelectionIds, identities);
                foreach (uint identity in identities)
                {
                    uint flag = 1u << (int)(identity & 31); int index = (int)(identity >> 5);
                    if ((bits[index] & flag) == 0) { bits[index] |= flag; count++; }
                }
            }
            return bits;
        }
    }
}
