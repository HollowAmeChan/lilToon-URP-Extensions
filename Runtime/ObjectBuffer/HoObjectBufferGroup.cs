using System;
using System.Collections.Generic;
using UnityEngine;
using lilToon.URP.Extensions.GeometryData;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    /// <summary>Registers surfaces once and defines independently overlapping named regions.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Ho Region Mask")]
    public sealed class HoObjectBufferGroup : MonoBehaviour
    {
        private static readonly List<HoObjectBufferGroup> ActiveGroups = new();
        private static readonly Dictionary<Renderer, HoObjectBufferGroup> Owners = new();
        private static readonly List<HoObjectBufferConflict> Conflicts = new();
        private readonly List<Renderer> owned = new();
        private readonly Dictionary<Renderer, uint> written = new();

        [HideInInspector] public int groupId;
        public List<HoObjectBufferSelectionEntry> selections = new();
        public Object[] surfaceScope;
        public bool useExplicitSurfaceScope;
        public bool includeSurfaceChildren = true;
        public Color surfaceDebugColor = new(.75f, .75f, .75f, 1f);

        public static IReadOnlyList<HoObjectBufferGroup> GetActiveGroups() => ActiveGroups;
        public static IReadOnlyList<HoObjectBufferConflict> GetConflicts() => Conflicts;
        internal IReadOnlyList<Renderer> OwnedSurfaces => owned;

        private void OnEnable()
        {
            if (!ActiveGroups.Contains(this)) ActiveGroups.Add(this);
            HoObjectBufferRegistry.Register(this);
        }

        private void OnDisable()
        {
            ClearIdentity();
            ActiveGroups.Remove(this);
            HoObjectBufferRegistry.Unregister(this);
        }

        private void OnValidate()
        {
            groupId = Mathf.Clamp(groupId, 0, HoObjectBufferPaletteLimits.MaxGroups - 1);
            HoObjectBufferRegistry.MarkDirty();
        }

        public void Apply() => RefreshLoadedScenes();

        public static void RefreshLoadedScenes()
        {
            HoObjectBufferRegistry.MarkDirty();
            HoObjectBufferRegistry.EnsureBuilt();
        }

        public void GetAssignedRenderers(List<Renderer> destination)
        {
            HoObjectBufferRegistry.EnsureBuilt();
            destination.Clear();
            destination.AddRange(written.Keys);
        }

        public void GetSelectionRenderers(IReadOnlyList<string> localIds, List<Renderer> destination) =>
            AttributeComposite.HoACSurfaceCatalog.CollectRenderers(this, localIds, destination);

        internal void ApplyIdentity(int count)
        {
            for (int slot = 0; slot < count; slot++)
            {
                var renderer = owned[slot];
                uint identity = HoObjectBufferRegistry.MakePartId(groupId, slot);
                if (HoGeometryRendererBinding.SetObjectIdentity(renderer, identity))
                    written.Add(renderer, identity);
            }
        }

        internal void ClearIdentity()
        {
            foreach (var entry in written)
                if (entry.Key != null && (HoGeometryRendererBinding.GetManagedValue(entry.Key) & 0xffffu) == entry.Value)
                    HoGeometryRendererBinding.SetObjectIdentity(entry.Key, 0);
            written.Clear();
        }

        internal static void ResolveSurfaceOwners()
        {
            Owners.Clear();
            Conflicts.Clear();
            foreach (var group in ActiveGroups)
            {
                if (group == null) continue;
                group.owned.Clear();
                if (!HoObjectBufferRegistry.IsGroupValid(group)) continue;

                var targets = group.useExplicitSurfaceScope ? group.surfaceScope : new Object[] { group.gameObject };
                CollectRenderers(targets, group.includeSurfaceChildren, renderer =>
                {
                    if (!Owners.TryGetValue(renderer, out var previous))
                    {
                        Owners.Add(renderer, group);
                        return;
                    }
                    if (previous == group) return;

                    int currentDistance = DistanceTo(group.transform, renderer.transform);
                    int formerDistance = DistanceTo(previous.transform, renderer.transform);
                    if (currentDistance < formerDistance || (currentDistance == formerDistance && group.groupId < previous.groupId))
                    {
                        Owners[renderer] = group;
                        Conflicts.Add(new HoObjectBufferConflict(renderer, group, previous));
                    }
                    else Conflicts.Add(new HoObjectBufferConflict(renderer, previous, group));
                });
            }
            foreach (var entry in Owners) entry.Value.owned.Add(entry.Key);
            foreach (var group in ActiveGroups)
                if (group != null) group.owned.Sort((a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));
        }

        private static int DistanceTo(Transform root, Transform current)
        {
            for (int distance = 0; current != null; distance++, current = current.parent)
                if (current == root) return distance;
            return int.MaxValue;
        }

        internal static void CollectRenderers(Object[] targets, bool includeChildren, Action<Renderer> visit)
        {
            if (targets == null) return;
            foreach (var target in targets)
            {
                if (target == null) continue;
                if (target is Renderer renderer)
                {
                    if (IsMesh(renderer)) visit(renderer);
                    if (includeChildren) VisitChildren(renderer.transform, visit);
                }
                else if (target is GameObject gameObject)
                {
                    VisitNode(gameObject.transform, visit);
                    if (includeChildren) VisitChildren(gameObject.transform, visit);
                }
            }
        }

        private static void VisitChildren(Transform root, Action<Renderer> visit)
        {
            foreach (Transform child in root)
            {
                VisitNode(child, visit);
                VisitChildren(child, visit);
            }
        }

        private static void VisitNode(Transform node, Action<Renderer> visit)
        {
            if (node.TryGetComponent<Renderer>(out var renderer) && IsMesh(renderer)) visit(renderer);
        }

        private static bool IsMesh(Renderer renderer) => renderer is MeshRenderer or SkinnedMeshRenderer;
    }
}
