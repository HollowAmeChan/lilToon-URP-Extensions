using lilToon.URP.Extensions.PostProcessing;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.PostProcessing
{
    [CustomEditor(typeof(ScreenProcessRendererFeature))]
    internal sealed class ScreenProcessRendererFeatureEditor : UnityEditor.Editor
    {
        private static bool showSubjectMask;
        private SerializedProperty defaultLayerShader;
        private SerializedProperty subjectLayerMask;
        private SerializedProperty subjectMinRenderQueue;
        private SerializedProperty subjectMaxRenderQueue;
        private SerializedProperty subjectMaskShader;

        private void OnEnable()
        {
            defaultLayerShader = serializedObject.FindProperty("settings.defaultLayerShader");
            subjectLayerMask = serializedObject.FindProperty("settings.subjectLayerMask");
            subjectMinRenderQueue = serializedObject.FindProperty("settings.subjectMinRenderQueue");
            subjectMaxRenderQueue = serializedObject.FindProperty("settings.subjectMaxRenderQueue");
            subjectMaskShader = serializedObject.FindProperty("settings.subjectMaskShader");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawProperty(defaultLayerShader, "默认图层 Shader");
            showSubjectMask = EditorGUILayout.Foldout(showSubjectMask,
                new GUIContent("投影备用遮罩", "区域遮罩不可用时使用的投影输入。"), true);
            if (showSubjectMask)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    DrawProperty(subjectLayerMask, "对象层");
                    DrawProperty(subjectMinRenderQueue, "最小渲染队列");
                    DrawProperty(subjectMaxRenderQueue, "最大渲染队列");
                    DrawProperty(subjectMaskShader, "遮罩 Shader");
                }
            }
            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawProperty(SerializedProperty property, string label)
        {
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }
    }
}
