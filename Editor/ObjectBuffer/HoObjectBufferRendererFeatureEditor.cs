using System.Collections.Generic;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    [CustomEditor(typeof(HoObjectBufferRendererFeature))]
    internal sealed class HoObjectBufferRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showDrawing = true;
        private bool showDeclaration;
        private bool showAdvanced;
        private SerializedProperty settingsProperty;
        private SerializedProperty maskSettingsProperty;

        private void OnEnable()
        {
            settingsProperty = serializedObject.FindProperty("settings");
            maskSettingsProperty = serializedObject.FindProperty("maskSettings");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            if (settingsProperty == null)
                return;

            DrawDrawing();
            DrawDeclaration();
            DrawAdvanced();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDrawing()
        {
            if (!HoVolumeEditorGUI.Section(ref showDrawing, "覆盖率绘制", "在 Ho Region Mask Volume 设置相机启用与调试。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty("layerMask", "层遮罩");
                DrawProperty("minRenderQueue", "最低渲染队列");
                DrawProperty("maxRenderQueue", "最高渲染队列");
                DrawProperty("sampleCount", "覆盖率采样数", "独立于相机 MSAA。目标平台可降低实际采样数。");

                if (!HoObjectBufferRegistry.SupportsStructuredBuffer)
                {
                    EditorGUILayout.HelpBox("Region Mask 需要 Shader Model 4.5 的 StructuredBuffer。", MessageType.Error);
                }
            }
        }

        private void DrawDeclaration()
        {
            if (!HoVolumeEditorGUI.Section(ref showDeclaration, "遮罩声明", "查看材质限定通道、具名选区和最近的相机请求。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                int partRows = HoObjectBufferRegistry.PartRowCount;
                int selections = HoACSurfaceCatalog.NamedSelectionCount;
                EditorGUILayout.LabelField("已注册", $"表面 {Mathf.Max(0, partRows - 1)} / 具名选区 {selections}");
                DrawSchemaTable();
                DrawConsumerTable();
                HoAttributeCompositeDemandSnapshot demand = HoAttributeCompositeConsumerRegistry.LastSnapshot;
                if (demand != null)
                {
                    EditorGUILayout.LabelField("最近需求快照", demand.CameraName + " / #" + demand.RenderSequence + " / frame " + demand.Frame);
                    EditorGUILayout.LabelField("请求资源", demand.Resources + " / lanes 0x" + demand.LaneMask.ToString("X2"));
                    HoAttributeCompositeProductionSnapshot production = HoAttributeCompositeProductionDiagnostics.LastSnapshot;
                    if (production != null && production.Demand.RenderSequence == demand.RenderSequence)
                    {
                        EditorGUILayout.LabelField("遮罩纹理", "Selection " + production.SelectionTextures + " / lane " + production.LegacySemanticTextures +
                            " / W,V,status " + production.CorrelatedStatisticTextures + " / MS捕获 " + production.CorrelatedCaptureTextures);
                        EditorGUILayout.LabelField("描边继承",production.OutlineInheritanceStatus + " / visual identity " + production.VisualIdentityTextures);
                    }
                }
                EditorGUILayout.LabelField("语义精度", HoRegionMaskSemanticPrecisionDiagnostics.Status);
                if (HoRegionMaskSemanticPrecisionDiagnostics.Frame >= 0)
                    EditorGUILayout.LabelField("最近相机与采样", HoRegionMaskSemanticPrecisionDiagnostics.CameraName + " / " +
                        (HoRegionMaskSemanticPrecisionDiagnostics.Samples > 0 ? HoRegionMaskSemanticPrecisionDiagnostics.Samples + "x" : "—"));
            }
        }

        private void DrawAdvanced()
        {
            if (!HoVolumeEditorGUI.Section(ref showAdvanced, "高级", "查询时机和用于回退的着色资源。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                DrawProperty("passEvent", "覆盖率绘制时机");
                if (maskSettingsProperty != null)
                {
                    EditorGUILayout.PropertyField(maskSettingsProperty.FindPropertyRelative("passEvent"),
                        new GUIContent("屏幕查询时机", "须排在 Geometry Buffer 和身份输出之后。"));
                }
                DrawProperty("useFallbackMaterial", "使用回退材质", "为采用不透明渲染队列的表面提供身份绘制回退。");
                DrawProperty("fallbackShader", "回退着色器");
                DrawProperty("debugShader", "调试着色器");
            }
        }

        private static void DrawSchemaTable()
        {
            EditorGUILayout.LabelField(new GUIContent($"材质限定通道（{HoSemanticSchema.LaneCount}）",
                "当效果需要材质语义时使用这些通道。"), EditorStyles.boldLabel);

            IReadOnlyList<HoSemanticEntry> declarations = HoSemanticSchema.Declarations;
            for (int i = 0; i < declarations.Count; i++)
            {
                HoSemanticEntry entry = declarations[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect swatch = GUILayoutUtility.GetRect(12.0f, 12.0f, GUILayout.Width(12.0f));
                    EditorGUI.DrawRect(swatch, entry.debugColor);
                    EditorGUILayout.LabelField(
                        $"lane {entry.laneIndex} · {entry.displayName}（{entry.name}）",
                        EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.LabelField(
                        $"ID {entry.semanticId} · {entry.sourceMode}",
                        EditorStyles.miniLabel,
                        GUILayout.Width(200.0f));
                }
            }

            string problem = HoSemanticSchema.DescribeValidation();
            if (!string.IsNullOrEmpty(problem))
            {
                EditorGUILayout.HelpBox(problem, MessageType.Error);
            }
        }

        private static void DrawConsumerTable()
        {
            EditorGUILayout.Space(4.0f);
            IReadOnlyList<HoAttributeCompositeConsumerDeclaration> declarations = HoAttributeCompositeConsumerRegistry.Declarations;
            EditorGUILayout.LabelField($"消费者登记（{declarations.Count} 个）", EditorStyles.boldLabel);
            if (declarations.Count == 0)
            {
                EditorGUILayout.LabelField("当前没有屏幕资源请求。", EditorStyles.miniLabel);
                return;
            }

            for (int i = 0; i < declarations.Count; i++)
            {
                HoAttributeCompositeConsumerDeclaration declaration = declarations[i];
                string[] unresolved = declaration.UnresolvedNames;
                string[] names = declaration.Names;
                string identity = declaration.OwnerId != 0 ? " #" + declaration.OwnerId : "（全局）";
                string detail = names.Length > 0 ? string.Join(", ", names) : declaration.Resources.ToString();
                string line = $"{declaration.Consumer}{identity}：{detail}";
                if (unresolved.Length > 0 || declaration.InvalidQueryCount > 0)
                {
                    EditorGUILayout.HelpBox($"{line}\n解析不到：{string.Join(", ", unresolved)} / 无效查询 {declaration.InvalidQueryCount}", MessageType.Warning);
                }
                else
                {
                    EditorGUILayout.LabelField(line, EditorStyles.miniLabel);
                }
            }
        }

        private void DrawProperty(string relativeName, string label, string tooltip = null)
        {
            SerializedProperty property = settingsProperty.FindPropertyRelative(relativeName);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip));
        }
    }
}
