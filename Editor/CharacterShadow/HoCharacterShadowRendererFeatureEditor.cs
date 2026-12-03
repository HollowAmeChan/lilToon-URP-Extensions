using lilToon.URP.Extensions.CharacterShadow;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.CharacterShadow
{
    [CustomEditor(typeof(HoCharacterShadowRendererFeature))]
    public sealed class HoCharacterShadowRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showAtlas = true;
        private bool showReceivers;
        private bool showResources;
        private bool showStatus;
        private SerializedProperty settings;

        private void OnEnable()
        {
            settings = serializedObject.FindProperty("settings");
            SerializedProperty shader = settings?.FindPropertyRelative("debugShader");
            if (shader != null && shader.objectReferenceValue == null)
            {
                shader.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(
                    "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/CharacterShadow/Shaders/HoCharacterShadowDebug.shader");
                serializedObject.ApplyModifiedProperties();
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (settings == null)
                return;

            if (HoVolumeEditorGUI.Section(ref showAtlas, "图集默认值", "接收域由角色组件声明，逐相机启用与调试在 Ho CharacterShadow Volume。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw("resolution", "单角色分辨率");
                    Draw("softnessRadius", "阴影软边（米）");
                    Draw("maxCharacters", "接收域上限");
                    Draw("maxAtlasSize", "图集边长上限");
                    Draw("depthBias", "深度偏移");
                    Draw("normalBias", "法线偏移");
                }

            if (HoVolumeEditorGUI.Section(ref showResources, "着色资源"))
                using (new EditorGUI.IndentLevelScope())
                    Draw("debugShader", "调试着色器");

            if (HoVolumeEditorGUI.Section(ref showReceivers, "接收域", "查看场景声明和图集分配。"))
                using (new EditorGUI.IndentLevelScope())
                    DrawReceivers();

            if (HoVolumeEditorGUI.Section(ref showStatus, "运行状态"))
                using (new EditorGUI.IndentLevelScope())
                {
                    string status = HoCharacterShadowRendererFeature.LastCullStatus;
                    EditorGUILayout.LabelField(new GUIContent("最近一次入队", "noSlices 表示无有效接收域。lists 显示已创建的剔除列表数。"),
                        new GUIContent(string.IsNullOrEmpty(status) ? "暂无帧" : status));
                }

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawReceivers()
        {
            var subjects = Object.FindObjectsByType<HoCharacterShadow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int allocated = 0;
            foreach (HoCharacterShadow subject in subjects)
                if (subject.atlasSlice >= 0)
                    allocated++;

            EditorGUILayout.LabelField(new GUIContent("已声明接收域", "在角色根节点添加 Character Shadow，并指定 Region Mask Group。"),
                new GUIContent(subjects.Length.ToString()));
            EditorGUILayout.LabelField("已分配图块", $"{allocated} / {GetTileCapacity()}");
            foreach (HoCharacterShadow subject in subjects)
            {
                string group = subject.objectGroup != null ? "组 " + subject.objectGroup.groupId : "未指定组";
                string tile = subject.atlasSlice >= 0 ? "图块 " + subject.atlasSlice : "未分配";
                EditorGUILayout.LabelField(subject.name + " · " + group,
                    $"{tile} / {subject.size.x:0.00}×{subject.size.y:0.00}×{subject.size.z:0.00} / {subject.status}");
            }
        }

        private int GetTileCapacity()
        {
            int resolution = settings.FindPropertyRelative("resolution").intValue;
            int atlasSize = Mathf.Min(settings.FindPropertyRelative("maxAtlasSize").intValue, SystemInfo.maxTextureSize);
            int columns = Mathf.Max(1, atlasSize / Mathf.Max(1, resolution));
            return Mathf.Min(settings.FindPropertyRelative("maxCharacters").intValue, columns * columns);
        }

        private void Draw(string name, string label)
        {
            var property = settings.FindPropertyRelative(name);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }
    }
}
