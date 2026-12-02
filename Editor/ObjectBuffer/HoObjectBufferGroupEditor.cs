using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    [CustomEditor(typeof(HoObjectBufferGroup)), CanEditMultipleObjects]
    internal sealed class HoObjectBufferGroupEditor : UnityEditor.Editor
    {
        private ReorderableList selections;

        private void OnEnable()
        {
            selections = new ReorderableList(serializedObject, serializedObject.FindProperty("selections"));
            selections.drawHeaderCallback = rect => EditorGUI.LabelField(rect, "具名选区");
            selections.elementHeightCallback = index => EditorGUI.GetPropertyHeight(
                selections.serializedProperty.GetArrayElementAtIndex(index), true) + 4f;
            selections.drawElementCallback = (rect, index, active, focused) =>
            {
                var item = selections.serializedProperty.GetArrayElementAtIndex(index);
                var name = item.FindPropertyRelative("name").stringValue;
                rect.y += 2f;
                rect.height -= 4f;
                EditorGUI.PropertyField(rect, item, new GUIContent(name), true);
            };
            selections.onAddCallback = list =>
            {
                var entries = list.serializedProperty;
                int index = entries.arraySize;
                entries.InsertArrayElementAtIndex(index);
                var item = entries.GetArrayElementAtIndex(index);
                item.FindPropertyRelative("name").stringValue = "新选区";
                item.FindPropertyRelative("localId").stringValue = System.Guid.NewGuid().ToString("N");
                item.FindPropertyRelative("sharedName").stringValue = string.Empty;
                item.FindPropertyRelative("displayColor").colorValue = new Color(.2f, .6f, 1f, 1f);
                item.FindPropertyRelative("includeChildren").boolValue = true;
                item.FindPropertyRelative("renderers").ClearArray();
                item.isExpanded = true;
                list.index = index;
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField("表面登记", EditorStyles.boldLabel);
            var manual = serializedObject.FindProperty("useExplicitSurfaceScope");
            EditorGUILayout.PropertyField(manual, new GUIContent("手动指定表面", "默认从组件所在物体登记表面。"));
            if (manual.boolValue)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("surfaceScope"), new GUIContent("登记范围"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("includeSurfaceChildren"), new GUIContent("包含子级"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("surfaceDebugColor"), new GUIContent("表面调试色"));

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(serializedObject.isEditingMultipleObjects))
                selections.DoLayoutList();

            if (serializedObject.ApplyModifiedProperties()) HoObjectBufferGroup.RefreshLoadedScenes();

            foreach (var conflict in HoObjectBufferGroup.GetConflicts())
                if (conflict.Involves((HoObjectBufferGroup)target))
                    EditorGUILayout.HelpBox(conflict.Describe(), MessageType.Warning);
        }
    }
}
