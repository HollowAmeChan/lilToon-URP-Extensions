using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.ObjectBuffer
{
    [CustomEditor(typeof(HoObjectBufferVolume))]
    internal sealed class HoObjectBufferVolumeEditor : HoVolumeComponentEditor
    {
        private static bool showIdentityDebug;
        private static bool showDebug;
        private static bool showTechnical;
        private static int diagnosticFamily;

        private SerializedDataParameter enable;
        private SerializedDataParameter publishQueries;
        private SerializedDataParameter identityDebugMode;
        private SerializedDataParameter identityDebugInSceneView;
        private SerializedDataParameter identityDebugInGameView;
        private SerializedDataParameter debugMode;
        private SerializedDataParameter debugSemanticName;
        private SerializedDataParameter debugSelectionName, debugGroupId;
        private SerializedDataParameter debugCategory, debugTarget;
        private SerializedDataParameter debugInSceneView;
        private SerializedDataParameter debugInGameView;

        public override void OnEnable()
        {
            var fetcher = new PropertyFetcher<HoObjectBufferVolume>(serializedObject);
            enable = Unpack(fetcher.Find(x => x.enable));
            publishQueries = Unpack(fetcher.Find(x => x.publishQueries));
            identityDebugMode = Unpack(fetcher.Find(x => x.debugMode));
            identityDebugInSceneView = Unpack(fetcher.Find(x => x.debugInSceneView));
            identityDebugInGameView = Unpack(fetcher.Find(x => x.debugInGameView));
            debugMode = Unpack(fetcher.Find(x => x.maskDebugMode));
            debugSemanticName = Unpack(fetcher.Find(x => x.maskDebugSemanticName));
            debugSelectionName = Unpack(fetcher.Find(x => x.maskDebugSelectionName));
            debugGroupId = Unpack(fetcher.Find(x => x.maskDebugGroupId));
            debugCategory = Unpack(fetcher.Find(x => x.maskDebugCategory));
            debugTarget = Unpack(fetcher.Find(x => x.maskDebugTarget));
            debugInSceneView = Unpack(fetcher.Find(x => x.maskDebugInSceneView));
            debugInGameView = Unpack(fetcher.Find(x => x.maskDebugInGameView));
        }

        public override void OnInspectorGUI()
        {
            DrawParameter(enable, "启用");
            PropertyField(publishQueries);
            DrawDebug();
            if (HoVolumeEditorGUI.Section(ref showIdentityDebug, "身份写入诊断", LilUrpEditorSectionGui.EnumSummary(identityDebugMode)))
            {
                DrawParameter(identityDebugMode, "身份调试模式");
                DrawParameter(identityDebugInSceneView, "场景视图");
                DrawParameter(identityDebugInGameView, "游戏视图");
            }
        }

        private void DrawDebug()
        {
            if (!HoVolumeEditorGUI.Section(ref showDebug, "选区与材质限定调试", LilUrpEditorSectionGui.EnumSummary(debugMode)))
            {
                return;
            }

            using (new EditorGUILayout.VerticalScope())
            {
                DrawViewSelector();
                HoAttributeCompositeDebugMode mode = (HoAttributeCompositeDebugMode)debugMode.value.enumValueIndex;
                if (mode == HoAttributeCompositeDebugMode.ColorOverview || mode == HoAttributeCompositeDebugMode.MaskPreview)
                    DrawPresentation(mode);
                EditorGUILayout.Space(4);
                bool technicalActive = mode != HoAttributeCompositeDebugMode.Off && mode < HoAttributeCompositeDebugMode.ColorOverview;
                showTechnical = EditorGUILayout.Foldout(showTechnical, technicalActive ? "技术诊断（正在显示）" : "技术诊断", true);
                if (showTechnical) DrawTechnical(mode);
                DrawParameter(debugInSceneView, "场景视图");
                DrawParameter(debugInGameView, "游戏视图");
            }
        }

        private void DrawViewSelector()
        {
            int mode = debugMode.value.intValue;
            int selected = mode == 0 ? 0 : mode == (int)HoAttributeCompositeDebugMode.ColorOverview ? 1 :
                mode == (int)HoAttributeCompositeDebugMode.MaskPreview ? 2 : -1;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(debugMode.overrideState, GUIContent.none, GUILayout.Width(15));
                using (new EditorGUI.DisabledScope(!debugMode.overrideState.boolValue))
                {
                    EditorGUI.BeginChangeCheck();
                    int next = GUILayout.Toolbar(selected, new[] {
                        new GUIContent("关闭", "恢复正常画面。"),
                        new GUIContent("彩色总览", "按分类查看已登记项；点击名称突出显示，重叠项会混色。"),
                        new GUIContent("单项遮罩", "查看所选登记项的遮罩。") });
                    if (EditorGUI.EndChangeCheck()) debugMode.value.intValue = next == 0 ? 0 : next == 1 ?
                        (int)HoAttributeCompositeDebugMode.ColorOverview : (int)HoAttributeCompositeDebugMode.MaskPreview;
                }
            }
        }

        private void DrawPresentation(HoAttributeCompositeDebugMode mode)
        {
            EditorGUI.BeginChangeCheck();
            DrawParameter(debugCategory, "分类");
            if (EditorGUI.EndChangeCheck()) { debugTarget.value.stringValue = string.Empty; debugTarget.overrideState.boolValue = true; }
            var category = (HoACDebugCategory)debugCategory.value.intValue;
            var entries = HoACDebugCatalog.GetEntries(category);
            var labels = new string[entries.Count + 1];
            labels[0] = mode == HoAttributeCompositeDebugMode.ColorOverview ? "全部" : "请选择一项";
            int selected = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                labels[i + 1] = entries[i].Label;
                if (entries[i].Key == debugTarget.value.stringValue) selected = i + 1;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(debugTarget.overrideState, GUIContent.none, GUILayout.Width(15));
                using (new EditorGUI.DisabledScope(!debugTarget.overrideState.boolValue))
                {
                    EditorGUI.BeginChangeCheck();
                    string hint = entries.Count == 0 ? "当前分类还没有登记项。可在区域遮罩组件中添加具名选区。" :
                        "选择已登记项；彩色总览中也可点击下方名称突出显示。";
                    int next = EditorGUILayout.Popup(new GUIContent(mode == HoAttributeCompositeDebugMode.ColorOverview ? "突出显示" : "查看遮罩", hint), selected, labels);
                    if (EditorGUI.EndChangeCheck()) debugTarget.value.stringValue = next == 0 ? string.Empty : entries[next - 1].Key;
                }
            }
            if (debugTarget.overrideState.boolValue && selected == 0 && !string.IsNullOrEmpty(debugTarget.value.stringValue))
                EditorGUILayout.HelpBox("目标已不存在，请重新选择。", MessageType.Warning);
            if (mode == HoAttributeCompositeDebugMode.ColorOverview && !string.IsNullOrEmpty(debugTarget.value.stringValue) && GUILayout.Button("显示全部"))
            { debugTarget.value.stringValue = string.Empty; debugTarget.overrideState.boolValue = true; }
            if (entries.Count > 0)
            {
                // A searchable color legend replaces numeric IDs in the normal workflow.
                legendSearch = EditorGUILayout.TextField("查找名称", legendSearch);
                legendScroll = EditorGUILayout.BeginScrollView(legendScroll, GUILayout.MaxHeight(180));
                foreach (var entry in entries)
                {
                    if (!string.IsNullOrEmpty(legendSearch) && entry.Label.IndexOf(legendSearch, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Rect rect = EditorGUILayout.GetControlRect(false, 20);
                    EditorGUI.DrawRect(new Rect(rect.x + 2, rect.y + 3, 14, 14), entry.Color);
                    bool current = debugTarget.value.stringValue == entry.Key;
                    if (GUI.Button(new Rect(rect.x + 22, rect.y, rect.width - 22, rect.height),
                        new GUIContent(entry.Label, "点击突出显示，再次点击取消。重叠的具名选区会混色。"),
                        current ? EditorStyles.miniButton : EditorStyles.label))
                    {
                        debugTarget.value.stringValue = current && mode == HoAttributeCompositeDebugMode.ColorOverview ? string.Empty : entry.Key;
                        debugTarget.overrideState.boolValue = true;
                        SceneView.RepaintAll();
                    }
                }
                EditorGUILayout.EndScrollView();
            }
        }

        private string legendSearch = string.Empty;
        private Vector2 legendScroll;

        private static readonly HoAttributeCompositeDebugMode[][] DiagnosticModes = {
            new[] { HoAttributeCompositeDebugMode.GeometryCoverage, HoAttributeCompositeDebugMode.OutlineCoverage, HoAttributeCompositeDebugMode.OutlineOwner, HoAttributeCompositeDebugMode.InputAvailability },
            new[] { HoAttributeCompositeDebugMode.ObjectCoverage, HoAttributeCompositeDebugMode.SurfaceWritten, HoAttributeCompositeDebugMode.SurfaceValue, HoAttributeCompositeDebugMode.FinalCoverage, HoAttributeCompositeDebugMode.SemanticCompare },
            new[] { HoAttributeCompositeDebugMode.SemanticOwnerMatch, HoAttributeCompositeDebugMode.WrittenCoverage, HoAttributeCompositeDebugMode.WeightedCoverage, HoAttributeCompositeDebugMode.SemanticPrecision },
            new[] { HoAttributeCompositeDebugMode.LaneCoverage, HoAttributeCompositeDebugMode.LaneSemanticId, HoAttributeCompositeDebugMode.LaneObjectMask, HoAttributeCompositeDebugMode.IdentityGroupCoverage, HoAttributeCompositeDebugMode.SelectionGroupCoverage }
        };

        private void DrawTechnical(HoAttributeCompositeDebugMode currentMode)
        {
            for (int i = 0; i < DiagnosticModes.Length; i++)
                if (System.Array.IndexOf(DiagnosticModes[i], currentMode) >= 0) diagnosticFamily = i;
            EditorGUI.BeginChangeCheck();
            int family = EditorGUILayout.Popup("检查内容", diagnosticFamily, new[] { "几何与输入", "语义合成", "关联与精度", "原始通道" });
            bool changedFamily = EditorGUI.EndChangeCheck();
            diagnosticFamily = family;
            var modes = DiagnosticModes[family];
            var labels = new string[modes.Length];
            for (int i = 0; i < modes.Length; i++) labels[i] = DiagnosticLabel(modes[i]);
            int selected = Mathf.Max(0, System.Array.IndexOf(modes, currentMode));
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.Popup(new GUIContent("诊断视图", DescribeDebugMode(currentMode)), selected, labels);
            if (EditorGUI.EndChangeCheck() || changedFamily)
            {
                debugMode.value.intValue = (int)modes[changedFamily ? 0 : next];
                debugMode.overrideState.boolValue = true;
                currentMode = (HoAttributeCompositeDebugMode)debugMode.value.intValue;
            }
            if (GUILayout.Button("显示此诊断")) { debugMode.value.intValue = (int)modes[selected]; debugMode.overrideState.boolValue = true; currentMode = modes[selected]; }
            bool semantic = currentMode >= HoAttributeCompositeDebugMode.ObjectCoverage && currentMode <= HoAttributeCompositeDebugMode.SemanticPrecision;
            if (semantic) DrawSemanticSelector();
            if (currentMode == HoAttributeCompositeDebugMode.SelectionGroupCoverage) DrawSelectionSelector();
            if (currentMode == HoAttributeCompositeDebugMode.IdentityGroupCoverage) DrawParameter(debugGroupId, "身份组 ID");
        }

        private static string DiagnosticLabel(HoAttributeCompositeDebugMode mode)
        {
            switch (mode)
            {
                case HoAttributeCompositeDebugMode.GeometryCoverage: return "几何覆盖率";
                case HoAttributeCompositeDebugMode.OutlineCoverage: return "描边覆盖率";
                case HoAttributeCompositeDebugMode.OutlineOwner: return "描边归属";
                case HoAttributeCompositeDebugMode.InputAvailability: return "输入可用性";
                case HoAttributeCompositeDebugMode.ObjectCoverage: return "物体来源";
                case HoAttributeCompositeDebugMode.SurfaceWritten: return "表面是否写入";
                case HoAttributeCompositeDebugMode.SurfaceValue: return "表面权重";
                case HoAttributeCompositeDebugMode.FinalCoverage: return "合成结果";
                case HoAttributeCompositeDebugMode.SemanticCompare: return "合成过程对照";
                case HoAttributeCompositeDebugMode.SemanticOwnerMatch: return "表面归属匹配";
                case HoAttributeCompositeDebugMode.WrittenCoverage: return "关联写入覆盖率";
                case HoAttributeCompositeDebugMode.WeightedCoverage: return "关联加权覆盖率";
                case HoAttributeCompositeDebugMode.SemanticPrecision: return "样本关联精度";
                case HoAttributeCompositeDebugMode.LaneCoverage: return "语义通道覆盖率";
                case HoAttributeCompositeDebugMode.LaneSemanticId: return "语义通道编号";
                case HoAttributeCompositeDebugMode.LaneObjectMask: return "语义通道声明";
                case HoAttributeCompositeDebugMode.IdentityGroupCoverage: return "旧身份组遮罩";
                case HoAttributeCompositeDebugMode.SelectionGroupCoverage: return "具名选区覆盖率";
                default: return mode.ToString();
            }
        }

        private void DrawParameter(SerializedDataParameter parameter, string label)
        {
            if (parameter != null)
            {
                PropertyField(parameter, new GUIContent(label));
            }
        }

        private void DrawSemanticSelector()
        {
            var entries = HoSemanticSchema.Declarations;
            var labels = new string[entries.Count + 1];
            labels[0] = "未声明：" + debugSemanticName.value.stringValue;
            int current = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                labels[i + 1] = entries[i].displayName + "（" + entries[i].name + "）";
                if (entries[i].name == debugSemanticName.value.stringValue) current = i + 1;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(debugSemanticName.overrideState, GUIContent.none, GUILayout.Width(15));
                using (new EditorGUI.DisabledScope(!debugSemanticName.overrideState.boolValue))
                {
                    EditorGUI.BeginChangeCheck();
                    int selected = EditorGUILayout.Popup("调试语义", current, labels);
                    if (EditorGUI.EndChangeCheck() && selected > 0)
                        debugSemanticName.value.stringValue = entries[selected - 1].name;
                }
            }
        }

        /// <summary>通道含义与取景范围照 `Shaders/Debug/HoAttributeCompositeDebug.shader` 写，改 shader 就改这里。</summary>
        private void DrawSelectionSelector()
        {
            var names = HoACDebugCatalog.GetEntries(HoACDebugCategory.SelectionGroups);
            var labels = new string[names.Count + 1];
            labels[0] = "未声明：" + debugSelectionName.value.stringValue;
            int current = 0;
            for (int i = 0; i < names.Count; i++)
            {
                labels[i + 1] = names[i].Label;
                if (names[i].Key == debugSelectionName.value.stringValue) current = i + 1;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(debugSelectionName.overrideState, GUIContent.none, GUILayout.Width(15));
                using (new EditorGUI.DisabledScope(!debugSelectionName.overrideState.boolValue))
                {
                    EditorGUI.BeginChangeCheck();
                    int next = EditorGUILayout.Popup(new GUIContent("调试选区", "在 Ho Region Mask 中配置选区成员。"), current, labels);
                    if (EditorGUI.EndChangeCheck() && next > 0) debugSelectionName.value.stringValue = names[next - 1].Key;
                }
            }
        }

        private static string DescribeDebugMode(HoAttributeCompositeDebugMode mode)
        {
            switch (mode)
            {
                case HoAttributeCompositeDebugMode.IdentityGroupCoverage:
                    return "所选区域遮罩的可见覆盖率，包含登记的表面和描边。白色表示命中，黑色表示未命中。";
                case HoAttributeCompositeDebugMode.SelectionGroupCoverage:
                    return "区域遮罩具名选区的可见覆盖率，包含成员及其描边。同一对象可加入多个选区。白色表示命中，黑色表示未命中，暗红色表示查询或输入缺失。";
                case HoAttributeCompositeDebugMode.LaneCoverage:
                    return "材质限定。上下半屏的 RGBA 各显示四条语义通道的覆盖率。";
                case HoAttributeCompositeDebugMode.LaneSemanticId:
                    return "上下半屏各一组：RGBA = 连续四条 lane 的 SemanticId（÷255 显示）。";
                case HoAttributeCompositeDebugMode.LaneObjectMask:
                    return "左右半屏各一条 lane：R = object 位（÷8），G = sourceMode（÷4），B = 是否在产出范围内。";
                case HoAttributeCompositeDebugMode.GeometryCoverage:
                    return "场景几何总覆盖率；单采样时由有效几何深度得到二值覆盖率。";
                case HoAttributeCompositeDebugMode.OutlineCoverage:
                    return "描边视觉壳覆盖率，与场景物理几何分开查询。";
                case HoAttributeCompositeDebugMode.OutlineOwner:
                    return "颜色区分原始 owner；黄=未登记，洋红=缺少描边 owner writer。";
                case HoAttributeCompositeDebugMode.InputAvailability:
                    return "R = 身份池可用，G = Selection 可用，B = 场景几何可用。";
                case HoAttributeCompositeDebugMode.ObjectCoverage:
                    return "所选语义的物体侧覆盖率；不包含表面权重。";
                case HoAttributeCompositeDebugMode.SurfaceWritten:
                    return "白 = 声明 ID 匹配并写入，黑 = 未写或 ID 不匹配；写零仍显示白。";
                case HoAttributeCompositeDebugMode.SurfaceValue:
                    return "所选语义的有效表面值；需与 Surface Written 区分未写和写零。";
                case HoAttributeCompositeDebugMode.SemanticOwnerMatch:
                    return "R = owner 在身份池内，G = owner 为主导身份，B = owner 非零；这是诊断，不是合成 gate。";
                case HoAttributeCompositeDebugMode.FinalCoverage:
                    return "所选语义的实际 Selection 覆盖率。";
                case HoAttributeCompositeDebugMode.SemanticCompare:
                    return "上排：物体 / 写入 / 表面值；下排：owner / 最终值 / 重算差（扣除 1 LSB 后×64）。每格显示完整画面。";
                case HoAttributeCompositeDebugMode.WrittenCoverage:
                    return "按 owner 关联的有效写入覆盖率 W；写零仍计入覆盖。";
                case HoAttributeCompositeDebugMode.WeightedCoverage:
                    return "按 owner 关联的加权语义贡献 V。";
                case HoAttributeCompositeDebugMode.SemanticPrecision:
                    return "绿 = 关联统计可用；橙 = 近似路径或样本位置不匹配。";
                default:
                    // Off：没有要解释的东西就不画那一行。
                    return string.Empty;
            }
        }
    }
}
