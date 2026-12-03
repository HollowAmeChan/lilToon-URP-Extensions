using lilToon.URP.Extensions.RTDI;
using lilToon.URP.Extensions.RTDI.NRD;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.RTDI
{
    [CustomEditor(typeof(HoRTDIRendererFeature))]
    internal sealed class HoRTDIRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showTracing = true;
        private bool showResources;
        private bool showStatus;

        private void OnEnable() => ((HoRTDIRendererFeature)target).EnsureEditorShaderReferences();

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var settings = serializedObject.FindProperty("settings");

            if (HoVolumeEditorGUI.Section(ref showTracing, "追踪范围", "启用、采样和降噪在 Ho RTDI Volume，画面合成由 Ho ScreenProcess 的 RTDI 图层控制。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings.FindPropertyRelative("inSceneView"), "场景视图生产");
                    Draw(settings.FindPropertyRelative("rayBias"), "射线偏移（米）");
                    Draw(settings.FindPropertyRelative("geometryLayers"), "几何层");
                    Draw(settings.FindPropertyRelative("lightLayers"), "灯所在层");
                    Draw(settings.FindPropertyRelative("excludedRayMaterials"), "排除求交材质");
                }

            if (HoVolumeEditorGUI.Section(ref showResources, "着色资源", "需要同分辨率单采样的 Geometry Buffer 材质表面及 D3D12。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(serializedObject.FindProperty("shader"), "计算着色器");
                    Draw(serializedObject.FindProperty("nrdShaders"), "NRD 着色器库");
                    Draw(serializedObject.FindProperty("debugShader"), "调试着色器");
                    Draw(serializedObject.FindProperty("debugOverlayShader"), "网格调试着色器");
                }

            serializedObject.ApplyModifiedProperties();
            if (HoVolumeEditorGUI.Section(ref showStatus, "运行状态"))
                using (new EditorGUI.IndentLevelScope())
                    DrawStatus((HoRTDIRendererFeature)target);
        }

        private static void DrawStatus(HoRTDIRendererFeature feature)
        {
            EditorGUILayout.LabelField("状态", feature.Status);
            var context = feature.ContextForCamera(SceneView.lastActiveSceneView?.camera) ?? feature.LastContext;
            if (context?.nrd == null)
                return;

            var applied = context.nrd.AppliedSettings;
            string state = context.nrd.StableDiffuseHistory ? "静止累积" : "变化响应";
            EditorGUILayout.LabelField(new GUIContent("降噪历史（主 / 快速）", "快速历史用于裁剪主历史。"),
                new GUIContent($"{state} / 漫反射 {applied.diffFrames}/{applied.diffFast} / 镜面 {applied.specFrames}/{applied.specFast}"));
            if (context.nrd.SceneViewPreview)
                EditorGUILayout.LabelField("预览采样", $"{context.nrd.SceneViewAccumulatedFrames}/{HoRTDINrdContext.SceneViewSettledSamples}");
        }

        private static void Draw(SerializedProperty property, string label)
        {
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
        }
    }
}
