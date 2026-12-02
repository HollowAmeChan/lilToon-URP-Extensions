using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryBuffer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace lilToon.URP.Extensions.Editor.GeometryBuffer
{
    // Material import and scene/undo notifications keep derived flags current without a camera hook.
    [InitializeOnLoad]
    internal sealed class HoGeometryMaterialPassesEditor : AssetPostprocessor
    {
        private static readonly HashSet<int> PendingObjects = new();
        private static readonly List<Material> SharedMaterials = new();
        private static bool refreshLoadedMaterials;

        static HoGeometryMaterialPassesEditor()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.sceneClosed += HoGeometryMaterialPasses.ForgetScene;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            Undo.undoRedoPerformed += QueueLoadedMaterials;
            QueueLoadedMaterials();
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode) =>
            HoGeometryMaterialPasses.EnsureSceneSynchronized(scene);

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (Array.Exists(importedAssets, AffectsMaterialPasses) || Array.Exists(movedAssets, AffectsMaterialPasses))
                QueueLoadedMaterials();
        }

        private static bool AffectsMaterialPasses(string assetPath) =>
            assetPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) ||
            assetPath.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) ||
            assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        private static void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                switch (stream.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeAssetObjectProperties:
                        stream.GetChangeAssetObjectPropertiesEvent(i, out var assetChange);
                        PendingObjects.Add(assetChange.instanceId);
                        break;
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var componentChange);
                        if (ResolveObject(componentChange.instanceId) is Renderer)
                            PendingObjects.Add(componentChange.instanceId);
                        break;
                    case ObjectChangeKind.CreateGameObjectHierarchy:
                        stream.GetCreateGameObjectHierarchyEvent(i, out var created);
                        PendingObjects.Add(created.instanceId);
                        break;
                    case ObjectChangeKind.UpdatePrefabInstances:
                        QueueLoadedMaterials();
                        break;
                }
            }
            if (PendingObjects.Count > 0)
                ScheduleRefresh();
        }

        private static void QueueLoadedMaterials()
        {
            refreshLoadedMaterials = true;
            ScheduleRefresh();
        }

        private static void ScheduleRefresh()
        {
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        private static void Refresh()
        {
            if (refreshLoadedMaterials)
            {
                refreshLoadedMaterials = false;
                PendingObjects.Clear();
                HoGeometryMaterialPasses.SynchronizeLoadedMaterials();
                return;
            }

            foreach (int id in PendingObjects)
            {
                switch (ResolveObject(id))
                {
                    case Material material:
                        HoGeometryMaterialPasses.Synchronize(material);
                        break;
                    case Renderer renderer:
                        SynchronizeRenderer(renderer);
                        break;
                    case GameObject root:
                        foreach (var child in root.GetComponentsInChildren<Renderer>(true))
                            SynchronizeRenderer(child);
                        break;
                }
            }
            PendingObjects.Clear();
        }

        private static UnityEngine.Object ResolveObject(int id)
        {
#if UNITY_6000_3_OR_NEWER
            return EditorUtility.EntityIdToObject(id);
#else
            return EditorUtility.InstanceIDToObject(id);
#endif
        }

        private static void SynchronizeRenderer(Renderer renderer)
        {
            renderer.GetSharedMaterials(SharedMaterials);
            foreach (var material in SharedMaterials)
                HoGeometryMaterialPasses.Synchronize(material);
            SharedMaterials.Clear();
        }
    }
}
