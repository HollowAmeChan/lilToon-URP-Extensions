using System.Collections.Generic;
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
            EditorGUILayout.PropertyField(serializedObject.FindProperty("objectGroup"), new GUIContent("区域遮罩"));
            var allLights=serializedObject.FindProperty("receiveAllLights");EditorGUILayout.PropertyField(allLights);
            if(!allLights.boolValue)EditorGUILayout.PropertyField(serializedObject.FindProperty("lights"),true);
            var group=serializedObject.FindProperty("objectGroup").objectReferenceValue as HoObjectBufferGroup;
            var whole=serializedObject.FindProperty("receiveWholeGroup");
            if (group != null && group.stableSurfaceIdentities)
            {
                serializedObject.FindProperty("useNamedSelections").boolValue = true;
                HoRegionMaskEditorFields.ChooseMany(serializedObject.FindProperty("receiverSelectionIds"), group, "接收范围");
            }
            else if(group==null)EditorGUILayout.HelpBox("指定区域遮罩后选择接收范围。",MessageType.Info);
            else
            {
                EditorGUILayout.PropertyField(whole);
                if (!whole.boolValue)
                {
                var selected=serializedObject.FindProperty("receiverParts");var names=new List<string>();
                foreach(var part in group.parts)if(part!=null&&!string.IsNullOrEmpty(part.name)&&!names.Contains(part.name))names.Add(part.name);
                foreach(var name in names)
                {
                    int found=-1;for(int i=0;i<selected.arraySize;i++)if(selected.GetArrayElementAtIndex(i).stringValue==name){found=i;break;}
                    bool next=EditorGUILayout.ToggleLeft(name,found>=0);
                    if(next&&found<0){int i=selected.arraySize;selected.InsertArrayElementAtIndex(i);selected.GetArrayElementAtIndex(i).stringValue=name;}
                    if(!next&&found>=0)selected.DeleteArrayElementAtIndex(found);
                }
                if(names.Count==0)EditorGUILayout.HelpBox("OB 组还没有具名部件。",MessageType.Warning);
                }
            }
            serializedObject.ApplyModifiedProperties();
        }
    }
}
