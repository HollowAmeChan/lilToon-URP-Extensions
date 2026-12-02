using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryData;
using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    public static partial class HoObjectBufferRegistry
    {
        // Membership is keyed by the surface rows already assigned by the registry.
        const int MembershipHeaderSize = 2;
        static readonly int MembershipId = Shader.PropertyToID("_HoOBSelectionMembership");
        static readonly int MembershipCountId = Shader.PropertyToID("_HoOBSelectionMembershipCount");
        static uint[] membershipWords = Array.Empty<uint>();
        static GraphicsBuffer membershipBuffer, placeholderMembership;
        internal static GraphicsBuffer MembershipBuffer => membershipBuffer;

        public static IReadOnlyList<string> GetSelectionNames()
        {
            EnsureBuilt();
            return GlobalSelectionNames.AsReadOnly();
        }

        public static bool IsSelectionMember(uint identity, uint selectionId)
        {
            EnsureBuilt();
            if (selectionId == 0 || selectionId > SelectionCount || !PartRowByPartId.TryGetValue(identity, out int row)) return false;
            int header = row * MembershipHeaderSize;
            return Array.BinarySearch(membershipWords, (int)membershipWords[header],
                (int)membershipWords[header + 1], selectionId) >= 0;
        }

        static void BuildSelectionMembership()
        {
            var members = new List<uint>[partRows.Length];
            var masks = new List<HoObjectBufferGroup>(Groups);
            masks.Sort(CompareGroups);
            foreach (var mask in masks)
            {
                if (!IsGroupValid(mask)) continue;
                foreach (var selection in mask.selections)
                {
                    if (selection == null || string.IsNullOrEmpty(selection.localId)) continue;
                    uint local = GetSelectionId(mask, selection.localId);
                    if (local == 0) continue;
                    uint shared = GetSelectionId(selection.sharedName);

                    HoObjectBufferGroup.CollectRenderers(selection.renderers, selection.includeChildren, renderer =>
                    {
                        uint identity = HoGeometryRendererBinding.GetManagedValue(renderer) & 0xffffu;
                        if (identity == 0 || !PartRowByPartId.TryGetValue(identity, out int row)) return;
                        var ids = members[row] ??= new List<uint>();
                        if (!ids.Contains(local)) ids.Add(local);
                        if (shared != 0 && !ids.Contains(shared)) ids.Add(shared);
                    });
                }
            }

            int cursor = partRows.Length * MembershipHeaderSize;
            int length = cursor;
            foreach (var ids in members) length += ids?.Count ?? 0;
            membershipWords = new uint[length];
            for (int row = 0; row < members.Length; row++)
            {
                var ids = members[row];
                if (ids == null) continue;
                ids.Sort();
                int header = row * MembershipHeaderSize;
                membershipWords[header] = (uint)cursor;
                membershipWords[header + 1] = (uint)ids.Count;
                ids.CopyTo(membershipWords, cursor);
                cursor += ids.Count;
            }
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
