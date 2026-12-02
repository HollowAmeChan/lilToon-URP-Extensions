#pragma warning disable CS0618 // Read the standalone Surface Buffer as an asset migration source.

using System;
using System.Linq;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Editor.GeometryBuffer
{
    public static class HoGeometryBufferMigration
    {
        private const string Name = "Ho Geometry Buffer 迁移";
        private const string Menu = "HoLil/迁移/Ho Geometry Buffer/";
        private const string PreviewMenu = Menu + "预检所选 Renderer Data";
        private const string ApplyMenu = Menu + "迁移所选 Renderer Data";

        public static string DryRun(string assetPath) => BuildPlan(assetPath).Report;

        public static string Apply(string assetPath)
        {
            MigrationPlan plan = BuildPlan(assetPath);
            if (plan.Blocked)
                throw new InvalidOperationException(plan.Report);
            if (plan.Legacy == null)
                return plan.Report;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Name);
            try
            {
                Undo.RegisterCompleteObjectUndo(plan.Geometry, Name);
                plan.Geometry.SurfaceSettings.CopyFrom(plan.SurfaceSettings);
                if (plan.Geometry.name is "HoGeometryBufferRendererFeature" or "Ho-GeometryBuffer")
                    plan.Geometry.name = "Ho Geometry Buffer";
                EditorUtility.SetDirty(plan.Geometry);

                using var serialized = new SerializedObject(plan.Renderer);
                var features = serialized.FindProperty("m_RendererFeatures");
                var map = serialized.FindProperty("m_RendererFeatureMap");
                features.MoveArrayElement(plan.GeometryIndex, plan.LegacyIndex);
                map.MoveArrayElement(plan.GeometryIndex, plan.LegacyIndex);

                int removeIndex = plan.LegacyIndex - 1;
                features.GetArrayElementAtIndex(removeIndex).objectReferenceValue = null;
                features.DeleteArrayElementAtIndex(removeIndex);
                map.DeleteArrayElementAtIndex(removeIndex);
                serialized.ApplyModifiedProperties();

                Undo.DestroyObjectImmediate(plan.Legacy);
                plan.Legacy.Dispose();
                plan.Renderer.SetDirty();
                EditorUtility.SetDirty(plan.Renderer);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            Undo.CollapseUndoOperations(group);
            AssetDatabase.SaveAssetIfDirty(plan.Renderer);
            return plan.Report;
        }

        [MenuItem(PreviewMenu)]
        private static void PreviewSelection() => Debug.Log(DryRun(AssetDatabase.GetAssetPath(Selection.activeObject)));

        [MenuItem(ApplyMenu)]
        private static void ApplySelection() => Debug.Log(Apply(AssetDatabase.GetAssetPath(Selection.activeObject)));

        [MenuItem(PreviewMenu, true)]
        [MenuItem(ApplyMenu, true)]
        private static bool HasSelection() =>
            Selection.objects.Length == 1 && Selection.activeObject is ScriptableRendererData;

        private static MigrationPlan BuildPlan(string path)
        {
            MigrationPlan Reject(string reason) => new MigrationPlan
            {
                Blocked = true,
                Report = $"{Name} · 0 个变更，1 个问题\n{path} {reason}"
            };

            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) is not ScriptableRendererData renderer)
                return Reject("请选择一个 Renderer Data。");

            var features = renderer.rendererFeatures;
            var legacyEntries = AssetDatabase.LoadAllAssetsAtPath(path).OfType<HoSurfaceBufferRendererFeature>()
                .Concat(features.OfType<HoSurfaceBufferRendererFeature>()).Distinct().ToArray();
            if (legacyEntries.Length == 0)
                return new MigrationPlan { Report = $"{Name} · 0 个变更，0 个问题" };
            if (legacyEntries.Length != 1)
                return Reject("找到了多个旧 Surface Buffer 条目。");

            var legacy = legacyEntries[0];
            int legacyIndex = features.IndexOf(legacy);
            if (legacyIndex < 0 || features.LastIndexOf(legacy) != legacyIndex)
                return Reject("旧 Surface Buffer 必须在 Renderer Features 列表中出现一次。");

            var geometryEntries = features.OfType<HoGeometryBufferRendererFeature>().ToArray();
            var regionEntries = features.OfType<HoObjectBufferRendererFeature>().ToArray();
            if (geometryEntries.Length != 1 || regionEntries.Length != 1)
                return Reject("需要各有一个 Geometry Buffer 和 Region Mask。");

            var geometry = geometryEntries[0];
            var region = regionEntries[0];
            int geometryIndex = features.IndexOf(geometry);
            int regionIndex = features.IndexOf(region);
            if (regionIndex != geometryIndex + 1 || legacyIndex != regionIndex + 1)
                return Reject("需要三个连续条目，原顺序为 Geometry Buffer → Region Mask → Surface Buffer。");

            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer, out string ownerGuid, out long ownerId) ||
                !TryGetOwnedId(geometry, ownerGuid, ownerId, out long geometryId) ||
                !TryGetOwnedId(region, ownerGuid, ownerId, out long regionId) ||
                !TryGetOwnedId(legacy, ownerGuid, ownerId, out long legacyId))
                return Reject("三个 Feature 必须是同一 Renderer Data 中的持久化条目。");

            using var serialized = new SerializedObject(renderer);
            var map = serialized.FindProperty("m_RendererFeatureMap");
            if (map == null || !map.isArray || map.arraySize != features.Count ||
                map.GetArrayElementAtIndex(geometryIndex).longValue != geometryId ||
                map.GetArrayElementAtIndex(regionIndex).longValue != regionId ||
                map.GetArrayElementAtIndex(legacyIndex).longValue != legacyId)
                return Reject("Renderer Features 列表与本地 ID 映射不一致。");

            var source = legacy.Settings;
            if (source == null || geometry.Settings == null || geometry.SurfaceSettings == null || region.Settings == null)
                return Reject("缺少可迁移的设置。");
            if ((int)source.passEvent < (int)geometry.Settings.passEvent ||
                (source.enableSemanticLanes && (int)source.passEvent < (int)region.Settings.passEvent))
                return Reject("表面绘制时机早于几何或所需的身份输入。");

            var settings = new HoSurfaceBufferSettings();
            settings.CopyFrom(source);
            settings.enabled &= legacy.isActive;
            if (settings.enabled && !geometry.isActive)
                return Reject("Geometry Buffer 条目已停用，无法保留当前启用的 Surface Buffer。");

            string destination = JsonUtility.ToJson(geometry.SurfaceSettings);
            if (destination != JsonUtility.ToJson(settings) &&
                destination != JsonUtility.ToJson(new HoSurfaceBufferSettings { enabled = false }))
                return Reject("Geometry Buffer 已含不同的表面设置，请先处理两份配置。");

            return new MigrationPlan
            {
                Renderer = renderer,
                Legacy = legacy,
                Geometry = geometry,
                GeometryIndex = geometryIndex,
                LegacyIndex = legacyIndex,
                SurfaceSettings = settings,
                Report = $"{Name} · 1 个变更，0 个问题\n{path} 保留 Geometry Buffer #{geometryId}，将它放到 Region Mask 之后并移除旧 Surface Buffer #{legacyId}。"
            };
        }

        private static bool TryGetOwnedId(ScriptableRendererFeature feature, string ownerGuid, long ownerId, out long featureId) =>
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string guid, out featureId) &&
            guid == ownerGuid && featureId != 0 && featureId != ownerId;

        private sealed class MigrationPlan
        {
            internal bool Blocked;
            internal string Report;
            internal ScriptableRendererData Renderer;
            internal HoSurfaceBufferRendererFeature Legacy;
            internal HoGeometryBufferRendererFeature Geometry;
            internal HoSurfaceBufferSettings SurfaceSettings;
            internal int GeometryIndex;
            internal int LegacyIndex;
        }
    }
}
