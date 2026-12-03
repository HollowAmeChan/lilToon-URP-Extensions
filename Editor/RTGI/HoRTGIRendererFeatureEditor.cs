using lilToon.URP.Extensions.RTGI;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.RTGI
{
    [CustomEditor(typeof(HoRTGIRendererFeature))]
    internal sealed class HoRTGIRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showQuality = true;
        private bool showSky;
        private bool showTracing;
        private bool showResources;
        private bool showStatus;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var settings = serializedObject.FindProperty("settings");
            if (HoVolumeEditorGUI.Section(ref showQuality, "采样默认值", "启用与覆盖在 Ho RTGI Volume。画面合成由 Ho ScreenProcess 的 RTGI 图层控制。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings, "secondaryLightSamples", "次级灯光候选数");
                    Draw(settings, "temporal", "时间重采样");
                    Draw(settings, "maxHistory", "ReSTIR 历史上限", "控制样本复用的历史长度。");
                    Draw(settings, "spatial", "空间重采样");
                    Draw(settings, "spatialSamples", "邻域样本数");
                    Draw(settings, "spatialRadius", "邻域半径（像素）");
                }

            if (HoVolumeEditorGUI.Section(ref showSky, "天空照明"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings, "useEnvironment", "天空环境光");
                    Draw(settings, "secondaryEnvironmentSamples", "次级天空候选数");
                    Draw(settings, "includeDirectEnvironment", "包含主表面直接天空", "与 RTDI 配合时，由 RTDI 提供主表面的直接天空光。");
                }

            if (HoVolumeEditorGUI.Section(ref showTracing, "追踪范围"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(settings, "inSceneView", "场景视图生产");
                    Draw(settings, "rayBias", "射线偏移（米）");
                    Draw(settings, "maxDistance", "几何追踪距离（米）");
                    Draw(settings, "geometryLayers", "几何层");
                    Draw(settings, "lightLayers", "灯所在层");
                    Draw(settings, "excludedRayMaterials", "排除求交材质");
                }

            if (HoVolumeEditorGUI.Section(ref showResources, "着色资源", "需要同分辨率单采样的 Geometry Buffer 材质表面及 D3D12。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(serializedObject, "shader", "计算着色器");
                    Draw(serializedObject, "rayShader", "光线追踪着色器");
                    Draw(serializedObject, "secondaryMaterialShader", "命中材质着色器");
                    Draw(serializedObject, "nrdShaders", "NRD 着色器库");
                }

            serializedObject.ApplyModifiedProperties();
            if (HoVolumeEditorGUI.Section(ref showStatus, "运行状态"))
                using (new EditorGUI.IndentLevelScope())
                    EditorGUILayout.LabelField("状态", ((HoRTGIRendererFeature)target).Status);
        }

        private static void Draw(SerializedProperty settings, string name, string label, string tooltip = null) =>
            DrawProperty(settings.FindPropertyRelative(name), label, tooltip);

        private static void Draw(SerializedObject settings, string name, string label) =>
            DrawProperty(settings.FindProperty(name), label);

        private static void DrawProperty(SerializedProperty property, string label, string tooltip = null)
        {
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip), true);
        }
    }
}
