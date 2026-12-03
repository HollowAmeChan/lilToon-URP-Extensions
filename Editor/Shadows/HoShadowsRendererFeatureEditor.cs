using lilToon.URP.Extensions.Shadows;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.Shadows
{
    [CustomEditor(typeof(HoShadowsRendererFeature)), CanEditMultipleObjects]
    internal sealed class HoShadowsRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showCharacter;
        private bool showRayTraced;
        private bool showRayResources;
        private SerializedProperty additionalLightBudget;
        private SerializedProperty characterSettings;
        private SerializedProperty raySettings;

        private void OnEnable()
        {
            additionalLightBudget = serializedObject.FindProperty("additionalLightBudget");
            characterSettings = serializedObject.FindProperty("characterSettings");
            raySettings = serializedObject.FindProperty("rayTracedShadowSettings");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            Draw(additionalLightBudget, "附加灯预算", "Volume 未覆盖时的附加灯阴影上限。屏幕阴影的启用、接收与调试在 Ho Shadows Volume。");

            if (HoVolumeEditorGUI.Section(ref showCharacter, "角色图集", "角色组件声明接收域，Ho Shadows Volume 控制各相机的角色阴影。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(characterSettings.FindPropertyRelative("resolution"), "单角色分辨率");
                    Draw(characterSettings.FindPropertyRelative("softnessRadius"), "PCF 半径（纹素）", "以角色图集纹素为单位，范围为 1 到 2。");
                    Draw(characterSettings.FindPropertyRelative("maxCharacters"), "角色接收域上限");
                    Draw(characterSettings.FindPropertyRelative("maxAtlasSize"), "图集边长上限（像素）");
                    Draw(characterSettings.FindPropertyRelative("depthBias"), "深度偏移（纹素）");
                    Draw(characterSettings.FindPropertyRelative("normalBias"), "法线偏移（纹素）");
                }

            if (HoVolumeEditorGUI.Section(ref showRayTraced, "光追阴影默认值", "使用当前相机 Geometry Buffer 的材质表面与 Ho RT 公共资源。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(raySettings.FindPropertyRelative("reconstruction"), "阴影重建");
                    Draw(raySettings.FindPropertyRelative("angularDiameter"), "默认光源角直径（度）");
                    Draw(raySettings.FindPropertyRelative("samplesPerPixel"), "原始参考样本数");
                    Draw(raySettings.FindPropertyRelative("singleFrameEstimates"), "无历史同帧估计数");
                    Draw(raySettings.FindPropertyRelative("samplingSeed"), "采样种子");
                    Draw(raySettings.FindPropertyRelative("inSceneView"), "场景视图生产");
                    Draw(raySettings.FindPropertyRelative("lightSelection"), "请求灯范围");
                    Draw(raySettings.FindPropertyRelative("lightLayers"), "灯所在层");
                    Draw(raySettings.FindPropertyRelative("geometryLayers"), "投射物层");
                    Draw(raySettings.FindPropertyRelative("excludedRayMaterials"), "排除投射材质");
                    Draw(raySettings.FindPropertyRelative("rayBias"), "射线偏移（米）");
                    Draw(raySettings.FindPropertyRelative("maxDistance"), "射线距离上限（米）");
                }

            if (HoVolumeEditorGUI.Section(ref showRayResources, "光追资源"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw(serializedObject.FindProperty("rayTracedShadowProgram"), "RT 阴影程序");
                    Draw(serializedObject.FindProperty("rayVisibilityMaterial"), "RT 可见度着色器");
                    Draw(serializedObject.FindProperty("rayShadowReconstruction"), "RT 重建程序");
                    Draw(serializedObject.FindProperty("rayShadowReconstructionPasses"), "RT 重建阶段");
                    Draw(serializedObject.FindProperty("rayShadowDebugShader"), "RT 调试着色器");
                }
            serializedObject.ApplyModifiedProperties();
        }

        private static void Draw(SerializedProperty property, string label, string tooltip = null)
        {
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip), true);
        }
    }
}
