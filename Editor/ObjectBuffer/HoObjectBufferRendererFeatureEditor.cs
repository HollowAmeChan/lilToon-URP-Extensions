using System.Collections.Generic;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.SurfaceBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.Editor;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    [CustomEditor(typeof(HoObjectBufferRendererFeature))]
    internal sealed class HoObjectBufferRendererFeatureEditor : UnityEditor.Editor
    {
        private static readonly Color RuntimeColor = new Color(0.46f, 0.64f, 0.92f);
        private static readonly Color CoverageColor = new Color(0.42f, 0.72f, 0.58f);
        private static readonly Color DeclarationColor = new Color(0.80f, 0.55f, 0.85f);
        private static readonly Color DebugColor = new Color(0.86f, 0.62f, 0.38f);
        private static readonly Color AdvancedColor = new Color(0.62f, 0.58f, 0.78f);

        private static bool showRuntime;
        private static bool showCoverage;
        private static bool showDeclaration;
        private static bool showDebug;
        private static bool showAdvanced;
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
            {
                DrawDefaultInspector();
                serializedObject.ApplyModifiedProperties();
                return;
            }

            DrawRuntime();
            DrawCoverage();
            DrawDeclaration();
            DrawDebug();
            DrawAdvanced();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRuntime()
        {
            SerializedProperty enabled = Find("enabled");
            string summary = LilUrpEditorSectionGui.BoolSummary(enabled);

            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showRuntime, "运行", summary, RuntimeColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty("enabled");
                DrawProperty("layerMask");
                DrawProperty("minRenderQueue");
                DrawProperty("maxRenderQueue");

                int partRows = HoObjectBufferRegistry.PartRowCount;
                int selections = HoACSurfaceCatalog.NamedSelectionCount;
                EditorGUILayout.LabelField("已注册", $"表面 {Mathf.Max(0, partRows - 1)} / 具名选区 {selections}", EditorStyles.miniLabel);

                if (!HoObjectBufferRegistry.SupportsStructuredBuffer)
                {
                    EditorGUILayout.HelpBox("平台不支持 StructuredBuffer（shader level < 4.5），feature 不会运行。", MessageType.Error);
                }
            }
        }

        private void DrawCoverage()
        {
            SerializedProperty sampleCount = Find("sampleCount");
            string summary = LilUrpEditorSectionGui.EnumName(sampleCount);

            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showCoverage, "覆盖率（自建 MSAA）", summary, CoverageColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty("sampleCount");
                EditorGUILayout.LabelField("层数 K 固定 4；平台可把 N 降到 2x/1x（1x 时 coverage 只有 0/1）。", EditorStyles.miniLabel);
            }
        }

        private void DrawDeclaration()
        {
            IReadOnlyList<HoAttributeCompositeConsumerDeclaration> consumers = HoAttributeCompositeConsumerRegistry.Declarations;
            string summary = HoACSurfaceCatalog.NamedSelectionCount + " 个具名选区 / " + consumers.Count + " 个屏幕消费者";
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showDeclaration, "遮罩声明", summary, DeclarationColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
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

        private void DrawDebug()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showDebug, "调试", "在 Volume", DebugColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.HelpBox(
                    "Ho Region Mask Volume 提供彩色总览、单项遮罩、屏幕查询诊断与原始身份缓冲视图。",
                    MessageType.None);
            }
        }

        private void DrawAdvanced()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showAdvanced, "高级", "时机 / Shader", AdvancedColor))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawProperty("passEvent");
                if (maskSettingsProperty != null)
                {
                    EditorGUILayout.PropertyField(maskSettingsProperty.FindPropertyRelative("enabled"),
                        new GUIContent("发布表面与屏幕查询", "提供材质表面查询和屏幕遮罩。关闭时仍可按配置生成原始身份缓冲。"));
                    EditorGUILayout.PropertyField(maskSettingsProperty.FindPropertyRelative("passEvent"),
                        new GUIContent("屏幕查询时机", "最早在身份输出之后解析。自定义 GB 或 SB 时机时，屏幕查询须安排在这些生产步骤之后。"));
                }
                DrawProperty("useFallbackMaterial");
                DrawProperty("fallbackShader");
                DrawProperty("debugShader");
                EditorGUILayout.LabelField("fallback 只覆盖不透明队列；cutout / 透明部件走 lilToon 侧 pass。", EditorStyles.miniLabel);
            }
        }

        private static void DrawSchemaTable()
        {
            EditorGUILayout.LabelField($"材质限定通道（{HoSemanticSchema.LaneCount} 条通道）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "这些通道用于需要与材质语义合成的效果。具名选区由表面查询单独发布。",
                EditorStyles.miniLabel);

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

        private void DrawProperty(string relativeName, bool includeChildren = false)
        {
            SerializedProperty property = settingsProperty.FindPropertyRelative(relativeName);
            if (property != null)
            {
                EditorGUILayout.PropertyField(property, includeChildren);
            }
        }

        private SerializedProperty Find(string relativeName)
        {
            return settingsProperty?.FindPropertyRelative(relativeName);
        }
    }
}
