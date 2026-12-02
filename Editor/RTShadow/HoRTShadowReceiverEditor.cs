using lilToon.URP.Extensions.Editor.ObjectBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.RTShadow;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.RTShadow
{
    [CustomEditor(typeof(HoRTShadowReceiver))]
    public sealed class HoRTShadowReceiverEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var mask = serializedObject.FindProperty("objectGroup");
            EditorGUILayout.PropertyField(mask, new GUIContent("区域遮罩"));
            HoRegionMaskEditorFields.ChooseMany(serializedObject.FindProperty("receiverSelectionIds"),
                mask.objectReferenceValue as HoObjectBufferGroup, "接收选区");
            var allLights = serializedObject.FindProperty("receiveAllLights");
            EditorGUILayout.PropertyField(allLights);
            if (!allLights.boolValue)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("lights"), true);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
