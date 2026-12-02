using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryData;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>Scene-side surface and selection queries, available before screen textures are produced.</summary>
    public static class HoACSurfaceCatalog
    {
        public static int Revision
        {
            get { HoObjectBufferRegistry.EnsureBuilt(); return HoObjectBufferRegistry.Version; }
        }

        public static IReadOnlyList<string> SharedSelectionNames => HoObjectBufferRegistry.GetSelectionNames();
        public static int NamedSelectionCount => HoObjectBufferRegistry.DeclaredSelectionCount;

        public static uint GetSurfaceIdentity(Renderer renderer)
        {
            HoObjectBufferRegistry.EnsureBuilt();
            return HoGeometryRendererBinding.GetManagedValue(renderer) & 0xffffu;
        }

        public static bool TryGetScope(HoObjectBufferGroup mask, out int scope)
        {
            HoObjectBufferRegistry.EnsureBuilt();
            scope = mask != null && mask.isActiveAndEnabled && HoObjectBufferRegistry.IsGroupValid(mask)
                ? mask.groupId : 0;
            return scope is > 0 and < 256;
        }

        internal static int ResolveSharedSelection(string name) => (int)HoObjectBufferRegistry.GetSelectionId(name);
        internal static int ResolveLocalSelection(HoObjectBufferGroup mask, string localId) =>
            TryGetScope(mask, out _) ? (int)HoObjectBufferRegistry.GetSelectionId(mask, localId) : 0;

        public static void CollectRenderers(HoObjectBufferGroup mask, List<Renderer> destination)
        {
            destination.Clear();
            if (TryGetScope(mask, out _)) mask.GetAssignedRenderers(destination);
        }

        public static void CollectRenderers(HoObjectBufferGroup mask, IReadOnlyList<string> localIds, List<Renderer> destination)
        {
            CollectRenderers(mask, destination);
            if (destination.Count == 0) return;
            var selections = ResolveLocalSelections(mask, localIds);
            destination.RemoveAll(renderer => !MatchesSelection(GetSurfaceIdentity(renderer), selections));
        }

        internal static void CollectReceiverIdentities(HoObjectBufferGroup mask, int scope, IReadOnlyList<string> localIds,
            List<uint> destination)
        {
            destination.Clear();
            if (localIds == null || localIds.Count == 0) return;
            Span<uint> selections = localIds.Count <= 64 ? stackalloc uint[localIds.Count] : new uint[localIds.Count];
            ResolveLocalSelections(mask, localIds, selections);
            foreach (var row in HoObjectBufferRegistry.GetGroupPartRows(scope))
                if (MatchesSelection(row.partId, selections)) destination.Add(row.partId);
        }

        private static uint[] ResolveLocalSelections(HoObjectBufferGroup mask, IReadOnlyList<string> ids)
        {
            if (ids == null || ids.Count == 0) return Array.Empty<uint>();
            var selections = new uint[ids.Count];
            ResolveLocalSelections(mask, ids, selections);
            return selections;
        }

        private static void ResolveLocalSelections(HoObjectBufferGroup mask, IReadOnlyList<string> ids, Span<uint> selections)
        {
            for (int i = 0; i < selections.Length; i++) selections[i] = (uint)ResolveLocalSelection(mask, ids[i]);
        }

        private static bool MatchesSelection(uint identity, ReadOnlySpan<uint> selections)
        {
            foreach (uint selection in selections)
                if (HoObjectBufferRegistry.IsSelectionMember(identity, selection)) return true;
            return false;
        }

        internal static void ProjectSemanticLanes(HoObjectBufferGroup mask, int scope, Func<int, string> binding, uint[] surfaces)
        {
            Span<uint> selections = stackalloc uint[HoSemanticSchema.ResolvedLaneCount];
            for (int lane = 0; lane < selections.Length; lane++)
                selections[lane] = (uint)ResolveLocalSelection(mask, binding(lane));
            foreach (var row in HoObjectBufferRegistry.GetGroupPartRows(scope))
            {
                uint bits = 0x100u; // Explicit binding also represents a surface with zero matching lanes.
                for (int lane = 0; lane < selections.Length; lane++)
                    if (HoObjectBufferRegistry.IsSelectionMember(row.partId, selections[lane])) bits |= 1u << lane;
                surfaces[row.partId] = bits;
            }
        }
    }
}
