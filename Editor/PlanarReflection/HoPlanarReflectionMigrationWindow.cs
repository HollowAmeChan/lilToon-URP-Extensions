using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.PlanarReflection
{
    internal sealed class HoPlanarReflectionMigrationWindow : EditorWindow
    {
        [SerializeField] private HoPlanarReflectionSurface source;
        [SerializeField] private HoPlanarReflectionProbe destination;
        [SerializeField] private bool allowGrowth;

        private HoPlanarReflectionMigration.Assessment assessment;
        private string actionResult;
        private Vector2 scroll;

        [MenuItem("HoLil/平面反射/迁移旧表面")]
        private static void Open()
        {
            GameObject selected = Selection.activeGameObject;
            ShowWindow(selected != null ? selected.GetComponent<HoPlanarReflectionSurface>() : null);
        }

        [MenuItem("CONTEXT/HoPlanarReflectionSurface/预检与迁移")]
        private static void OpenFromSurface(MenuCommand command)
            => ShowWindow(command.context as HoPlanarReflectionSurface);

        private static void ShowWindow(HoPlanarReflectionSurface selected)
        {
            var window = GetWindow<HoPlanarReflectionMigrationWindow>("平面反射迁移");
            if (selected != null)
            {
                window.source = selected;
                window.destination = null;
                window.allowGrowth = false;
                window.ClearAssessment();
            }
            window.minSize = new Vector2(400, 280);
            window.Show();
        }

        private void OnEnable() => Undo.undoRedoPerformed += OnUndoRedo;

        private void OnDisable() => Undo.undoRedoPerformed -= OnUndoRedo;

        private void OnUndoRedo()
        {
            ClearAssessment();
            Repaint();
        }

        private void ClearAssessment()
        {
            assessment = null;
            actionResult = null;
        }

        private void OnGUI()
        {
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;

            EditorGUI.BeginChangeCheck();
            source = (HoPlanarReflectionSurface)EditorGUILayout.ObjectField(
                "旧平面反射表面", source, typeof(HoPlanarReflectionSurface), true);
            destination = (HoPlanarReflectionProbe)EditorGUILayout.ObjectField(
                new GUIContent("现有探针", "留空将按旧镜面和捕获设置新建探针。"),
                destination, typeof(HoPlanarReflectionProbe), true);
            using (new EditorGUI.DisabledScope(destination == null))
                allowGrowth = EditorGUILayout.ToggleLeft("允许扩展现有探针的影响范围", allowGrowth);
            if (EditorGUI.EndChangeCheck())
                ClearAssessment();

            EditorGUILayout.HelpBox(
                "转换前请在目标材质槽使用已关闭旧平面反射的材质。转换会保留旧组件及其设置并停用组件，场景操作可撤销。",
                MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(source == null))
                {
                    if (GUILayout.Button("只读预检"))
                    {
                        actionResult = null;
                        assessment = HoPlanarReflectionMigration.Analyze(source, destination, allowGrowth);
                    }
                }

                using (new EditorGUI.DisabledScope(assessment == null || !assessment.CanApply))
                {
                    if (GUILayout.Button("转换选定表面"))
                    {
                        bool success = HoPlanarReflectionMigration.Apply(source, destination, allowGrowth,
                            out HoPlanarReflectionProbe probe, out actionResult);
                        assessment = HoPlanarReflectionMigration.Analyze(source, destination, allowGrowth);
                        if (success && probe != null)
                            EditorGUIUtility.PingObject(probe);
                    }
                }
            }

            if (!string.IsNullOrEmpty(actionResult))
                EditorGUILayout.HelpBox(actionResult, assessment != null && assessment.AlreadyMigrated
                    ? MessageType.Info : MessageType.Warning);
            if (assessment != null)
                DrawAssessment(assessment);
        }

        private static void DrawAssessment(HoPlanarReflectionMigration.Assessment result)
        {
            EditorGUILayout.HelpBox(result.Message, result.CanApply || result.AlreadyMigrated
                ? MessageType.Info : MessageType.Warning);
            using (new EditorGUI.DisabledScope(true))
            {
                if (result.Renderer != null)
                    EditorGUILayout.ObjectField("目标 Renderer", result.Renderer, typeof(Renderer), true);
                if (result.Material != null)
                {
                    EditorGUILayout.ObjectField("来源材质", result.Material, typeof(Material), false);
                    EditorGUILayout.LabelField("材质槽 / 子网格", $"{result.Slot} / {result.Submesh}");
                }
                if (result.RequiredExtents != Vector3.zero)
                    EditorGUILayout.Vector3Field("所需影响半径", result.RequiredExtents);
                if (result.Capture.resolution > 0)
                {
                    EditorGUILayout.Vector3Field("旧镜面原点", result.OldPlane.position);
                    EditorGUILayout.Vector3Field("旧镜面法线", result.OldPlane.up);
                    EditorGUILayout.LabelField("旧捕获分辨率 / 更新间隔",
                        $"{result.Capture.resolution} / {result.FrameInterval}");
                }
                if (result.AlreadyMigrated)
                    EditorGUILayout.ObjectField("绑定探针", result.Destination, typeof(HoPlanarReflectionProbe), true);
                else if (result.Destination != null)
                    EditorGUILayout.Vector3Field("现有探针影响半径", result.Destination.InfluenceExtents);
            }
        }
    }
}
