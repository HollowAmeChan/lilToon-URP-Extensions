using System;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace lilToon.URP.Extensions.Editor.PlanarReflection
{
    internal static class HoPlanarReflectionMigration
    {
        private const string UndoLabel = "迁移平面反射表面";
        private const float BoundsPadding = 0.001f;
        private static readonly int LegacyToggle = Shader.PropertyToID("_UsePlanarReflection");

        internal sealed class Assessment
        {
            internal string Message = "请选择要迁移的旧平面反射表面。";
            internal bool CanApply;
            internal bool AlreadyMigrated;
            internal HoPlanarReflectionSurface Source;
            internal HoPlanarReflectionProbe Destination;
            internal MeshRenderer Renderer;
            internal Material Material;
            internal int Slot;
            internal int Submesh;
            internal Pose OldPlane;
            internal Vector3 RequiredExtents;
            internal bool Grow;
            internal bool LegacyAutoToggle;
            internal bool ReflectSceneView;
            internal int FrameInterval;
            internal bool HideReceiver;
            internal HoPlanarReflectionCaptureSettings Capture;

            internal Assessment Block(string message)
            {
                Message = message;
                return this;
            }
        }

        internal static Assessment Analyze(HoPlanarReflectionSurface source, HoPlanarReflectionProbe destination,
            bool allowGrowth)
        {
            var result = new Assessment { Source = source, Destination = destination };
            if (source == null)
                return result;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return result.Block("请退出播放模式后迁移平面反射。");

            Scene scene = source.gameObject.scene;
            if (EditorUtility.IsPersistent(source) || !scene.IsValid() || !scene.isLoaded ||
                EditorSceneManager.IsPreviewScene(scene))
                return result.Block("请选择普通已加载场景中的实例。");

            using var legacy = new SerializedObject(source);
            var renderer = legacy.FindProperty("targetRenderer").objectReferenceValue as Renderer;
            if (renderer == null)
                renderer = source.GetComponent<Renderer>();
            if (!(renderer is MeshRenderer meshRenderer) || meshRenderer.gameObject.scene != scene ||
                meshRenderer.isPartOfStaticBatch || !meshRenderer.TryGetComponent(out MeshFilter filter))
                return result.Block("目标必须是同一场景中未合批且带 MeshFilter 的 MeshRenderer。");
            if (GameObjectUtility.AreStaticEditorFlagsSet(meshRenderer.gameObject, StaticEditorFlags.BatchingStatic))
                return result.Block("目标启用了 Batching Static。请关闭该项后再迁移，以保留 Player 中的反射接收。");

            Mesh mesh = filter.sharedMesh;
            if (mesh == null || mesh.subMeshCount == 0)
                return result.Block("目标没有可接收反射的网格。");

            result.Renderer = meshRenderer;
            result.LegacyAutoToggle = legacy.FindProperty("overrideMaterialToggle").boolValue;
            var materials = meshRenderer.sharedMaterials;

            int slot = -1;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (!HoPlanarReflectionReceiver.IsEnvironmentSurface(material))
                    continue;
                if (slot >= 0)
                    return result.Block("目标上有多个 Environment 材质槽，无法自动确定唯一接收面。");
                slot = i;
            }

            if (slot < 0)
                return result.Block("目标没有 Environment 材质槽。");

            result.Material = materials[slot];
            result.Slot = slot;
            result.Submesh = Mathf.Min(slot, mesh.subMeshCount - 1);

            if (mesh.GetTopology(result.Submesh) != MeshTopology.Triangles)
                return result.Block("所选子网格的拓扑不是三角形。");

            for (int i = 0; i < materials.Length; i++)
            {
                Material sibling = materials[i];
                if (i == slot || sibling == null)
                    continue;
                if (Mathf.Min(i, mesh.subMeshCount - 1) == result.Submesh)
                    return result.Block("所选子网格由多个材质槽绘制，无法归属单一接收面。");
                if (sibling.HasProperty(LegacyToggle) && (result.LegacyAutoToggle || sibling.GetFloat(LegacyToggle) > 0.5f))
                    return result.Block($"材质槽 {i} 也可能接收旧平面反射，需单独确认后迁移。");
            }

            string rejection = ValidateMaterial(result.Material);
            if (rejection != null)
                return result.Block(rejection);

            ReadLegacySettings(result, legacy);
            if (destination != null && (destination.gameObject.scene != scene || !destination.isActiveAndEnabled))
                return result.Block("现有探针必须是同一场景中启用的实例。");

            var owners = UnityEngine.Object.FindObjectsByType<HoPlanarReflectionProbe>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            HoPlanarReflectionProbe currentOwner = null;
            foreach (HoPlanarReflectionProbe probe in owners)
            {
                if (probe.gameObject.scene != scene)
                    continue;
                foreach (HoPlanarReflectionReceiver receiver in probe.Receivers)
                {
                    if (receiver == null || receiver.Renderer != renderer || receiver.SubmeshIndex != result.Submesh)
                        continue;
                    if (currentOwner != null)
                        return result.Block("该子网格已有多条探针绑定，请先处理重复绑定。");
                    currentOwner = probe;
                }
            }

            if (currentOwner != null)
            {
                if (!source.enabled && (destination == null || destination == currentOwner) &&
                    !IsLegacyReceiveEnabled(result.Material) && currentOwner.isActiveAndEnabled)
                {
                    result.Destination = currentOwner;
                    result.AlreadyMigrated = true;
                    return result.Block("旧表面已停用，接收面已绑定。");
                }
                return result.Block($"该子网格已由「{currentOwner.name}」绑定，请先核对现有绑定。");
            }

            if (!source.isActiveAndEnabled || !meshRenderer.enabled || !meshRenderer.gameObject.activeInHierarchy ||
                meshRenderer.forceRenderingOff)
                return result.Block("旧表面和目标 MeshRenderer 均需处于启用状态。");

            var oldSurfaces = UnityEngine.Object.FindObjectsByType<HoPlanarReflectionSurface>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (HoPlanarReflectionSurface other in oldSurfaces)
            {
                if (other == source || !other.enabled || other.gameObject.scene != scene)
                    continue;
                using var serialized = new SerializedObject(other);
                var target = serialized.FindProperty("targetRenderer").objectReferenceValue as Renderer;
                if ((target != null ? target : other.GetComponent<Renderer>()) == renderer)
                    return result.Block($"「{other.name}」也会给该 Renderer 发布旧反射源。");
            }

            Pose receivingPlane = destination == null
                ? result.OldPlane : new Pose(destination.transform.position, destination.transform.rotation);
            result.RequiredExtents = GetRequiredExtents(meshRenderer.bounds, receivingPlane);
            if (destination != null)
            {
                result.Grow = NeedsGrowth(destination.InfluenceExtents, result.RequiredExtents);
            }

            if (IsLegacyReceiveEnabled(result.Material))
                return result.Block("来源材质仍开启旧平面反射。请使用已关闭旧接收的材质。共享材质可先复制，再只替换这一槽。");

            var properties = new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(properties, slot);
            if (properties.GetFloat(LegacyToggle) > 0.5f)
                return result.Block("该材质槽仍由逐材质槽 PropertyBlock 开启旧平面反射。");
            if (!result.LegacyAutoToggle)
            {
                meshRenderer.GetPropertyBlock(properties);
                if (properties.GetFloat(LegacyToggle) > 0.5f)
                    return result.Block("该 Renderer 仍由外部 PropertyBlock 开启旧平面反射。");
            }

            if (result.Grow && !allowGrowth)
                return result.Block("接收面超出现有探针的影响范围。可明确允许扩展范围，或选择新建探针。");

            result.CanApply = true;
            result.Message = destination == null
                ? "可迁移。将以旧镜面和捕获设置新建探针。"
                : "可迁移。接收面将使用所选探针的镜面和捕获设置。";
            return result;
        }

        private static bool IsLegacyReceiveEnabled(Material material)
            => material.HasProperty(LegacyToggle) && material.GetFloat(LegacyToggle) > 0.5f;

        private static string ValidateMaterial(Material material)
        {
            string renderType = material.GetTag("RenderType", false);
            if (material.GetFloat("_Surface") >= 0.5f || renderType == "Transparent" ||
                material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || material.renderQueue > (int)RenderQueue.GeometryLast)
                return "透明材质仍需保留原有平面反射路径。";

            if (material.GetFloat("_AlphaClip") >= 0.5f || renderType == "TransparentCutout" ||
                material.IsKeywordEnabled("_ALPHATEST_ON") || material.GetFloat("_AlphaToMask") >= 0.5f)
                return "裁切或 Alpha To Coverage 材质需要单独验证接收覆盖。";

            if (material.GetFloat("_ZWrite") <= 0.5f || material.GetFloat("_SrcBlend") != (int)BlendMode.One ||
                material.GetFloat("_DstBlend") != (int)BlendMode.Zero)
                return "来源材质的深度写入或混合状态不符合不透明接收条件。";

            if (material.GetFloat("_UseEnvironmentLighting") < 0.5f || material.GetFloat("_EnvironmentReflections") <= 0.5f ||
                material.GetFloat("_EnvironmentReflectionStrength") <= 0f)
                return "来源材质的环境反射权重为零。";
            if (material.HasProperty("_PlanarReflectionStrength") &&
                (material.GetFloat("_PlanarReflectionStrength") <= 0f || material.GetVector("_PlanarReflectionTint").w <= 0f))
                return "来源材质的旧平面反射权重为零。";

            return null;
        }

        private static void ReadLegacySettings(Assessment result, SerializedObject legacy)
        {
            Transform anchor = legacy.FindProperty("planeTransform").objectReferenceValue as Transform;
            Transform normalSource = anchor != null ? anchor : result.Renderer.transform;
            Vector3 origin = anchor != null ? anchor.position
                : legacy.FindProperty("useTargetRendererBoundsCenter").boolValue ? result.Renderer.bounds.center
                : result.Source.transform.position;
            result.OldPlane = new Pose(origin, normalSource.rotation);
            result.ReflectSceneView = legacy.FindProperty("reflectSceneView").boolValue;
            result.FrameInterval = legacy.FindProperty("frameInterval").intValue;
            result.HideReceiver = legacy.FindProperty("hideSurfaceInReflection").boolValue;
            result.Capture = new HoPlanarReflectionCaptureSettings
            {
                layerMask = legacy.FindProperty("reflectionMask").intValue,
                resolution = legacy.FindProperty("resolution").intValue,
                clipPlaneOffset = legacy.FindProperty("clipPlaneOffset").floatValue,
                useObliqueClipPlane = legacy.FindProperty("useObliqueClipPlane").boolValue,
                minClipPlaneDistance = legacy.FindProperty("minClipPlaneDistance").floatValue,
                reflectionNearClipPlane = legacy.FindProperty("reflectionNearClipPlane").floatValue,
                copyCameraClearFlags = legacy.FindProperty("copyCameraClearFlags").boolValue,
                fallbackClearFlags = (CameraClearFlags)legacy.FindProperty("fallbackClearFlags").intValue,
                fallbackBackgroundColor = legacy.FindProperty("fallbackBackgroundColor").colorValue
            };
        }

        private static Vector3 GetRequiredExtents(Bounds worldBounds, Pose plane)
        {
            Vector3 centerOffset = worldBounds.center - plane.position;
            Vector3 local = new Vector3(
                GetRequiredExtent(plane.right, centerOffset, worldBounds.extents),
                GetRequiredExtent(plane.up, centerOffset, worldBounds.extents),
                GetRequiredExtent(plane.forward, centerOffset, worldBounds.extents));
            // Keep the bounds in the fully weighted part of the signed-thickness fade.
            local.y /= 0.8f;
            return local + Vector3.one * BoundsPadding;
        }

        private static float GetRequiredExtent(Vector3 axis, Vector3 centerOffset, Vector3 extents)
            => Mathf.Abs(Vector3.Dot(axis, centerOffset)) + Vector3.Dot(
                new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)), extents);

        private static bool NeedsGrowth(Vector3 current, Vector3 required)
            => current.x < required.x || current.y < required.y || current.z < required.z;

        internal static bool Apply(HoPlanarReflectionSurface source, HoPlanarReflectionProbe destination, bool allowGrowth,
            out HoPlanarReflectionProbe migratedProbe, out string message)
        {
            Assessment plan = Analyze(source, destination, allowGrowth);
            migratedProbe = plan.AlreadyMigrated ? plan.Destination : null;
            message = plan.Message;
            if (!plan.CanApply)
                return plan.AlreadyMigrated;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoLabel);
            try
            {
                HoPlanarReflectionProbe probe = plan.Destination != null ? plan.Destination : CreateProbe(plan);
                Undo.RegisterCompleteObjectUndo(probe, UndoLabel);
                using (var serialized = new SerializedObject(probe))
                {
                    if (plan.Destination == null || plan.Grow)
                    {
                        serialized.FindProperty("influenceExtents").vector3Value = plan.Destination == null
                            ? plan.RequiredExtents : Vector3.Max(probe.InfluenceExtents, plan.RequiredExtents);
                    }
                    if (plan.Destination == null)
                        CopyCaptureSettings(serialized, plan);

                    SerializedProperty receivers = serialized.FindProperty("receivers");
                    int index = receivers.arraySize;
                    receivers.arraySize++;
                    SerializedProperty receiver = receivers.GetArrayElementAtIndex(index);
                    receiver.FindPropertyRelative("targetRenderer").objectReferenceValue = plan.Renderer;
                    receiver.FindPropertyRelative("sourceMaterialIndex").intValue = plan.Slot;
                    receiver.FindPropertyRelative("submeshIndex").intValue = plan.Submesh;
                    receiver.FindPropertyRelative("includeInCapture").boolValue = plan.Destination != null;
                    receiver.FindPropertyRelative("projectOnProbePlane").boolValue = true;
                    receiver.FindPropertyRelative("synchronizedMaterial").objectReferenceValue = null;
                    receiver.FindPropertyRelative("importedReflectionParameters").boolValue = false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();

                    if (!probe.Receivers[index].Synchronize() || !probe.Receivers[index].HasBinding(out _))
                        throw new InvalidOperationException("新接收绑定未能通过材质与网格检查。");
                }

                Undo.RegisterCompleteObjectUndo(source, UndoLabel);
                source.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(probe);
                PrefabUtility.RecordPrefabInstancePropertyModifications(source);
                EditorSceneManager.MarkSceneDirty(source.gameObject.scene);
                Undo.CollapseUndoOperations(group);
                migratedProbe = probe;
                message = $"转换完成。旧表面已停用，接收面已绑定到「{probe.name}」。";
                return true;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                Debug.LogException(exception);
                message = $"迁移未完成，已回退本次场景更改。{exception.Message}";
                return false;
            }
            finally
            {
                Undo.IncrementCurrentGroup();
            }
        }

        private static HoPlanarReflectionProbe CreateProbe(Assessment plan)
        {
            var created = new GameObject("PLR Probe - " + plan.Source.gameObject.name);
            SceneManager.MoveGameObjectToScene(created, plan.Source.gameObject.scene);
            created.transform.SetPositionAndRotation(plan.OldPlane.position, plan.OldPlane.rotation);
            Undo.RegisterCreatedObjectUndo(created, UndoLabel);
            return Undo.AddComponent<HoPlanarReflectionProbe>(created);
        }

        private static void CopyCaptureSettings(SerializedObject serialized, Assessment plan)
        {
            serialized.FindProperty("maxViewDistance").floatValue = 0f;
            serialized.FindProperty("reflectSceneView").boolValue = plan.ReflectSceneView;
            serialized.FindProperty("frameInterval").intValue = plan.FrameInterval;
            serialized.FindProperty("hideReceiversInCapture").boolValue = plan.HideReceiver;
            SerializedProperty capture = serialized.FindProperty("captureSettings");
            capture.FindPropertyRelative("layerMask").intValue = plan.Capture.layerMask.value;
            capture.FindPropertyRelative("resolution").intValue = plan.Capture.resolution;
            capture.FindPropertyRelative("clipPlaneOffset").floatValue = plan.Capture.clipPlaneOffset;
            capture.FindPropertyRelative("useObliqueClipPlane").boolValue = plan.Capture.useObliqueClipPlane;
            capture.FindPropertyRelative("minClipPlaneDistance").floatValue = plan.Capture.minClipPlaneDistance;
            capture.FindPropertyRelative("reflectionNearClipPlane").floatValue = plan.Capture.reflectionNearClipPlane;
            capture.FindPropertyRelative("copyCameraClearFlags").boolValue = plan.Capture.copyCameraClearFlags;
            capture.FindPropertyRelative("fallbackClearFlags").intValue = (int)plan.Capture.fallbackClearFlags;
            capture.FindPropertyRelative("fallbackBackgroundColor").colorValue = plan.Capture.fallbackBackgroundColor;
        }
    }
}
