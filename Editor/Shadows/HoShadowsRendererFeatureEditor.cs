using lilToon.URP.Extensions.Shadows;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.Shadows
{
    [CustomEditor(typeof(HoShadowsRendererFeature)), CanEditMultipleObjects]
    internal sealed class HoShadowsRendererFeatureEditor : UnityEditor.Editor
    {
        private static readonly Color RuntimeColor = new(0.46f, 0.64f, 0.92f);
        private static readonly Color DeclarationColor = new(0.80f, 0.55f, 0.85f);
        private static readonly Color DebugColor = new(0.86f, 0.62f, 0.38f);
        private static readonly Color AdvancedColor = new(0.62f, 0.58f, 0.78f);

        private static bool showRuntime = true;
        private static bool showDeclaration;
        private static bool showDebug;
        private static bool showAdvanced;

        private SerializedProperty additionalLightBudget;
        private SerializedProperty earlyTransparent;
        private SerializedProperty transparentEye;
        private SerializedProperty weightedOit;
        private SerializedProperty characterShadows;
        private SerializedProperty characterSettings;
        private SerializedProperty rayTracedShadows;
        private SerializedProperty raySettings;

        private void OnEnable()
        {
            additionalLightBudget = serializedObject.FindProperty("additionalLightBudget");
            earlyTransparent = serializedObject.FindProperty("earlyTransparentShadows");
            transparentEye = serializedObject.FindProperty("transparentEyeShadows");
            weightedOit = serializedObject.FindProperty("weightedOitShadows");
            characterShadows = serializedObject.FindProperty("managedCharacterShadows");
            characterSettings = serializedObject.FindProperty("characterSettings");
            rayTracedShadows = serializedObject.FindProperty("rayTracedShadows");
            raySettings = serializedObject.FindProperty("rayTracedShadowSettings");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.HelpBox("原生灯影由 URP 提供。角色与 RT 接收依赖 Ho-ObjectBuffer 和 Ho-SurfaceBuffer。", MessageType.Info);
            DrawRuntime();
            DrawDeclaration();
            DrawDebug();
            DrawAdvanced();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRuntime()
        {
            string slots = additionalLightBudget.hasMultipleDifferentValues
                ? "混合值" : LilUrpEditorSectionGui.IntSummary(additionalLightBudget, " 灯");
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showRuntime, "运行（兜底默认值）", slots, RuntimeColor))
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                Draw(additionalLightBudget, "附加灯预算", "Volume 未覆盖时，Full 按该上限发布附加灯阴影。设为 0 关闭附加灯解析。");
                Draw(earlyTransparent, "允许早队列透明", "Renderer 提供早队列透明接收，Volume 可按相机关闭。");
                Draw(transparentEye, "允许常规透明", "Renderer 提供常规透明接收，包括透明眼层，Volume 可按相机关闭。");
                Draw(weightedOit, "允许加权 OIT", "Renderer 提供分层接收，Volume 可按相机关闭。");
                Draw(characterShadows, "允许角色局部阴影", "角色接收域由场景组件声明，Volume 可按相机关闭。");
                using (new EditorGUI.DisabledScope(IsOff(characterShadows)))
                {
                    Draw(characterSettings.FindPropertyRelative("resolution"), "单角色分辨率");
                    Draw(characterSettings.FindPropertyRelative("softnessRadius"), "固定 PCF 半径（纹素）", "以角色图集纹素为单位，适用于软阴影，范围为 1 到 2。");
                }
                Draw(rayTracedShadows, "允许托管 RT 生产", "允许 Ho-Shadows 启动自己的 RT 生产。同相机的独立 Ho-RTShadow 产品由 Full 自动接收。");
                using (new EditorGUI.DisabledScope(IsOff(rayTracedShadows)))
                {
                    Draw(raySettings.FindPropertyRelative("enabled"), "启用 RT 生产资源", "需要同时打开「允许托管 RT 生产」，Volume 才能控制托管 RT 请求。");
                    Draw(raySettings.FindPropertyRelative("reconstruction"), "阴影重建");
                    Draw(raySettings.FindPropertyRelative("angularDiameter"), "默认光源角直径（度）");
                    Draw(raySettings.FindPropertyRelative("samplesPerPixel"), "原始参考样本数");
                    Draw(raySettings.FindPropertyRelative("singleFrameEstimates"), "无历史同帧估计数");
                    Draw(raySettings.FindPropertyRelative("samplingSeed"), "采样种子");
                }
            }
        }

        private static void DrawDeclaration()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showDeclaration, "声明（只读汇总）", "Main / Full", DeclarationColor))
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("主光（Main）", "URP 主方向光、角色局部");
                EditorGUILayout.LabelField("全阴影（Full）", "主光、逐灯可见度、可选 RT");
            }
        }

        private static void DrawDebug()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showDebug, "调试", "在 Volume", DebugColor))
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                EditorGUILayout.HelpBox("查看 Ho Shadows Volume 的「调试」分组。", MessageType.None);
        }

        private void DrawAdvanced()
        {
            if (!LilUrpEditorSectionGui.DrawSectionHeader(ref showAdvanced, "高级", "容量 / 资源", AdvancedColor))
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(IsOff(characterShadows)))
                {
                    Draw(characterSettings.FindPropertyRelative("maxCharacters"), "角色接收域上限");
                    Draw(characterSettings.FindPropertyRelative("maxAtlasSize"), "角色图集边长上限（像素）");
                    Draw(characterSettings.FindPropertyRelative("depthBias"), "深度偏移（纹素）");
                    Draw(characterSettings.FindPropertyRelative("normalBias"), "法线偏移（纹素）");
                }
                using (new EditorGUI.DisabledScope(IsOff(rayTracedShadows)))
                {
                    Draw(raySettings.FindPropertyRelative("inSceneView"), "场景视图生产 RT 阴影");
                    Draw(raySettings.FindPropertyRelative("lightSelection"), "请求灯范围");
                    Draw(raySettings.FindPropertyRelative("lightLayers"), "灯所在层");
                    Draw(raySettings.FindPropertyRelative("geometryLayers"), "投射物层");
                    Draw(raySettings.FindPropertyRelative("excludedRayMaterials"), "排除投射材质");
                    Draw(raySettings.FindPropertyRelative("rayBias"), "射线偏移（米）");
                    Draw(raySettings.FindPropertyRelative("maxDistance"), "射线距离上限（米）");
                    Draw(serializedObject.FindProperty("rayTracedShadowProgram"), "RT 阴影程序");
                    Draw(serializedObject.FindProperty("rayVisibilityMaterial"), "RT 可见度着色器");
                    Draw(serializedObject.FindProperty("rayShadowReconstruction"), "RT 重建程序");
                    Draw(serializedObject.FindProperty("rayShadowReconstructionPasses"), "RT 重建阶段");
                    Draw(serializedObject.FindProperty("rayShadowDebugShader"), "RT 诊断着色器");
                }
            }
        }

        private static bool IsOff(SerializedProperty property)
            => !property.hasMultipleDifferentValues && !property.boolValue;

        private static void Draw(SerializedProperty property, string label, string tooltip = null)
        {
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip), true);
        }
    }
}
