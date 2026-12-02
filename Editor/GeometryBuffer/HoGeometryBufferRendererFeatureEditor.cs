using lilToon.URP.Extensions.Editor;
using lilToon.URP.Extensions.GeometryBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.GeometryBuffer
{
    [CustomEditor(typeof(HoGeometryBufferRendererFeature))]
    internal sealed class HoGeometryBufferRendererFeatureEditor : UnityEditor.Editor
    {
        private static readonly Color RuntimeColor = new Color(0.46f, 0.64f, 0.92f);
        private static readonly Color SurfaceColor = new Color(0.42f, 0.72f, 0.63f);
        private static readonly Color DebugColor = new Color(0.86f, 0.62f, 0.38f);
        private static readonly Color AdvancedColor = new Color(0.62f, 0.58f, 0.78f);

        private static bool showRuntime;
        private static bool showSurface;
        private static bool showDebug;
        private static bool showAdvancedSettings;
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
            {
                DrawDefaultInspector();
                serializedObject.ApplyModifiedProperties();
                return;
            }

            EditorGUILayout.HelpBox(
                "输出几何与表面数据，供 Region Mask、次表面散射和其他屏幕空间效果读取。使用逐样本关联时，请在 Renderer Features 中将 Region Mask 排在此项之前。",
                MessageType.Info);

            DrawRuntime();
            DrawSurface();
            DrawDebug();
            DrawAdvanced();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRuntime()
        {
            SerializedProperty enabled = Find("enabled");
            SerializedProperty renderScale = Find("renderScale");
            string summary = LilUrpEditorSectionGui.BoolSummary(enabled) + " / " + LilUrpEditorSectionGui.EnumName(renderScale);

            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showRuntime, "几何", summary, RuntimeColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty(settingsProperty, "enabled", "启用几何数据");
                DrawProperty(settingsProperty, "layerMask", "几何层遮罩");
                DrawProperty(settingsProperty, "minRenderQueue", "最低渲染队列");
                DrawProperty(settingsProperty, "maxRenderQueue", "最高渲染队列");
                DrawProperty(settingsProperty, "renderScale", "几何分辨率");
                DrawProperty(settingsProperty, "enableSkyBuffer", "捕获天空");
                DrawProperty(settingsProperty, "skyRenderScale", "天空分辨率");
            }
        }

        private void DrawSurface()
        {
            if (surfaceSettingsProperty == null)
                return;

            SerializedProperty enabled = surfaceSettingsProperty.FindPropertyRelative("enabled");
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showSurface, "表面", LilUrpEditorSectionGui.BoolSummary(enabled), SurfaceColor))
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty(surfaceSettingsProperty, "enabled", "启用表面数据");
                using (new EditorGUI.DisabledScope(enabled != null && !enabled.hasMultipleDifferentValues && !enabled.boolValue))
                {
                    DrawProperty(surfaceSettingsProperty, "layerMask", "表面层遮罩");
                    DrawProperty(surfaceSettingsProperty, "minRenderQueue", "最低渲染队列");
                    DrawProperty(surfaceSettingsProperty, "maxRenderQueue", "最高渲染队列");
                    DrawProperty(surfaceSettingsProperty, "enableSemanticLanes", "材质限定");
                    DrawProperty(surfaceSettingsProperty, "enableCorrelatedSemantics", "逐样本关联");
                }
                EditorGUILayout.LabelField("表面调试位于 Ho Geometry Buffer Volume。", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void DrawDebug()
        {
            SerializedProperty debugMode = Find("debugMode");
            string summary = LilUrpEditorSectionGui.EnumName(debugMode);

            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showDebug, "几何调试", summary, DebugColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty(settingsProperty, "debugMode", "调试模式");
                DrawProperty(settingsProperty, "debugInSceneView", "场景视图");
                DrawProperty(settingsProperty, "debugInGameView", "游戏视图");
                DrawProperty(settingsProperty, "debugDepthNear", "深度近端");
                DrawProperty(settingsProperty, "debugDepthFar", "深度远端");
                DrawDebugInteractionNotice();
            }
        }

        private void DrawAdvanced()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showAdvancedSettings, "高级", "时机 / Shader", AdvancedColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty(settingsProperty, "passEvent", "几何绘制时机");
                DrawProperty(surfaceSettingsProperty, "passEvent", "表面绘制时机");
                var surfaceEnabled = surfaceSettingsProperty?.FindPropertyRelative("enabled");
                using (new EditorGUI.DisabledScope(surfaceEnabled != null && !surfaceEnabled.hasMultipleDifferentValues && !surfaceEnabled.boolValue))
                {
                    DrawProperty(surfaceSettingsProperty, "reuseCameraDepth", "复用相机深度",
                        "只读复用已生成的相机深度。有材质依赖模板或无法确认安全时，继续使用独立深度。");
                    DrawProperty(surfaceSettingsProperty, "alwaysProduce", "始终输出材质数值",
                        "默认按相机需求生成。旧自定义效果尚未登记需求时，可开启以取得每台相机的材质数值与深度。");
                }
                DrawProperty(settingsProperty, "skyPassEvent", "天空捕获时机");
                DrawProperty(settingsProperty, "fallbackShader", "几何兜底 Shader");
                DrawProperty(settingsProperty, "skyCaptureShader", "天空捕获 Shader");
                DrawProperty(settingsProperty, "debugShader", "几何调试 Shader");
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

        private SerializedProperty Find(string relativeName)
        {
            return settingsProperty?.FindPropertyRelative(relativeName);
        }

        private void DrawDebugInteractionNotice()
        {
            SerializedProperty debugMode = settingsProperty.FindPropertyRelative("debugMode");
            if (debugMode == null || debugMode.enumValueIndex == (int)HoGeometryBufferDebugMode.Off)
            {
                return;
            }

            EditorGUILayout.HelpBox(
                "调试预览在最终抗锯齿和画面合成之后显示。",
                MessageType.Info);
        }
    }
}
