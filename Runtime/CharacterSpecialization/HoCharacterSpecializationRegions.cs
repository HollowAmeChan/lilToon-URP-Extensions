using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;

namespace lilToon.URP.Extensions.CharacterSpecialization
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Ho Character Specialization Regions")]
    public sealed class HoCharacterSpecializationRegions : MonoBehaviour
    {
        public HoObjectBufferGroup objectGroup;
        [InspectorName("主体轮廓")]
        public string subjectOutline;
        [InspectorName("脸色来源与前发投影接收")]
        public string face;
        [InspectorName("前发投射与脸色扩散接收")]
        public string frontHair;
        [InspectorName("眼透颜色来源")]
        public string eyes;
        [InspectorName("眼透范围")]
        public string eyeReveal;
        [InspectorName("配件遮罩")]
        public string accessory;
        [InspectorName("增强轮廓来源")]
        public string enhancedOutline;
        [HideInInspector] public string reserved;

        private static readonly HashSet<HoCharacterSpecializationRegions> Active = new HashSet<HoCharacterSpecializationRegions>();
        private static readonly uint[] Masks = new uint[1 << 16];
        private static readonly int MasksId = Shader.PropertyToID("_HoCharacterRegionMasks");
        private static readonly int ActiveId = Shader.PropertyToID("_HoCharacterRegionMasksEnabled");
        private static readonly HashSet<HoObjectBufferGroup> Compiled = new HashSet<HoObjectBufferGroup>();
        private static GraphicsBuffer buffer;

        private void Reset() => objectGroup = GetComponentInParent<HoObjectBufferGroup>();
        private void OnEnable() { Active.Add(this); HoObjectBufferRegistry.MarkDirty(); }
        private void OnDisable() { Active.Remove(this); HoObjectBufferRegistry.MarkDirty(); }
        private void OnValidate() => HoObjectBufferRegistry.MarkDirty();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        private static void Bind()
        {
            HoObjectBufferRegistry.Rebuilt -= Rebuild;
            HoObjectBufferRegistry.Rebuilt += Rebuild;
            if (!HoObjectBufferRegistry.SupportsStructuredBuffer) return;
            if (buffer == null || !buffer.IsValid())
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Masks.Length, sizeof(uint)) { name = "Ho Character Specialization Regions" };
            Shader.SetGlobalBuffer(MasksId, buffer);
            Shader.SetGlobalFloat(ActiveId, 0);
            HoObjectBufferRegistry.MarkDirty();
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Release;
#endif
            Application.quitting -= Release;
            Application.quitting += Release;
        }

        private static void Release()
        {
            buffer?.Dispose();
            buffer = null;
            Shader.SetGlobalFloat(ActiveId, 0);
        }

        private static void Rebuild()
        {
            if (buffer == null || !buffer.IsValid()) return;
            Shader.SetGlobalFloat(ActiveId, Active.Count > 0 ? 1 : 0);
            if (Active.Count == 0) return;
            Array.Clear(Masks, 0, Masks.Length);
            Compiled.Clear();
            Span<uint> selections = stackalloc uint[8];
            foreach (var source in Active)
            {
                var group = source.objectGroup;
                if (group == null || !group.isActiveAndEnabled || !HoObjectBufferRegistry.IsGroupValid(group)
                    || group.groupId <= 0 || !Compiled.Add(group)) continue;

                selections[0] = HoObjectBufferRegistry.GetSelectionId(group, source.subjectOutline);
                selections[1] = HoObjectBufferRegistry.GetSelectionId(group, source.face);
                selections[2] = HoObjectBufferRegistry.GetSelectionId(group, source.frontHair);
                selections[3] = HoObjectBufferRegistry.GetSelectionId(group, source.eyes);
                selections[4] = HoObjectBufferRegistry.GetSelectionId(group, source.eyeReveal);
                selections[5] = HoObjectBufferRegistry.GetSelectionId(group, source.accessory);
                selections[6] = HoObjectBufferRegistry.GetSelectionId(group, source.enhancedOutline);
                selections[7] = HoObjectBufferRegistry.GetSelectionId(group, source.reserved);
                foreach (var surface in HoObjectBufferRegistry.GetGroupPartRows(group.groupId))
                {
                    uint mask = 0x100u;
                    for (int role = 0; role < selections.Length; role++)
                        if (HoObjectBufferRegistry.IsSelectionMember(surface.partId, selections[role])) mask |= 1u << role;
                    Masks[surface.partId] = mask;
                }
            }
            buffer.SetData(Masks);
        }
    }
}
