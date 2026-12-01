using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.Editor.ObjectBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.CharacterSpecialization
{
    [CustomEditor(typeof(HoCharacterSpecializationRegions))]
    internal sealed class HoCharacterSpecializationRegionsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var source = serializedObject.FindProperty("objectGroup");
            EditorGUILayout.PropertyField(source, new GUIContent("区域遮罩"));
            var mask = source.objectReferenceValue as HoObjectBufferGroup;
            Choose("subjectOutline", "主体轮廓");
            Choose("face", "脸色来源与前发投影接收");
            Choose("frontHair", "前发投射与脸色扩散接收");
            Choose("eyes", "眼透颜色来源");
            Choose("eyeReveal", "眼透范围");
            Choose("accessory", "配件遮罩");
            Choose("enhancedOutline", "增强轮廓来源");
            serializedObject.ApplyModifiedProperties();

            void Choose(string field, string label) => HoRegionMaskEditorFields.Choose(serializedObject.FindProperty(field), mask, label);
        }
    }
}
