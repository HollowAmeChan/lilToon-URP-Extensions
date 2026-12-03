using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.Editor.PostProcessing;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    [CustomEditor(typeof(HoObjectBufferGroup)), CanEditMultipleObjects]
    internal sealed class HoObjectBufferGroupEditor : UnityEditor.Editor
    {
        private const float ListWidth = 128f;
        private const float RowHeight = 19f;
        private const float MinSplitWidth = 320f;
        private const float ColumnGap = 6f;
        private const float DetailLabelWidth = 84f;
        private static readonly Color Accent = new(.35f, .65f, 1f, .85f);
        private static GUIStyle rowStyle;
        private SerializedProperty selections;
        private SerializedProperty explicitScope;
        private SerializedProperty surfaceScope;
        private SerializedProperty includeSurfaceChildren;
        private SerializedProperty surfaceColor;
        private int selectedIndex;
        private int draggingIndex = -1;
        private bool showSurfaceScope;
        private string validationMessage;

        private void OnEnable()
        {
            selections = serializedObject.FindProperty("selections");
            explicitScope = serializedObject.FindProperty("useExplicitSurfaceScope");
            surfaceScope = serializedObject.FindProperty("surfaceScope");
            includeSurfaceChildren = serializedObject.FindProperty("includeSurfaceChildren");
            surfaceColor = serializedObject.FindProperty("surfaceDebugColor");
        }

        public override void OnInspectorGUI()
        {
            rowStyle ??= new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Ellipsis
            };
            serializedObject.Update();
            validationMessage = null;
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.IntField(new GUIContent("组 ID", "当前表面组的自动分配编号。"), ((HoObjectBufferGroup)target).groupId);

            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.LabelField("选区请单独编辑。", EditorStyles.miniLabel);
            }
            else if (EditorGUIUtility.currentViewWidth >= MinSplitWidth)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawSelectionList(ListWidth);
                    GUILayout.Space(ColumnGap);
                    using (new EditorGUILayout.VerticalScope()) DrawSelectionDetails();
                }
            }
            else
            {
                DrawSelectionList(Mathf.Max(ListWidth, EditorGUIUtility.currentViewWidth - 36f));
                EditorGUILayout.Space(4f);
                DrawSelectionDetails();
            }

            DrawSurfaceScope();
            if (serializedObject.ApplyModifiedProperties())
            {
                HoObjectBufferGroup.RefreshLoadedScenes();
                Repaint();
            }
            DrawDiagnostics();
        }

        private void DrawSelectionList(float width)
        {
            selectedIndex = Mathf.Clamp(selectedIndex, 0, Mathf.Max(0, selections.arraySize - 1));
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(width)))
            {
                Rect header = EditorGUILayout.GetControlRect(false, RowHeight, GUILayout.Width(width));
                EditorGUI.LabelField(new Rect(header.x, header.y, header.width - 38f, header.height),
                    new GUIContent($"选区（{selections.arraySize}）", "选择后在右侧编辑，拖动行可排序。"), EditorStyles.miniBoldLabel);
                Rect add = new(header.xMax - 36f, header.y, 18f, header.height);
                Rect remove = new(header.xMax - 18f, header.y, 18f, header.height);
                if (EffectBrowserView.DrawChromeLessButton(add, new GUIContent("+", "添加具名选区。"))) AddSelection();
                if (EffectBrowserView.DrawChromeLessButton(remove, new GUIContent("−", "删除当前选区。"), selections.arraySize > 0))
                    RemoveSelection();

                int count = selections.arraySize;
                Rect area = GUILayoutUtility.GetRect(width, Mathf.Max(RowHeight, count * RowHeight),
                    GUILayout.Width(width), GUILayout.Height(Mathf.Max(RowHeight, count * RowHeight)));
                float left = 0f;
                EditorGUI.DrawRect(new Rect(left, header.yMax, area.xMax - left, area.yMax - header.yMax),
                    new Color(0, 0, 0, .1f));
                if (count == 0)
                    GUI.Label(area, "尚无选区", EditorStyles.centeredGreyMiniLabel);
                for (int index = 0; index < count; index++)
                {
                    var entry = selections.GetArrayElementAtIndex(index);
                    Rect row = new(area.x, area.y + index * RowHeight, area.width, RowHeight - 1f);
                    Rect hit = new(left, row.y, row.xMax - left, row.height);
                    var name = entry.FindPropertyRelative("name").stringValue;
                    var members = entry.FindPropertyRelative("renderers");
                    var color = entry.FindPropertyRelative("displayColor").colorValue;
                    PaintRow(hit, color, index == selectedIndex);
                    GUI.Label(new Rect(row.x + 3f, row.y, row.width - 30f, row.height),
                        new GUIContent(string.IsNullOrWhiteSpace(name) ? "（空名字）" : name,
                            "拖入 GameObject 或 Renderer，加入此选区。"), rowStyle);
                    EditorGUI.LabelField(new Rect(row.xMax - 25f, row.y, 23f, row.height),
                        members.arraySize.ToString(), EditorStyles.centeredGreyMiniLabel);
                    if (HandleDrop(hit, members)) selectedIndex = index;
                    HandleSelectionInput(hit, index);
                }
                if (Event.current.type == EventType.MouseUp)
                    draggingIndex = -1;
            }
        }

        private void HandleSelectionInput(Rect row, int index)
        {
            var current = Event.current;
            if (!row.Contains(current.mousePosition)) return;
            if (current.type == EventType.MouseDown && current.button == 0)
            {
                selectedIndex = index;
                draggingIndex = index;
                GUI.FocusControl(null);
                current.Use();
                Repaint();
            }
            else if (current.type == EventType.MouseDrag && draggingIndex >= 0 && draggingIndex != index)
            {
                selections.MoveArrayElement(draggingIndex, index);
                draggingIndex = selectedIndex = index;
                current.Use();
                Repaint();
            }
        }

        private void DrawSelectionDetails()
        {
            if (selections.arraySize == 0) return;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, selections.arraySize - 1);
            var entry = selections.GetArrayElementAtIndex(selectedIndex);
            var name = entry.FindPropertyRelative("name");
            var color = entry.FindPropertyRelative("displayColor");
            var members = entry.FindPropertyRelative("renderers");
            float previousWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = DetailLabelWidth;
            try
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    Rect header = EditorGUILayout.GetControlRect(false, RowHeight);
                    PaintRow(header, color.colorValue, true);
                    GUI.Label(new Rect(header.x + 6f, header.y, header.width - 8f, header.height),
                        new GUIContent(string.IsNullOrWhiteSpace(name.stringValue) ? "（空名字）" : name.stringValue,
                            "同一表面可以加入多个选区。"), rowStyle);
                    HandleDrop(header, members);
                    EditorGUILayout.PropertyField(name, new GUIContent("选区名称"));
                    EditorGUILayout.PropertyField(entry.FindPropertyRelative("sharedName"),
                        new GUIContent("共享名称", "留空仅在此组件内使用。同名共享选区可供场景级效果合并查询。"));
                    EditorGUILayout.PropertyField(color, new GUIContent("显示色", "面板行与选区调试使用的颜色。"));
                    EditorGUILayout.PropertyField(entry.FindPropertyRelative("includeChildren"),
                        new GUIContent("展开子级", "把父物体加入成员后，包含其下的已登记 Renderer。"));
                    DrawMembers(members, "选区成员");
                }
            }
            finally { EditorGUIUtility.labelWidth = previousWidth; }
        }

        private void DrawSurfaceScope()
        {
            EditorGUILayout.Space(4f);
            showSurfaceScope = EditorGUILayout.Foldout(showSurfaceScope,
                new GUIContent("表面登记", "默认登记本物体及子级表面。具名选区只引用已登记的表面。"), true);
            if (!showSurfaceScope) return;
            EditorGUILayout.PropertyField(explicitScope, new GUIContent("手动指定范围"));
            if (explicitScope.boolValue || explicitScope.hasMultipleDifferentValues)
                DrawMembers(surfaceScope, "登记范围");
            EditorGUILayout.PropertyField(includeSurfaceChildren,
                new GUIContent("登记子级表面", "登记范围使用父物体时，开启后才会登记其子级 Renderer。关闭后仅登记范围对象自身的 Renderer；选区的“展开子级”不会代替表面登记。"));
            EditorGUILayout.PropertyField(surfaceColor, new GUIContent("显示色"));
        }

        private void DrawMembers(SerializedProperty property, string title)
        {
            Rect header = EditorGUILayout.GetControlRect(false, 18f);
            GUI.Label(new Rect(header.x, header.y, header.width - 66f, header.height),
                new GUIContent($"{title}（{property.arraySize}）", "拖入父物体，并启用对应的子级选项，可一次指定整组。"), EditorStyles.miniBoldLabel);
            if (GUI.Button(new Rect(header.xMax - 64f, header.y, 64f, header.height), "添加对象", EditorStyles.miniButton))
            {
                int index = property.arraySize;
                property.InsertArrayElementAtIndex(index);
                property.GetArrayElementAtIndex(index).objectReferenceValue = null;
            }
            HandleDrop(header, property);
            for (int index = 0; index < property.arraySize; index++)
            {
                var element = property.GetArrayElementAtIndex(index);
                Rect row = EditorGUILayout.GetControlRect(false, 20f);
                Rect field = new(row.x, row.y + 1f, Mathf.Max(0f, row.width - 24f), EditorGUIUtility.singleLineHeight);
                EditorGUI.BeginProperty(field, GUIContent.none, element);
                bool previousMixed = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = element.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                var value = EditorGUI.ObjectField(field, element.objectReferenceValue, typeof(Object), true);
                if (EditorGUI.EndChangeCheck()) SetMember(property, index, value);
                EditorGUI.showMixedValue = previousMixed;
                EditorGUI.EndProperty();
                if (GUI.Button(new Rect(row.xMax - 20f, row.y + 1f, 20f, EditorGUIUtility.singleLineHeight), "−", EditorStyles.miniButton))
                {
                    DeleteArrayElement(property, index);
                    index--;
                }
            }
            Rect zone = EditorGUILayout.GetControlRect(false, property.arraySize == 0 ? 22f : 8f);
            EditorGUI.DrawRect(zone, new Color(0, 0, 0, .1f));
            if (property.arraySize == 0)
                GUI.Label(new Rect(zone.x + 4f, zone.y, zone.width - 8f, zone.height),
                    "拖入 GameObject / Renderer", EditorStyles.miniLabel);
            HandleDrop(zone, property);
        }

        private void SetMember(SerializedProperty property, int index, Object value)
        {
            Object normalized = NormalizeObject(value);
            if (value != null && normalized == null)
                validationMessage = "成员接受 GameObject 或 Renderer。";
            else if (normalized != null && ContainsReference(property, normalized, index))
                validationMessage = "该对象已在此列表中。";
            else
                property.GetArrayElementAtIndex(index).objectReferenceValue = normalized;
        }

        private bool HandleDrop(Rect rect, SerializedProperty property)
        {
            var current = Event.current;
            if (!rect.Contains(current.mousePosition) ||
                (current.type != EventType.DragUpdated && current.type != EventType.DragPerform))
                return false;
            bool allowed = Array.Exists(DragAndDrop.objectReferences, value => NormalizeObject(value) != null);
            DragAndDrop.visualMode = allowed ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            bool changed = false;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                changed = AddDroppedObjects(property, DragAndDrop.objectReferences);
            }
            current.Use();
            return changed;
        }

        private bool AddDroppedObjects(SerializedProperty property, Object[] values)
        {
            bool changed = false;
            foreach (var value in values)
            {
                Object normalized = NormalizeObject(value);
                if (normalized == null || ContainsReference(property, normalized, -1)) continue;
                int index = property.arraySize;
                property.InsertArrayElementAtIndex(index);
                property.GetArrayElementAtIndex(index).objectReferenceValue = normalized;
                changed = true;
            }
            return changed;
        }

        private static Object NormalizeObject(Object value)
        {
            if (value is Transform transform) return transform.gameObject;
            return value is GameObject or Renderer ? value : null;
        }

        private static bool ContainsReference(SerializedProperty property, Object value, int skip)
        {
            for (int index = 0; index < property.arraySize; index++)
                if (index != skip && property.GetArrayElementAtIndex(index).objectReferenceValue == value)
                    return true;
            return false;
        }

        private void AddSelection()
        {
            int index = selections.arraySize;
            var names = new HashSet<string>();
            for (int existing = 0; existing < index; existing++)
                names.Add(selections.GetArrayElementAtIndex(existing).FindPropertyRelative("name").stringValue);
            int number = index + 1;
            while (names.Contains($"选区 {number}")) number++;
            selections.InsertArrayElementAtIndex(index);
            var entry = selections.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("name").stringValue = $"选区 {number}";
            entry.FindPropertyRelative("localId").stringValue = Guid.NewGuid().ToString("N");
            entry.FindPropertyRelative("sharedName").stringValue = string.Empty;
            entry.FindPropertyRelative("displayColor").colorValue = CreateUnusedDisplayColor(index);
            entry.FindPropertyRelative("includeChildren").boolValue = true;
            entry.FindPropertyRelative("renderers").ClearArray();
            selectedIndex = index;
            GUI.FocusControl(null);
        }

        private void RemoveSelection()
        {
            DeleteArrayElement(selections, selectedIndex);
            selectedIndex = Mathf.Max(0, selectedIndex - 1);
            draggingIndex = -1;
            GUI.FocusControl(null);
        }

        private Color CreateUnusedDisplayColor(int skip)
        {
            Color candidate = Color.white;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                candidate = Color.HSVToRGB(Mathf.Repeat(.56f + (skip + attempt) * .618034f, 1f), .55f, .95f);
                bool used = false;
                for (int index = 0; index < selections.arraySize; index++)
                {
                    if (index == skip) continue;
                    Color existing = selections.GetArrayElementAtIndex(index).FindPropertyRelative("displayColor").colorValue;
                    if (Mathf.Abs(existing.r - candidate.r) + Mathf.Abs(existing.g - candidate.g) + Mathf.Abs(existing.b - candidate.b) < .35f)
                    {
                        used = true;
                        break;
                    }
                }
                if (!used) break;
            }
            return candidate;
        }

        private static void DeleteArrayElement(SerializedProperty property, int index)
        {
            if (index < 0 || index >= property.arraySize) return;
            int count = property.arraySize;
            property.DeleteArrayElementAtIndex(index);
            if (property.arraySize == count) property.DeleteArrayElementAtIndex(index);
        }

        private static void PaintRow(Rect rect, Color color, bool selected)
        {
            Color neutral = EditorGUIUtility.isProSkin ? new Color(.16f, .17f, .18f, 1f) : new Color(.93f, .93f, .93f, 1f);
            float blend = selected ? .52f : .34f;
            if (rect.Contains(Event.current.mousePosition)) blend += .08f;
            Color background = Color.Lerp(neutral, color, blend);
            background.a = 1f;
            EditorGUI.DrawRect(rect, background);
            if (selected) EditorGUI.DrawRect(new Rect(rect.x, rect.y, 2f, rect.height), Accent);
        }

        private void DrawDiagnostics()
        {
            if (!string.IsNullOrEmpty(validationMessage))
                EditorGUILayout.HelpBox(validationMessage, MessageType.Warning);
            foreach (var inspected in targets)
            {
                if (inspected is not HoObjectBufferGroup group || !HasEmptyDirectSurfaceScope(group)) continue;
                EditorGUILayout.HelpBox("登记范围自身没有网格表面。使用父物体时请开启“表面登记 → 登记子级表面”，否则选区与阴影接收均为空。", MessageType.Warning);
                break;
            }
            var conflicts = new List<string>();
            int count = 0;
            foreach (var conflict in HoObjectBufferGroup.GetConflicts())
            {
                if (!conflict.Involves((HoObjectBufferGroup)target)) continue;
                count++;
                if (conflicts.Count < 5) conflicts.Add(conflict.Describe());
            }
            if (count > 0)
                EditorGUILayout.HelpBox($"表面范围重叠（{count}）\n" + string.Join("\n", conflicts), MessageType.Warning);
        }

        private static bool HasEmptyDirectSurfaceScope(HoObjectBufferGroup group)
        {
            if (group == null || group.includeSurfaceChildren) return false;
            var scope = group.useExplicitSurfaceScope ? group.surfaceScope : new Object[] { group.gameObject };
            if (scope == null) return false;
            bool hasGameObject = false;
            foreach (var value in scope)
            {
                if (value is MeshRenderer or SkinnedMeshRenderer) return false;
                if (value is not GameObject gameObject) continue;
                hasGameObject = true;
                if (gameObject.TryGetComponent<Renderer>(out var renderer) && renderer is MeshRenderer or SkinnedMeshRenderer)
                    return false;
            }
            return hasGameObject;
        }
    }
}
