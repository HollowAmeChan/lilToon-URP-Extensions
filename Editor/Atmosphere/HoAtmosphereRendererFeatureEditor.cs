using lilToon.URP.Extensions.Atmosphere;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.Atmosphere
{
    [CustomEditor(typeof(HoAtmosphereRendererFeature))]
    internal sealed class HoAtmosphereRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showSource = true;
        private bool showCapture;
        private bool showStatus;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var settings = serializedObject.FindProperty("settings");
            if (HoVolumeEditorGUI.Section(ref showSource, "天空来源", "这些值用于未覆盖的 Volume 参数。逐相机启用与调试在 Ho Atmosphere Volume。"))
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings, "source", "来源");
                    var source = (HoAtmosphereSource)settings.FindPropertyRelative("source").enumValueIndex;
                    if (source == HoAtmosphereSource.SkyboxMaterial) Draw(settings, "skyboxMaterial", "天空盒材质");
                    if (source == HoAtmosphereSource.RadianceCubemap) Draw(settings, "radianceCubemap", "原始 HDR Cubemap");
                    if (source == HoAtmosphereSource.Constant) Draw(settings, "constantColor", "环境颜色");
                    Draw(settings, "intensity", "强度");
                    Draw(settings, "tint", "染色");
                    Draw(settings, "rotationY", "水平旋转（度）");
                }
            }
            bool refresh = false;
            if (HoVolumeEditorGUI.Section(ref showCapture, "天空捕获"))
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings, "resolution", "每面分辨率");
                    Draw(settings, "update", "更新方式");
                    Draw(settings, "inSceneView", "场景视图捕获");
                    refresh = GUILayout.Button("刷新环境");
                }
            }
            serializedObject.ApplyModifiedProperties();
            var feature = (HoAtmosphereRendererFeature)target;
            if (refresh)
                feature.RefreshEnvironment();
            if (HoVolumeEditorGUI.Section(ref showStatus, "运行状态"))
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.LabelField("状态", feature.Status);
                    EditorGUILayout.LabelField("累计捕获", feature.CaptureCount.ToString());
                    EditorGUILayout.LabelField("空间介质", feature.MediumStatus);
                }
            }
        }

        private static void Draw(SerializedProperty settings, string name, string label)
        {
            var property = settings.FindPropertyRelative(name);
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
        }
    }
}
