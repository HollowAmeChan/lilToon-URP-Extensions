using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryData;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.GeometryData
{
    [CustomEditor(typeof(HoGeometryDataRendererFeature))]
    internal sealed class HoGeometryDataRendererFeatureEditor : UnityEditor.Editor
    {
        private SerializedProperty settings;
        private bool showRuntime, showSources, showOutlines, showTensions;
        private double refreshAt;
        private HoGeometryDataOutlineCorrection[] outlines = new HoGeometryDataOutlineCorrection[0];
        private HoGeometryDataTension[] tensions = new HoGeometryDataTension[0];
        private void OnEnable() => settings = serializedObject.FindProperty("settings");
        public override bool RequiresConstantRepaint() => true;
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (settings == null) { DrawDefaultInspector(); return; }
            RefreshSources();
            var feature = (HoGeometryDataRendererFeature)target;
            EditorGUILayout.HelpBox("GD 发布描边修正与 Tension 的逐顶点数据。调试在 Volume 的 Ho-GeometryData 中。", MessageType.Info);
            EditorGUILayout.LabelField("已载入数据源", $"描边 {outlines.Length} / Tension {tensions.Length}");
            if (LilUrpEditorSectionGui.DrawSectionHeader(ref showRuntime, "运行", LilUrpEditorSectionGui.BoolSummary(Find("enabled")), new Color(0.46f, 0.64f, 0.92f)))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    Draw("enabled");
                    using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("最近执行相机", feature.LastCamera, typeof(Camera), true);
                    EditorGUILayout.LabelField("最近安排帧", feature.LastScheduledFrame < 0 ? "尚未执行" : feature.LastScheduledFrame.ToString());
                    EditorGUILayout.LabelField("描边已发布", $"{HoOutlineDataRegistry.PublishedSourceCount} 来源 / {HoOutlineDataRegistry.PublishedVertexCount} 顶点");
                    EditorGUILayout.LabelField("Tesion 最近有效样本", $"{HoTensionDataRegistry.ValidSourceCount} / {HoTensionDataRegistry.BoundSourceCount} 来源，{HoTensionDataRegistry.PublishedVertexCount} 顶点");
                    EditorGUILayout.HelpBox("生产固定在绘制前；数据统计属于已载入场景的共享资源。选择 Feature 资产不会触发准备、GPU 读取或改材质。", MessageType.None);
                }
            }
            if (LilUrpEditorSectionGui.DrawSectionHeader(ref showSources, "数据源", "只读状态 / 定位组件", new Color(0.62f, 0.58f, 0.78f)))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    if (outlines.Length + tensions.Length == 0)
                        EditorGUILayout.HelpBox("先在对象上添加 HoGeometryDataOutlineCorrection 或 HoGeometryDataTension。", MessageType.Info);
                    showOutlines = EditorGUILayout.Foldout(showOutlines, $"描边修正 ({outlines.Length})", true);
                    if (showOutlines) foreach (var p in outlines)
                    {
                        if (p == null) continue;
                        SourceLink(p);
                        string state = !p.isActiveAndEnabled ? "停用" : HoOutlineDataRegistry.IsPublished(p) ? "已发布" : p.HasData ? "已准备 / 待发布" : "未准备或缓存失效";
                        EditorGUILayout.LabelField($"{state} / {HoOutlineDataRegistry.GetPublishedRendererCount(p)} / {p.TargetCount} Renderer");
                    }
                    showTensions = EditorGUILayout.Foldout(showTensions, $"Tesion ({tensions.Length})", true);
                    if (showTensions) foreach (var p in tensions)
                    {
                        if (p == null) continue;
                        SourceLink(p);
                        string state = !p.isActiveAndEnabled ? "停用" : HoTensionDataRegistry.IsValid(p) ? "有有效样本" : p.HasData ? "参考已准备 / 当前来源未有效" : "未准备或缓存失效";
                        EditorGUILayout.LabelField($"{state} / GD 槽 {Slot(p.targetRenderer)}");
                        EditorGUILayout.LabelField($"顶点 {p.VertexCount} / 面 {p.TriangleCount} / 参考版本 {p.ReferenceVersion}");
                        EditorGUILayout.LabelField($"最近生产帧 {p.LastProducedFrame} / 累计生产 {p.ProductionCount}");
                        EditorGUILayout.HelpBox(p.Status, MessageType.None);
                    }
                }
            }
            if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
        }
        private static uint Slot(Renderer renderer) => HoGeometryRendererBinding.GetManagedValue(renderer) >> 16;
        private static void SourceLink(Component source)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(source, source.GetType(), true);
                if (GUILayout.Button("定位", GUILayout.Width(44))) { Selection.activeObject = source; EditorGUIUtility.PingObject(source.gameObject); }
            }
        }
        private void RefreshSources()
        {
            if (EditorApplication.timeSinceStartup < refreshAt) return;
            refreshAt = EditorApplication.timeSinceStartup + 0.5;
            outlines = SceneSources<HoGeometryDataOutlineCorrection>(); tensions = SceneSources<HoGeometryDataTension>();
        }
        private static T[] SceneSources<T>() where T : Component
        {
            var scene = new List<T>();
            foreach (var item in Resources.FindObjectsOfTypeAll<T>())
                if (item != null && item.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(item)) scene.Add(item);
            return scene.ToArray();
        }
        private SerializedProperty Find(string name) => settings.FindPropertyRelative(name);
        private void Draw(string name) => EditorGUILayout.PropertyField(Find(name));
    }
}
