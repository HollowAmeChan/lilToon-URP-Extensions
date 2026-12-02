using System.Collections.Generic;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.Editor.ObjectBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.CharacterSpecialization
{
    [CustomEditor(typeof(HoCharacterRimLight)), CanEditMultipleObjects]
    public sealed class HoCharacterRimLightEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("color"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("intensity"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("width"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("softness"));
            var region = serializedObject.FindProperty("receiverRegion");
            var kind = region.FindPropertyRelative("kind");
            var name = region.FindPropertyRelative("name");
            EditorGUILayout.PropertyField(kind, new GUIContent("接收选区来源"));
            if (!kind.hasMultipleDifferentValues)
            {
                if (kind.intValue == (int)HoCharacterRimRegionKind.LocalSelection)
                    HoRegionMaskEditorFields.Choose(region.FindPropertyRelative("localId"), ((HoCharacterRimLight)target).OwnerGroup, "接收选区");
                else
                {
                    var names = new List<string> { "未指定" };
                    names.AddRange(HoACSurfaceCatalog.SharedSelectionNames);
                    int current = string.IsNullOrEmpty(name.stringValue) ? 0 : names.IndexOf(name.stringValue, 1);
                    if (current < 0)
                    {
                        current = names.Count;
                        names.Add("选区已失效（" + name.stringValue + "）");
                    }
                    EditorGUI.BeginChangeCheck();
                    int next = EditorGUILayout.Popup("共享选区", current, names.ToArray());
                    if (EditorGUI.EndChangeCheck()) name.stringValue = next == 0 ? string.Empty : names[next];
                }
            }
            var castShadows = serializedObject.FindProperty("castShadows");
            EditorGUILayout.PropertyField(castShadows);
            using (new EditorGUI.DisabledScope(!castShadows.hasMultipleDifferentValues && !castShadows.boolValue))
            {
                HoRegionMaskEditorFields.Choose(serializedObject.FindProperty("casterSelectionId"), ((HoCharacterRimLight)target).OwnerGroup, "投射选区");
                EditorGUILayout.PropertyField(serializedObject.FindProperty("shadowStrength"));
            }
            serializedObject.ApplyModifiedProperties();

            if (targets.Length == 1)
            {
                var source = (HoCharacterRimLight)target;
                var owner = source.OwnerGroup;
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField("所属区域遮罩", owner, typeof(HoObjectBufferGroup), true);
                    EditorGUILayout.Vector3Field(new GUIContent("指向光源（世界）", "表面朝向光源的方向，为 Transform 蓝色轴的反方向。"), source.Direction);
                }
                if (owner == null)
                    EditorGUILayout.HelpBox("将边光放到区域遮罩的子层级。", MessageType.Warning);
                else if (!owner.isActiveAndEnabled)
                    EditorGUILayout.HelpBox("所属区域遮罩已停用。", MessageType.Warning);
                else EditorGUILayout.HelpBox(source.Status, MessageType.Info);
                var unityLight = source.GetComponent<Light>();
                if (unityLight != null && unityLight.enabled)
                    EditorGUILayout.HelpBox("此对象上的 Unity Light 仍参与普通照明；专用 Rim 只使用 Transform。以空物体创建，或关闭该 Unity Light。", MessageType.Warning);
            }
        }

        [DrawGizmo(GizmoType.Selected)]
        private static void DrawDirection(HoCharacterRimLight source, GizmoType type)
        {
            Color color = source.color;
            if (float.IsNaN(color.r) || float.IsInfinity(color.r) || float.IsNaN(color.g) || float.IsInfinity(color.g)
                || float.IsNaN(color.b) || float.IsInfinity(color.b) || color.maxColorComponent < .0001f) color = Color.yellow;
            float maximum = Mathf.Max(.0001f, color.maxColorComponent);
            Color previous = Gizmos.color;
            try
            {
                Gizmos.color = new Color(Mathf.Clamp01(color.r / maximum), Mathf.Clamp01(color.g / maximum),
                    Mathf.Clamp01(color.b / maximum), source.isActiveAndEnabled ? 1 : .35f);
                Vector3 origin = source.transform.position;
                Vector3 direction = source.transform.forward;
                Vector3 tip = origin + direction * .35f;
                Gizmos.DrawWireSphere(origin, .025f);
                Gizmos.DrawLine(origin, tip);
                Gizmos.DrawLine(tip, tip - direction * .07f + source.transform.up * .035f);
                Gizmos.DrawLine(tip, tip - direction * .07f - source.transform.up * .035f);
            }
            finally { Gizmos.color = previous; }
        }

        [MenuItem("GameObject/Rendering/Ho Character Rim Light", false, 30)]
        private static void Create(MenuCommand command)
        {
            var created = new GameObject("Rim Light", typeof(HoCharacterRimLight));
            GameObjectUtility.SetParentAndAlign(created, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(created, "Create Character Rim Light");
            Selection.activeGameObject = created;
        }
    }
}
