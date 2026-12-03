using lilToon.URP.Extensions.SSGI;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.SSGI
{
    [CustomEditor(typeof(HoSSGIRendererFeature))]
    internal sealed class HoSSGIRendererFeatureEditor : UnityEditor.Editor
    {
        private SerializedProperty settings;

        private void OnEnable() => settings = serializedObject.FindProperty("settings");

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            Draw("passEvent", "追踪时机", "读取已着色的不透明颜色与 Geometry Buffer。启用、质量和调试在 Ho SSGI Volume。");
            Draw("compositePassEvent", "合成时机", "在后处理之前合成 SSGI。");
            Draw("shader", "追踪着色器");
            Draw("debugShader", "调试着色器");
            serializedObject.ApplyModifiedProperties();
        }

        private void Draw(string name, string label, string tooltip = null)
        {
            var property = settings?.FindPropertyRelative(name);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip));
        }
    }
}
