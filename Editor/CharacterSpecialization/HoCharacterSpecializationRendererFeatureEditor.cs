using lilToon.URP.Extensions.CharacterSpecialization;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.CharacterSpecialization
{
    [CustomEditor(typeof(HoCharacterSpecializationRendererFeature))]
    internal sealed class HoCharacterSpecializationRendererFeatureEditor : UnityEditor.Editor
    {
        private static bool showResources;
        private SerializedProperty settings;

        private void OnEnable() => settings = serializedObject.FindProperty("settings");

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            Draw("passEvent", "渲染时机", "角色捕获与合成的执行时机。效果和调试从 Ho Character Specialization Volume 控制。");
            Draw("renderScale", "捕获分辨率", "降低捕获分辨率可减少显存带宽。");
            Draw("pixelReferenceHeight", "像素参考高度", "Volume 启用分辨率缩放时，以此高度解释像素尺寸。");
            Draw("layerMask", "捕获图层", "选取能写入角色捕获的图层。");
            Draw("minRenderQueue", "最低渲染队列", "捕获包含的最低队列。");
            Draw("maxRenderQueue", "最高渲染队列", "捕获包含的最高队列。");

            if (HoVolumeEditorGUI.Section(ref showResources, "Shader 资源", "为空时使用包内 Shader。"))
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw("compositeShader", "角色合成", "覆盖角色特化合成 Shader。");
                    Draw("faceHairDiffuseShader", "前发漫反射", "覆盖前发漫反射 Shader。");
                    Draw("subjectOutlineShader", "轮廓场", "覆盖主体和增强描边共用的轮廓场 Shader。");
                }
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void Draw(string propertyName, string label, string tooltip)
        {
            var property = settings.FindPropertyRelative(propertyName);
            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip));
        }
    }
}
