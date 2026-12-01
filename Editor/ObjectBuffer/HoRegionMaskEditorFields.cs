using System.Collections.Generic;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    internal static class HoRegionMaskEditorFields
    {
        internal static void Choose(SerializedProperty property, HoObjectBufferGroup mask, string label)
        {
            var labels = new List<string> { "未指定" };
            var ids = new List<string> { string.Empty };
            if (mask != null)
            {
                foreach (var entry in mask.selections)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.localId)) continue;
                    labels.Add(entry.name);
                    ids.Add(entry.localId);
                }
            }
            int current = ids.IndexOf(property.stringValue);
            if (current < 0)
            {
                current = labels.Count;
                labels.Add("选区已失效");
                ids.Add(property.stringValue);
            }
            using (new EditorGUI.DisabledScope(mask == null))
            {
                int next = EditorGUILayout.Popup(label, current, labels.ToArray());
                if (next != current) property.stringValue = ids[next];
            }
        }

        internal static void ChooseMany(SerializedProperty entries, HoObjectBufferGroup mask, string label)
        {
            for (int i = 0; i < entries.arraySize; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Choose(entries.GetArrayElementAtIndex(i), mask, label);
                    if (GUILayout.Button("移除", GUILayout.Width(48)))
                    {
                        entries.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
            if (GUILayout.Button("添加选区"))
            {
                int index = entries.arraySize++;
                entries.GetArrayElementAtIndex(index).stringValue = string.Empty;
            }
        }
    }
}
