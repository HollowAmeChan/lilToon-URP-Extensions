using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryData;
using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    public static partial class HoObjectBufferRegistry
    {
        // Membership is a palette property. Stable surfaces get a slot whether or not they have any memberships.
        // Legacy parts still retain their canonical ID in reserved during the consumer migration.
        const int MembershipHeaderSize = 2;
        static readonly int MembershipId = Shader.PropertyToID("_HoOBSelectionMembership");
        static readonly int MembershipCountId = Shader.PropertyToID("_HoOBSelectionMembershipCount");
        static readonly Dictionary<Renderer, uint> SelectionBindings = new Dictionary<Renderer, uint>();
        static uint[] membershipWords = Array.Empty<uint>();
        static GraphicsBuffer membershipBuffer, placeholderMembership;

        sealed class Membership
        {
            public readonly List<uint> selections = new List<uint>();
            public int fallbackGroup;
        }

        public static IReadOnlyList<string> GetSelectionNames()
        {
            EnsureBuilt();
            return GlobalSelectionNames.AsReadOnly();
        }

        /// <summary>Resolve an internal membership identity to the named part identity.</summary>
        public static uint GetCanonicalPartId(uint identity)
        {
            EnsureBuilt();
            if (!PartRowByPartId.TryGetValue(identity, out int row)) return identity;
            return partRows[row].reserved != 0 ? partRows[row].reserved : identity;
        }

        public static bool IsSelectionMember(uint identity, uint selectionId)
        {
            EnsureBuilt();
            if (selectionId == 0 || selectionId > SelectionCount || !PartRowByPartId.TryGetValue(identity, out int row)) return false;
            int header = row * MembershipHeaderSize;
            return Array.BinarySearch(membershipWords, (int)membershipWords[header],
                (int)membershipWords[header + 1], selectionId) >= 0;
        }

        static void ClearSelectionBindings()
        {
            foreach (var binding in SelectionBindings)
                if (binding.Key != null && (HoGeometryRendererBinding.GetManagedValue(binding.Key) & 0xffffu) == binding.Value)
                    HoGeometryRendererBinding.SetObjectIdentity(binding.Key, 0);
            SelectionBindings.Clear();
        }

        static void BuildSelectionMembership()
        {
            var members = new Dictionary<Renderer, Membership>();
            var stableRenderers = new HashSet<Renderer>();
            var ordered = new List<HoObjectBufferGroup>(Groups);
            ordered.Sort(CompareGroups);
            var assigned = new List<Renderer>();
            foreach (var group in ordered)
            {
                if (!IsGroupValid(group) || !group.stableSurfaceIdentities) continue;
                group.GetAssignedRenderers(assigned);
                foreach (var renderer in assigned)
                {
                    stableRenderers.Add(renderer);
                    if (!members.ContainsKey(renderer)) members.Add(renderer, new Membership { fallbackGroup = group.groupId });
                }
            }
            foreach (var group in ordered)
            {
                if (!IsGroupValid(group) || group.selections == null) continue;
                bool usesNamedRegions = group.UsesNamedRegions;
                foreach (var entry in group.selections)
                {
                    if (entry == null) continue;
                    bool isLocal = !string.IsNullOrEmpty(entry.localId);
                    uint local = isLocal ? GetSelectionId(group, entry.localId) : 0u;
                    uint shared = GetSelectionId(isLocal ? entry.sharedName : entry.name);
                    if (local == 0 && shared == 0) continue;
                    bool requireRegisteredSurface = usesNamedRegions && isLocal;
                    HoObjectBufferGroup.CollectRenderers(entry.renderers, entry.includeChildren, renderer =>
                    {
                        if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) return;
                        if (requireRegisteredSurface && !stableRenderers.Contains(renderer)) return;
                        if (!members.TryGetValue(renderer, out var membership))
                        {
                            membership = new Membership { fallbackGroup = group.groupId };
                            members.Add(renderer, membership);
                        }
                        if (local != 0 && !membership.selections.Contains(local)) membership.selections.Add(local);
                        if (shared != 0 && !membership.selections.Contains(shared)) membership.selections.Add(shared);
                    });
                }
            }

            var rows = new List<HoObjectPartData>[HoObjectBufferPaletteLimits.MaxGroups];
            var names = new List<string>[rows.Length];
            var selectionsById = new Dictionary<uint, List<uint>>();
            for (int group = 1; group < rows.Length; group++)
            {
                rows[group] = new List<HoObjectPartData>();
                names[group] = new List<string>();
                var descriptor = groupRows[group];
                for (int slot = 0; slot < descriptor.slotCount; slot++)
                {
                    int row = (int)descriptor.rowBase + slot;
                    rows[group].Add(partRows[row]);
                    names[group].Add(PartNames[row - 1]);
                }
            }

            // Stable slots are allocated before any legacy membership aliases in their group.
            var renderers = new List<Renderer>(members.Keys);
            renderers.Sort((a, b) =>
            {
                int stable = stableRenderers.Contains(b).CompareTo(stableRenderers.Contains(a));
                return stable != 0 ? stable : a.GetInstanceID().CompareTo(b.GetInstanceID());
            });
            var aliases = new Dictionary<string, uint>(StringComparer.Ordinal);
            int rowCount = partRows.Length, rejected = 0;
            foreach (var renderer in renderers)
            {
                var member = members[renderer];
                uint canonical = HoGeometryRendererBinding.GetManagedValue(renderer) & 0xffffu;
                bool hasPart = PartRowByPartId.TryGetValue(canonical, out int baseRow) && canonical != 0;
                int group = hasPart ? (int)GetGroupId(canonical) : member.fallbackGroup;
                member.selections.Sort();
                string signature = stableRenderers.Contains(renderer) ? null :
                    group + "/" + (hasPart ? canonical : 0) + "/" + string.Join(",", member.selections);
                uint identity;
                if (signature == null || !aliases.TryGetValue(signature, out identity))
                {
                    if (rows[group].Count >= HoObjectBufferPaletteLimits.MaxSlotsPerGroup || rowCount >= HoObjectBufferPaletteLimits.MaxPartRows)
                    {
                        rejected++;
                        continue; // Fail closed: never mark all siblings of a shared part as selected.
                    }
                    identity = MakePartId(group, rows[group].Count);
                    var row = hasPart ? partRows[baseRow] : new HoObjectPartData { displayColor = new Vector4(.2f, .6f, 1, 1) };
                    row.partId = identity;
                    row.reserved = hasPart ? canonical : 0;
                    rows[group].Add(row);
                    names[group].Add(hasPart ? PartNames[baseRow - 1] : "旧版选区成员");
                    if (signature != null) aliases.Add(signature, identity);
                    selectionsById.Add(identity, member.selections);
                    rowCount++;
                }
                if (HoGeometryRendererBinding.SetObjectIdentity(renderer, identity)) SelectionBindings[renderer] = identity;
            }
            if (rejected > 0)
                Debug.LogWarning($"[Ho Region Mask] {rejected} 个 Renderer 超出表面登记容量。每个区域遮罩最多 256 个 ID，场景共 4096 行。");

            var packed = new List<HoObjectPartData>(rowCount) { partRows[0] };
            int membershipCount = rowCount * MembershipHeaderSize;
            foreach (var memberSelections in selectionsById.Values) membershipCount += memberSelections.Count;
            membershipWords = new uint[membershipCount];
            int membershipCursor = rowCount * MembershipHeaderSize;
            PartRowByPartId.Clear();
            PartNames.Clear();
            for (int group = 1; group < rows.Length; group++)
            {
                groupRows[group].rowBase = (uint)packed.Count;
                groupRows[group].slotCount = (uint)rows[group].Count;
                foreach (var row in rows[group])
                {
                    if (selectionsById.TryGetValue(row.partId, out var ids))
                    {
                        int header = packed.Count * MembershipHeaderSize;
                        membershipWords[header] = (uint)membershipCursor;
                        membershipWords[header + 1] = (uint)ids.Count;
                        ids.CopyTo(membershipWords, membershipCursor);
                        membershipCursor += ids.Count;
                    }
                    PartRowByPartId.Add(row.partId, packed.Count);
                    packed.Add(row);
                }
                PartNames.AddRange(names[group]);
            }
            partRows = packed.ToArray();
        }

        static void UploadSelectionMembership()
        {
            membershipBuffer = EnsureBuffer(membershipBuffer, membershipWords.Length, sizeof(uint), membershipWords);
            Shader.SetGlobalBuffer(MembershipId, membershipBuffer);
            Shader.SetGlobalFloat(MembershipCountId, partRows.Length);
        }

        static void ReleaseSelectionMembership()
        {
            membershipBuffer?.Dispose();
            membershipBuffer = null;
        }

        static void BindSelectionMembershipPlaceholder()
        {
            if (placeholderMembership == null)
            {
                placeholderMembership = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MembershipHeaderSize, sizeof(uint));
                placeholderMembership.SetData(new uint[MembershipHeaderSize]);
            }
            Shader.SetGlobalBuffer(MembershipId, placeholderMembership);
            Shader.SetGlobalFloat(MembershipCountId, 0);
        }
    }
}
