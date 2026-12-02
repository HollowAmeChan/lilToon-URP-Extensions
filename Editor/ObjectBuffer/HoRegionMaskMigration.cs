#pragma warning disable CS0618 // Read legacy renderer entries as migration sources.

using System;
using System.Collections.Generic;
using System.Linq;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    public static class HoRegionMaskMigration
    {
        private const string UndoName = "迁移 Ho Region Mask";
        private const string Menu = "HoLil/迁移/Ho Region Mask/";
        private const string PreviewMenu = Menu + "预检所选资源";
        private const string ApplyMenu = Menu + "迁移所选资源";
        private const string MaskSettings = "maskSettings";

        public static string DryRun(params string[] assetPaths) => BuildPlan(assetPaths).Describe();

        public static string Apply(params string[] assetPaths)
        {
            MigrationPlan plan = BuildPlan(assetPaths);
            string report = plan.Describe();
            if (plan.Errors.Count > 0)
                throw new InvalidOperationException(report);

            if (plan.Changes.Count == 0)
                return report;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            try
            {
                foreach (var change in plan.Changes)
                    change.Apply();
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            Undo.CollapseUndoOperations(group);

            foreach (var change in plan.Changes)
            {
                EditorUtility.SetDirty(change.Asset);
                AssetDatabase.SaveAssetIfDirty(change.Asset);
                if (change.Asset is VolumeProfile profile)
                    VolumeManager.instance.OnVolumeProfileChanged(profile);
            }
            return report;
        }

        [MenuItem(PreviewMenu)]
        private static void PreviewSelection() => Debug.Log(DryRun(SelectedPaths()));

        [MenuItem(ApplyMenu)]
        private static void ApplySelection() => Debug.Log(Apply(SelectedPaths()));

        [MenuItem(PreviewMenu, true)]
        [MenuItem(ApplyMenu, true)]
        private static bool HasSelection() =>
            Selection.objects.Any(asset => asset is ScriptableRendererData || asset is VolumeProfile);

        private static string[] SelectedPaths() =>
            Selection.objects.Where(asset => asset is ScriptableRendererData || asset is VolumeProfile)
                .Select(AssetDatabase.GetAssetPath).ToArray();

        private static MigrationPlan BuildPlan(IEnumerable<string> assetPaths)
        {
            var plan = new MigrationPlan();
            foreach (string path in assetPaths.Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal))
            {
                switch (AssetDatabase.LoadMainAssetAtPath(path))
                {
                    case ScriptableRendererData renderer:
                        PlanRenderer(plan, path, renderer);
                        break;
                    case VolumeProfile profile:
                        PlanVolume(plan, path, profile);
                        break;
                    default:
                        plan.Errors.Add($"{path} 请选择 Renderer Data 或 Volume Profile。");
                        break;
                }
            }
            return plan;
        }

        private static void PlanRenderer(MigrationPlan plan, string path, ScriptableRendererData renderer)
        {
            var legacy = AssetDatabase.LoadAllAssetsAtPath(path).OfType<HoAttributeCompositeRendererFeature>()
                .Concat(renderer.rendererFeatures.OfType<HoAttributeCompositeRendererFeature>()).Distinct().ToArray();
            if (legacy.Length == 0)
                return;
            if (legacy.Length != 1 || !Owns(renderer, legacy[0]))
            {
                plan.Errors.Add($"{path} 旧 AC Feature 重复或保存在其它资源中。");
                return;
            }

            var old = legacy[0];
            int index = renderer.rendererFeatures.IndexOf(old);
            if (index < 0)
            {
                plan.Changes.Add((renderer, $"{path} 清除未加入列表的旧 AC Feature。", () => RemoveRenderer(renderer, old)));
                return;
            }

            var masks = renderer.rendererFeatures.OfType<HoObjectBufferRendererFeature>().ToArray();
            if (renderer.rendererFeatures.LastIndexOf(old) != index || masks.Length != 1 || !Owns(renderer, masks[0]))
            {
                plan.Errors.Add($"{path} 需要一个保存在本资源中的 Region Mask Feature，并且旧 AC 只能出现一次。");
                return;
            }

            var mask = masks[0];
            if (old.isActive && old.Settings.enabled && (!mask.isActive || !mask.Settings.enabled))
            {
                plan.Errors.Add($"{path} Region Mask Feature 已关闭，但旧 AC 仍启用，请先对齐启用状态。");
                return;
            }
            using var maskOwner = new SerializedObject(mask);
            if (maskOwner.FindProperty(MaskSettings) == null)
            {
                plan.Errors.Add($"{path} Region Mask Feature 缺少屏幕遮罩设置。");
                return;
            }

            using var serialized = new SerializedObject(renderer);
            var map = serialized.FindProperty("m_RendererFeatureMap");
            if (map == null || !map.isArray || map.arraySize != renderer.rendererFeatures.Count ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(old, out _, out long id) ||
                map.GetArrayElementAtIndex(index).longValue != id)
            {
                plan.Errors.Add($"{path} 旧 AC 的 Feature 列表与本地 ID 映射不一致。");
                return;
            }

            plan.Changes.Add((renderer, $"{path} 迁移旧 AC Feature 的设置并移除列表第 {index + 1} 项。",
                () => RemoveRenderer(renderer, old, mask, index)));
        }

        private static void RemoveRenderer(ScriptableRendererData renderer, HoAttributeCompositeRendererFeature old,
            HoObjectBufferRendererFeature mask = null, int index = -1)
        {
            if (mask != null)
            {
                using var target = new SerializedObject(mask);
                var settings = target.FindProperty(MaskSettings);
                settings.FindPropertyRelative("enabled").boolValue = old.isActive && old.Settings.enabled;
                settings.FindPropertyRelative("passEvent").intValue = (int)old.Settings.passEvent;
                settings.FindPropertyRelative("debugPassEvent").intValue = (int)old.Settings.debugPassEvent;
                target.ApplyModifiedProperties();

                using var owner = new SerializedObject(renderer);
                var features = owner.FindProperty("m_RendererFeatures");
                features.GetArrayElementAtIndex(index).objectReferenceValue = null;
                features.DeleteArrayElementAtIndex(index);
                owner.FindProperty("m_RendererFeatureMap").DeleteArrayElementAtIndex(index);
                owner.ApplyModifiedProperties();
            }

            Undo.DestroyObjectImmediate(old);
            old.Dispose();
            renderer.SetDirty();
        }

        private static void PlanVolume(MigrationPlan plan, string path, VolumeProfile profile)
        {
            var legacy = AssetDatabase.LoadAllAssetsAtPath(path).OfType<HoAttributeCompositeVolume>()
                .Concat(profile.components.OfType<HoAttributeCompositeVolume>()).Distinct().ToArray();
            if (legacy.Length == 0)
                return;
            if (legacy.Length != 1)
            {
                plan.Errors.Add($"{path} 找到 {legacy.Length} 个不同的旧 AC Volume。");
                return;
            }
            if (!OwnsVolumeComponent(profile, legacy[0]))
            {
                plan.Errors.Add($"{path} 旧 AC Volume 缺少该 Profile 对应的持久化 GUID 和本地 ID。");
                return;
            }

            var old = legacy[0];
            int index = profile.components.IndexOf(old);
            if (index < 0)
            {
                plan.Changes.Add((profile, $"{path} 清除未加入列表的旧 AC Volume。", () => RemoveVolume(profile, old)));
                return;
            }

            var masks = profile.components.OfType<HoObjectBufferVolume>().ToArray();
            if (profile.components.LastIndexOf(old) != index || masks.Length > 1)
            {
                plan.Errors.Add($"{path} Region Mask 或旧 AC Volume 在 Profile 列表中重复。");
                return;
            }
            var mask = masks.FirstOrDefault();
            if (mask != null && !OwnsVolumeComponent(profile, mask))
            {
                plan.Errors.Add($"{path} Region Mask Volume 缺少该 Profile 对应的持久化 GUID 和本地 ID。");
                return;
            }
            if (old.active && old.enable.overrideState && !old.enable.value)
            {
                plan.Errors.Add($"{path} 旧 AC 具有独立的关闭覆盖。合并后的启用参数同时影响身份和遮罩，请先确定整体启用状态。");
                return;
            }
            if (mask != null && old.active && mask.active && mask.enable.overrideState && !mask.enable.value)
            {
                plan.Errors.Add($"{path} Region Mask 已关闭，但旧 AC 仍启用，请先对齐启用状态。");
                return;
            }
            if (mask != null)
            {
                foreach (var (source, destination, name) in MaskParameters(old, mask))
                {
                    bool sourceOverrides = old.active && source.overrideState;
                    if ((!mask.active && sourceOverrides) ||
                        (destination.overrideState && (!sourceOverrides || !destination.Equals(source))))
                    {
                        plan.Errors.Add($"{path} Region Mask 的 {name} 与旧 AC 覆盖冲突。");
                        return;
                    }
                }
            }

            string destinationLabel = mask == null ? "创建 Region Mask Volume" : "合并到现有 Region Mask Volume";
            plan.Changes.Add((profile, $"{path} {destinationLabel}，迁移调试设置并移除旧 AC。",
                () => RemoveVolume(profile, old, mask, index)));
        }

        private static void RemoveVolume(VolumeProfile profile, HoAttributeCompositeVolume old,
            HoObjectBufferVolume mask = null, int index = -1)
        {
            Undo.RegisterCompleteObjectUndo(profile, UndoName);
            if (index >= 0)
            {
                if (mask == null)
                {
                    mask = profile.Add<HoObjectBufferVolume>();
                    mask.active = old.active;
                    profile.components.RemoveAt(profile.components.Count - 1);
                    profile.components[index] = mask;
                    Undo.RegisterCreatedObjectUndo(mask, UndoName);
                    AssetDatabase.AddObjectToAsset(mask, profile);
                }
                else
                    profile.components.RemoveAt(index);

                Undo.RegisterCompleteObjectUndo(mask, UndoName);
                foreach (var (source, destination, _) in MaskParameters(old, mask))
                {
                    destination.SetValue(source);
                    destination.overrideState = old.active && source.overrideState;
                }
                EditorUtility.SetDirty(mask);
            }
            Undo.DestroyObjectImmediate(old);
            profile.Reset();
        }

        private static (VolumeParameter Source, VolumeParameter Destination, string Name)[] MaskParameters(
            HoAttributeCompositeVolume old, HoObjectBufferVolume mask) => new (VolumeParameter, VolumeParameter, string)[]
        {
            (old.debugMode, mask.maskDebugMode, nameof(mask.maskDebugMode)),
            (old.debugCategory, mask.maskDebugCategory, nameof(mask.maskDebugCategory)),
            (old.debugTarget, mask.maskDebugTarget, nameof(mask.maskDebugTarget)),
            (old.debugSemanticName, mask.maskDebugSemanticName, nameof(mask.maskDebugSemanticName)),
            (old.debugSelectionName, mask.maskDebugSelectionName, nameof(mask.maskDebugSelectionName)),
            (old.debugGroupId, mask.maskDebugGroupId, nameof(mask.maskDebugGroupId)),
            (old.debugInSceneView, mask.maskDebugInSceneView, nameof(mask.maskDebugInSceneView)),
            (old.debugInGameView, mask.maskDebugInGameView, nameof(mask.maskDebugInGameView))
        };

        private static bool Owns(UnityEngine.Object asset, UnityEngine.Object component) =>
            AssetDatabase.IsSubAsset(component) && AssetDatabase.GetAssetPath(asset) == AssetDatabase.GetAssetPath(component);

        // Unity does not classify hidden Volume overrides as subassets even when they share the Profile file.
        private static bool OwnsVolumeComponent(VolumeProfile profile, VolumeComponent component) =>
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(profile, out string profileGuid, out long profileId) &&
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(component, out string componentGuid, out long componentId) &&
            componentId != 0 && componentId != profileId && profileGuid == componentGuid;

        private sealed class MigrationPlan
        {
            internal readonly List<string> Errors = new List<string>();
            internal readonly List<(UnityEngine.Object Asset, string Description, Action Apply)> Changes = new();

            internal string Describe() => string.Join("\n", new[] { $"Ho Region Mask 迁移 · {Changes.Count} 个变更，{Errors.Count} 个问题" }
                .Concat(Changes.Select(change => change.Description)).Concat(Errors));
        }
    }
}
