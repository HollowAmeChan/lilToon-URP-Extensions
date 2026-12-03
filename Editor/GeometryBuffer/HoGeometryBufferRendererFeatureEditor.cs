using lilToon.URP.Extensions.GeometryBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.GeometryBuffer
{
    [CustomEditor(typeof(HoGeometryBufferRendererFeature))]
    internal sealed class HoGeometryBufferRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showGeometry = true;
        private bool showSurface;
        private bool showAdvancedSettings;
        private SerializedProperty settingsProperty;
        private SerializedProperty surfaceSettingsProperty;

        private void OnEnable()
        {
            settingsProperty = serializedObject.FindProperty("settings");
            surfaceSettingsProperty = serializedObject.FindProperty("surfaceSettings");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            if (settingsProperty == null)
                return;

            DrawGeometry();
            DrawSurface();
            DrawAdvanced();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawGeometry()
        {
            if (!HoVolumeEditorGUI.Section(ref showGeometry, "几何", "为 Region Mask、SSS 和屏幕效果提供几何数据。启用与调试在 Ho Geometry Buffer Volume。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty(settingsProperty, "layerMask", "几何层遮罩");
                DrawProperty(settingsProperty, "minRenderQueue", "最低渲染队列");
                DrawProperty(settingsProperty, "maxRenderQueue", "最高渲染队列");
                DrawProperty(settingsProperty, "renderScale", "几何分辨率");
                DrawProperty(settingsProperty, "skyRenderScale", "天空分辨率");
            }
        }

        private void DrawSurface()
        {
            if (surfaceSettingsProperty == null)
                return;

            if (!HoVolumeEditorGUI.Section(ref showSurface, "表面", "材质数值按相机需求生成。表面调试位于 Ho Geometry Buffer Volume。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty(surfaceSettingsProperty, "layerMask", "表面层遮罩");
                DrawProperty(surfaceSettingsProperty, "minRenderQueue", "最低渲染队列");
                DrawProperty(surfaceSettingsProperty, "maxRenderQueue", "最高渲染队列");
                DrawProperty(surfaceSettingsProperty, "enableSemanticLanes", "捕获材质限定通道");
                DrawProperty(surfaceSettingsProperty, "enableCorrelatedSemantics", "逐样本关联覆盖", "将 Region Mask 排在 Geometry Buffer 之前以关联覆盖样本。");
            }
        }

        private void DrawAdvanced()
        {
            if (!HoVolumeEditorGUI.Section(ref showAdvancedSettings, "高级", "绘制时机与着色器。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty(settingsProperty, "passEvent", "几何绘制时机");
                DrawProperty(surfaceSettingsProperty, "passEvent", "表面绘制时机");
                DrawProperty(settingsProperty, "skyPassEvent", "天空捕获时机");
                DrawProperty(settingsProperty, "skyCaptureShader", "天空捕获着色器");
                DrawProperty(settingsProperty, "debugShader", "几何调试着色器");
            }
        }
        private static void DrawProperty(SerializedProperty group, string relativeName, string label, string tooltip = null)
        {
            SerializedProperty property = group?.FindPropertyRelative(relativeName);
            if (property != null)
            {
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip));
            }
        }

    }
}
