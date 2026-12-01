using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using lilToon.URP.Extensions.CharacterShadow;
using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.GeometryData;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.RTShadow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BreakUrpRegionMaskMigration
{
    private const string MaskScript = "3e7b9c2a5d8f4a61b0c4e7d9f2a58c77";
    private const string Generated = "$region/";
    private const string All = Generated + "all";
    private const string SubjectSelection = "主体范围";
    private static readonly string[] Roles = { "主体轮廓", "脸色与投影接收", "前发投射与扩散接收", "眼睛颜色来源", "眼透范围", "配件范围", "增强轮廓来源", "兼容选区" };

    public static void SnapshotScene()
    {
        string scenePath = Environment.GetEnvironmentVariable("HO_REGION_MIGRATION_SCENE");
        string output = Environment.GetEnvironmentVariable("HO_REGION_MIGRATION_REPORT");
        if (!Application.isBatchMode || string.IsNullOrEmpty(scenePath) || string.IsNullOrEmpty(output))
            throw new InvalidOperationException("Set the scene and report path in the isolated batch project.");

        var roots = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single).GetRootGameObjects();
        HoObjectBufferGroup.RefreshLoadedScenes();
        var report = new List<string>();
        var groups = Components<HoObjectBufferGroup>(roots).Where(group => group.isActiveAndEnabled).ToArray();
        if (groups.Length == 0)
            throw new InvalidOperationException($"No active Region Mask in {scenePath}.");

        foreach (var group in groups)
        {
            var members = new List<Renderer>();
            group.GetAssignedRenderers(members);
            var ids = members.ToDictionary(renderer => renderer, renderer => HoGeometryRendererBinding.GetManagedValue(renderer) & 0xffffu);
            if (ids.Count == 0 || ids.Values.Contains(0u)) throw new InvalidOperationException($"Missing surface identities in {group.name}.");
            var record = new HashSet<string>();
            foreach (var renderer in members)
                record.Add($"Surface\t{PathOf(group.transform)}\t{PathOf(renderer.transform)}");
            foreach (var entry in group.selections.Where(entry => entry != null))
            {
                string name = string.IsNullOrEmpty(entry.localId) ? entry.name : entry.sharedName;
                if (string.IsNullOrEmpty(name) || name == SubjectSelection) continue;
                var selected = HoObjectBufferRegistry.GetSelectionId(name);
                foreach (var renderer in members.Where(renderer => HoObjectBufferRegistry.IsSelectionMember(ids[renderer], selected)))
                    record.Add($"Selection\t{name}\t{PathOf(renderer.transform)}");
            }
            var specialization = group.GetComponent<HoCharacterSpecializationRegions>();
            for (int role = 0; role < Roles.Length; role++)
            {
                IEnumerable<Renderer> selected;
                if (specialization != null)
                {
                    var roleMembers = new List<Renderer>();
                    group.GetSelectionRenderers(new[] { IdForRole(role) }, roleMembers);
                    selected = roleMembers;
                }
                else
                {
                    selected = members.Where(renderer => HoObjectBufferRegistry.TryGetPartRowData(HoObjectBufferRegistry.GetPartRow(ids[renderer]), out var row)
                        && (row.tags & (1u << role)) != 0);
                }
                foreach (var renderer in selected)
                    record.Add($"Specialization\t{role}\t{PathOf(renderer.transform)}");
            }
            report.AddRange(record);
            if (group.stableSurfaceIdentities)
            {
                group.selections.Reverse();
                group.Apply();
                bool hasChangedIdentity = ids.Any(entry => (HoGeometryRendererBinding.GetManagedValue(entry.Key) & 0xffffu) != entry.Value);
                group.selections.Reverse();
                group.Apply();
                if (hasChangedIdentity) throw new InvalidOperationException($"Reordering selections changed a surface identity in {group.name}.");
            }
        }
        foreach (var receiver in Components<HoCharacterShadow>(roots).Where(receiver => receiver.isActiveAndEnabled))
        {
            var members = new List<Renderer>();
            receiver.GetReceiverRenderers(members);
            foreach (var renderer in members)
                report.Add($"ShadowReceiver\t{PathOf(receiver.transform)}\t{PathOf(renderer.transform)}");
        }

        File.WriteAllLines(output + ".scene.tsv", report.OrderBy(line => line, StringComparer.Ordinal));
        Debug.Log($"REGION_MASK_SCENE_SNAPSHOT scene={scenePath} masks={groups.Length} records={report.Count}");
    }

    private static string PathOf(Transform transform) =>
        transform.parent == null ? transform.name : PathOf(transform.parent) + "/" + transform.name;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in the isolated batch migration project.");
        string output = Environment.GetEnvironmentVariable("HO_REGION_MIGRATION_REPORT");
        string mode = Environment.GetEnvironmentVariable("HO_REGION_MIGRATION_MODE");
        bool finalize = mode == "finalize";
        bool apply = finalize || mode == "bind";
        if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Set HO_REGION_MIGRATION_REPORT.");
        var files = new List<string>();
        var log = new List<string>();
        var input = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) &&
            (p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))).ToArray();
        var declared = new HashSet<string>(input.Where(p => File.ReadAllText(p).Contains(MaskScript)), StringComparer.Ordinal);
        var candidates = new HashSet<string>(declared, StringComparer.Ordinal);
        foreach (var path in input)
            if (!declared.Contains(path) && AssetDatabase.GetDependencies(path).Any(declared.Contains))
                candidates.Add(path);

        var orderedPrefabs = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        void VisitPrefab(string path)
        {
            if (!visited.Add(path)) return;
            foreach (var dependency in AssetDatabase.GetDependencies(path, false))
                if (dependency.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && candidates.Contains(dependency))
                    VisitPrefab(dependency);
            orderedPrefabs.Add(path);
        }
        foreach (var path in candidates.Where(p => p.EndsWith(".prefab")).OrderBy(p => p, StringComparer.Ordinal)) VisitPrefab(path);
        try
        {
            foreach (string path in orderedPrefabs)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (Migrate(new[] { root }, path, apply, finalize, log) && apply)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                        if (!saved) throw new IOException("Failed to save " + path);
                        files.Add(path);
                    }
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            foreach (string path in candidates.Where(p => p.EndsWith(".unity")).OrderBy(p => p, StringComparer.Ordinal))
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (Migrate(scene.GetRootGameObjects(), path, apply, finalize, log) && apply)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save " + path);
                    files.Add(path);
                }
            }
        }
        finally
        {
            File.WriteAllLines(output + ".log", log);
            File.WriteAllLines(output + ".files", files.Distinct());
        }
        Debug.Log($"REGION_MASK_MIGRATION_PASS apply={apply} files={files.Count} records={log.Count}");
    }

    private static bool Migrate(GameObject[] roots, string path, bool apply, bool finalize, List<string> log)
    {
        var groups = Components<HoObjectBufferGroup>(roots);
        if (groups.Length == 0) return false;
        var shadows = Components<HoCharacterShadow>(roots);
        var rayReceivers = Components<HoRTShadowReceiver>(roots);
        var rims = Components<HoCharacterRimLight>(roots);
        bool modified = false;
        foreach (var group in groups)
        {
            if (finalize)
            {
                var scope = group.selections.FirstOrDefault(entry => entry != null && entry.localId == All);
                if (!group.stableSurfaceIdentities || scope == null)
                    throw new InvalidOperationException($"Bind named regions before removing legacy parts in {path} / {group.name}.");
                if (group.parts.Count != 0 || !group.useExplicitSurfaceScope || group.includeSurfaceChildren ||
                    !(group.surfaceScope ?? Array.Empty<Object>()).SequenceEqual(scope.renderers))
                {
                    group.useExplicitSurfaceScope = true;
                    group.includeSurfaceChildren = false;
                    group.surfaceScope = scope.renderers;
                    group.parts.Clear();
                    Record(group); modified = true;
                }
                log.Add($"{path}\t{group.name}\tfinal surfaces={scope.renderers.Length}\tselections={group.selections.Count}");
                continue;
            }
            var parts = new Dictionary<string, HoObjectBufferPartEntry>(StringComparer.Ordinal);
            foreach (var part in group.parts)
                if (part != null && !string.IsNullOrEmpty(part.name) && !parts.ContainsKey(part.name))
                    parts.Add(part.name, part);
            var assignments = new Dictionary<Renderer, HoObjectBufferPartEntry>();
            foreach (var part in parts.Values)
            foreach (var renderer in Expand(part.renderers, part.includeChildren))
                if (!assignments.ContainsKey(renderer) || group.assignmentMode == HoObjectBufferAssignmentMode.Override)
                    assignments[renderer] = part;
            var selectedSurfaces = parts.Count == 0
                ? group.selections.Where(entry => entry != null).SelectMany(entry => Expand(entry.renderers, entry.includeChildren)).Distinct().ToArray()
                : assignments.Keys.ToArray();
            int slotBudget = 1 + selectedSurfaces.Length;
            log.Add($"{path}\t{group.name}\tparts={parts.Count}\tsurfaces={assignments.Count}\tslots={slotBudget}\toldSelections={group.selections.Count}");
            if (slotBudget > 256) throw new InvalidOperationException($"Surface transport budget exceeded for {path} / {group.name}: {slotBudget}");
            if (!apply) continue;

            var authored = group.selections.Where(s => s != null && !(s.localId ?? "").StartsWith(Generated, StringComparison.Ordinal)).ToList();
            var desired = new List<HoObjectBufferSelectionEntry>();
            for (int i = 0; i < authored.Count; i++)
            {
                var entry = authored[i];
                if (!string.IsNullOrEmpty(entry.localId)) { desired.Add(entry); continue; }
                desired.Add(new HoObjectBufferSelectionEntry
                {
                    name = entry.name, localId = "$authored/" + i + "/" + entry.name, sharedName = entry.name,
                    tags = entry.tags, displayColor = entry.displayColor, includeChildren = entry.includeChildren,
                    renderers = entry.renderers
                });
            }
            Selection(desired, All, "表面范围", selectedSurfaces);
            foreach (var pair in parts)
                Selection(desired, IdForPart(pair.Key), pair.Key, assignments.Where(r => r.Value == pair.Value).Select(r => r.Key), pair.Value.displayColor);
            int coveredRoles = 0;
            for (int role = 0; role < Roles.Length; role++)
            {
                int bit = 1 << role;
                var members = assignments.Where(r => ((int)r.Value.tags & bit) != 0).Select(r => r.Key).ToArray();
                if (members.Length == 0) continue;
                coveredRoles |= bit;
                Selection(desired, IdForRole(role), Roles[role], members);
                if (role == 0) desired[desired.Count - 1].sharedName = SubjectSelection;
            }

            if (!group.stableSurfaceIdentities || !SameSelections(group.selections, desired))
            {
                group.stableSurfaceIdentities = true;
                group.selections = desired;
                Record(group);
                modified = true;
            }

            var regions = group.GetComponent<HoCharacterSpecializationRegions>();
            if (coveredRoles != 0 || regions != null)
            {
                if (regions == null) { regions = group.gameObject.AddComponent<HoCharacterSpecializationRegions>(); modified = true; }
                string Role(int bit) => (coveredRoles & (1 << bit)) != 0 ? IdForRole(bit) : string.Empty;
                if (regions.objectGroup != group || regions.subjectOutline != Role(0) || regions.face != Role(1) ||
                    regions.frontHair != Role(2) || regions.eyes != Role(3) || regions.eyeReveal != Role(4) ||
                    regions.accessory != Role(5) || regions.enhancedOutline != Role(6) || regions.reserved != Role(7))
                {
                    regions.objectGroup = group;
                    regions.subjectOutline = Role(0); regions.face = Role(1); regions.frontHair = Role(2);
                    regions.eyes = Role(3); regions.eyeReveal = Role(4); regions.accessory = Role(5);
                    regions.enhancedOutline = Role(6); regions.reserved = Role(7);
                    Record(regions);
                    modified = true;
                }
            }
            foreach (var receiver in shadows.Where(c => c.objectGroup == group))
            {
                var ids = Limit(receiver.receiveWholeGroup, receiver.receiverParts, parts);
                if (receiver.useNamedSelections && receiver.receiverSelectionIds.SequenceEqual(ids)) continue;
                receiver.useNamedSelections = true; receiver.receiverSelectionIds = ids;
                Record(receiver); modified = true;
            }
            foreach (var receiver in rayReceivers.Where(c => c.objectGroup == group))
            {
                var ids = Limit(receiver.receiveWholeGroup, receiver.receiverParts, parts);
                if (receiver.useNamedSelections && receiver.receiverSelectionIds.SequenceEqual(ids)) continue;
                receiver.useNamedSelections = true; receiver.receiverSelectionIds = ids;
                Record(receiver); modified = true;
            }
            foreach (var rim in rims.Where(c => c.OwnerGroup == group))
            {
                if (string.IsNullOrEmpty(rim.casterSelectionId)) { rim.casterSelectionId = All; Record(rim); modified = true; }
                var region = rim.receiverRegion;
                if (region.kind == HoCharacterRimRegionKind.WholeGroup) region.localId = All;
                else if (region.kind == HoCharacterRimRegionKind.Part) region.localId = IdForPart(region.name);
                else continue; // Explicit cross-mask selection references keep their existing scope.
                region.kind = HoCharacterRimRegionKind.LocalSelection;
                rim.receiverRegion = region;
                Record(rim); modified = true;
            }
        }
        return modified;
    }

    private static bool SameSelections(List<HoObjectBufferSelectionEntry> current, List<HoObjectBufferSelectionEntry> desired)
    {
        if (current.Count != desired.Count) return false;
        for (int i = 0; i < current.Count; i++)
        {
            var a = current[i]; var b = desired[i];
            if (ReferenceEquals(a, b)) continue;
            if (a == null || a.name != b.name || a.localId != b.localId || a.sharedName != b.sharedName || a.includeChildren != b.includeChildren
                || a.displayColor != b.displayColor || !(a.renderers ?? Array.Empty<Object>()).SequenceEqual(b.renderers ?? Array.Empty<Object>())) return false;
        }
        return true;
    }

    private static List<string> Limit(bool whole, List<string> parts, Dictionary<string, HoObjectBufferPartEntry> known) =>
        whole ? new List<string> { All } : parts.Where(known.ContainsKey).Select(IdForPart).Distinct().ToList();
    private static string IdForPart(string name) => Generated + "part/" + name;
    private static string IdForRole(int bit) => Generated + "role/" + bit;

    private static void Selection(List<HoObjectBufferSelectionEntry> list, string id, string name, IEnumerable<Renderer> members, Color? color = null)
    {
        list.Add(new HoObjectBufferSelectionEntry { localId = id, name = name, includeChildren = false,
            displayColor = color ?? new Color(.2f, .6f, 1), renderers = members.Distinct().Cast<Object>().ToArray() });
    }

    private static IEnumerable<Renderer> Expand(Object[] targets, bool children)
    {
        if (targets == null) yield break;
        foreach (var target in targets)
        {
            var root = target is Renderer renderer ? renderer.gameObject : target as GameObject;
            if (root == null) continue;
            if (target is Renderer explicitRenderer)
            {
                if (explicitRenderer is MeshRenderer || explicitRenderer is SkinnedMeshRenderer) yield return explicitRenderer;
            }
            else if (root.TryGetComponent<Renderer>(out var self) && (self is MeshRenderer || self is SkinnedMeshRenderer))
                yield return self;
            if (!children) continue;
            foreach (Transform child in root.transform)
                foreach (var item in child.GetComponentsInChildren<Renderer>(true))
                    if (item is MeshRenderer || item is SkinnedMeshRenderer) yield return item;
        }
    }

    private static T[] Components<T>(IEnumerable<GameObject> roots) where T : Component =>
        roots.SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    private static void Record(Object obj)
    {
        EditorUtility.SetDirty(obj);
        if (PrefabUtility.IsPartOfPrefabInstance(obj)) PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
    }
}
