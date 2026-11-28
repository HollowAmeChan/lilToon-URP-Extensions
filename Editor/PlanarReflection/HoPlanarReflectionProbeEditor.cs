using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.PlanarReflection
{
    [CustomEditor(typeof(HoPlanarReflectionProbe)), CanEditMultipleObjects]
    public sealed class HoPlanarReflectionProbeEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (targets.Length != 1)
                return;
            var probeTarget = (HoPlanarReflectionProbe)target;
            foreach (HoPlanarReflectionReceiver receiver in probeTarget.Receivers)
            {
                MeshRenderer renderer = receiver?.Renderer;
                if (renderer && !receiver.TryGetSourceMaterial(out _, out _))
                    EditorGUILayout.HelpBox($"「{renderer.name}」的材质槽或子网格无效，或材质不支持平面探针。", MessageType.Warning);
            }
            var sceneView = SceneView.lastActiveSceneView;
            Camera camera = Application.isPlaying ? Camera.main : sceneView ? sceneView.camera : Camera.main;
            if (!HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera, out var snapshot))
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("相机", camera.name);
            EditorGUILayout.LabelField("候选 / 入选", $"{snapshot.Candidates} / {snapshot.Selected}");
            EditorGUILayout.LabelField("本帧捕获 / 缓存命中", $"{snapshot.CapturesThisFrame} / {snapshot.CacheHits}");
            EditorGUILayout.LabelField("不透明材质绑定", snapshot.OpaqueBindings.ToString());
            EditorGUILayout.LabelField("透明材质绑定", snapshot.TransparentBindings.ToString());
            if (HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(camera, probeTarget, out var texture))
            {
                Rect rect = GUILayoutUtility.GetAspectRect(texture.width / (float)texture.height);
                EditorGUI.DrawPreviewTexture(rect, texture);
            }
        }
    }
}
