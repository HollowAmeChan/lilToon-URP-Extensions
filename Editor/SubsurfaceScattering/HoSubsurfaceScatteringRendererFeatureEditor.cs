using lilToon.URP.Extensions.SubsurfaceScattering;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.SubsurfaceScattering
{
    [CustomEditor(typeof(HoSubsurfaceScatteringRendererFeature))]
    internal sealed class HoSubsurfaceScatteringRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showDefaults = true;
        private bool showProfiles;
        private bool showAdvanced;
        private bool showStatus;

        private SerializedProperty settingsProperty;

        private void OnEnable()
        {
            settingsProperty = serializedObject.FindProperty("settings");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            if (settingsProperty == null)
                return;

            DrawDefaults();
            DrawProfiles();
            DrawAdvanced();
            if (HoVolumeEditorGUI.Section(ref showStatus, "运行状态"))
                using (new EditorGUI.IndentLevelScope())
                    DrawRuntimeDiagnostics();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDefaults()
        {
            if (!HoVolumeEditorGUI.Section(ref showDefaults, "散射默认值", "启用、覆盖和调试由当前相机的 Ho SSS Volume 控制。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty("renderScale");
                DrawProperty("quality");
                DrawProperty("strength");
            }
        }

        private static void DrawRuntimeDiagnostics()
        {
            HoSubsurfaceScatteringRuntimeDiagnosticSnapshot snapshot = HoSubsurfaceScatteringRuntimeDiagnostics.CurrentSnapshot;
            if (!snapshot.IsValid)
            {
                EditorGUILayout.LabelField(new GUIContent("状态", "让使用此 RendererFeature 的 Scene/Game camera 渲染一帧后更新。"), new GUIContent("尚无记录"));
                return;
            }

            EditorGUILayout.LabelField("帧", snapshot.FrameCount.ToString());
            EditorGUILayout.LabelField("相机", snapshot.CameraName);
            EditorGUILayout.LabelField("阶段", snapshot.Stage);
            EditorGUILayout.LabelField("Camera Color", FormatAvailable(snapshot.CameraColorAvailable));
            EditorGUILayout.LabelField("Region Mask 覆盖率", FormatAvailable(snapshot.CoverageAvailable));
            EditorGUILayout.LabelField("Geometry Buffer", FormatAvailable(snapshot.GeometryBufferAvailable));

            if (!snapshot.Ready)
                EditorGUILayout.HelpBox("Ho-SSS 已跳过：" + snapshot.Reason, MessageType.Warning);
        }

        private void DrawProfiles()
        {
            SerializedProperty profiles = Find("profiles");
            if (!HoVolumeEditorGUI.Section(ref showProfiles, "扩散配置", "按材质的 SSS 配置 ID 选择散射参数。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty(profiles, includeChildren: true);
            }
        }

        private void DrawAdvanced()
        {
            if (!HoVolumeEditorGUI.Section(ref showAdvanced, "高级", "绘制资源，以及配置 ID 未命中时的扩散和透射。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.LabelField("调度", EditorStyles.boldLabel);
                DrawProperty("sourcePassEvent");
                DrawProperty("compositePassEvent");
                DrawProperty("shader");

                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("Profile 未命中回退", EditorStyles.boldLabel);
                DrawProperty("radius");
                DrawProperty("color");
                DrawProperty("sourcePreserve");
                DrawProperty("depthTolerance");
                DrawProperty("normalTolerance");

                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("透射补偿", EditorStyles.boldLabel);
                DrawProperty("transmissionStrength");
                DrawProperty("transmissionRadius");
                DrawProperty("transmissionSamples");
                DrawProperty("transmissionMainLightDirection");
                DrawProperty("transmissionDepthWeight");
                DrawProperty("transmissionEdgeBoost");
                DrawProperty("transmissionRimWeight");
                DrawProperty("transmissionBlendMode");
                DrawProperty("transmissionTintInjection");
                DrawProperty("transmissionSmoothing");
                DrawProperty("transmissionColor");
            }
        }

        private void DrawProperty(string relativeName, bool includeChildren = false)
        {
            DrawProperty(Find(relativeName), includeChildren);
        }

        private SerializedProperty Find(string relativeName)
        {
            return settingsProperty?.FindPropertyRelative(relativeName);
        }

        private static void DrawProperty(SerializedProperty property, bool includeChildren = false)
        {
            if (property != null)
            {
                EditorGUILayout.PropertyField(property, includeChildren);
            }
        }

        private static string FormatAvailable(bool available)
        {
            return available ? "可用" : "缺失";
        }

    }
}
