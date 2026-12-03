using lilToon.URP.Extensions.Shadows;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.Shadows
{
    [CustomEditor(typeof(HoShadowsVolume))]
    internal sealed class HoShadowsVolumeEditor : HoVolumeComponentEditor
    {
        private static bool showMain = true;
        private static bool showFull = true;
        private static bool showTransparent;
        private static bool showRayTraced;
        private static bool showDebug;

        private SerializedDataParameter enable;
        private SerializedDataParameter additionalLightBudget;
        private SerializedDataParameter earlyTransparent;
        private SerializedDataParameter transparentEye;
        private SerializedDataParameter weightedOit;
        private SerializedDataParameter characterShadows;
        private SerializedDataParameter characterResolution;
        private SerializedDataParameter characterSoftnessRadius;
        private SerializedDataParameter rayTracedShadows;
        private SerializedDataParameter managedRayTracedShadows;
        private SerializedDataParameter rayReconstruction;
        private SerializedDataParameter rayAngularDiameter;
        private SerializedDataParameter raySamples;
        private SerializedDataParameter rayEstimates;
        private SerializedDataParameter raySeed;
        private SerializedDataParameter debugMode;
        private SerializedDataParameter debugLightSlot;
        private SerializedDataParameter debugScene;
        private SerializedDataParameter debugGame;

        public override void OnEnable()
        {
            var fetch = new PropertyFetcher<HoShadowsVolume>(serializedObject);
            enable = Unpack(fetch.Find(x => x.enable));
            additionalLightBudget = Unpack(fetch.Find(x => x.additionalLightBudget));
            earlyTransparent = Unpack(fetch.Find(x => x.earlyTransparentShadows));
            transparentEye = Unpack(fetch.Find(x => x.transparentEyeShadows));
            weightedOit = Unpack(fetch.Find(x => x.weightedOitShadows));
            characterShadows = Unpack(fetch.Find(x => x.characterShadows));
            characterResolution = Unpack(fetch.Find(x => x.characterResolution));
            characterSoftnessRadius = Unpack(fetch.Find(x => x.characterSoftnessRadius));
            rayTracedShadows = Unpack(fetch.Find(x => x.rayTracedShadows));
            managedRayTracedShadows = Unpack(fetch.Find(x => x.managedRayTracedShadows));
            rayReconstruction = Unpack(fetch.Find(x => x.rayTracedReconstruction));
            rayAngularDiameter = Unpack(fetch.Find(x => x.rayTracedAngularDiameter));
            raySamples = Unpack(fetch.Find(x => x.rayTracedSamplesPerPixel));
            rayEstimates = Unpack(fetch.Find(x => x.rayTracedSingleFrameEstimates));
            raySeed = Unpack(fetch.Find(x => x.rayTracedSamplingSeed));
            debugMode = Unpack(fetch.Find(x => x.debugMode));
            debugLightSlot = Unpack(fetch.Find(x => x.debugLightSlot));
            debugScene = Unpack(fetch.Find(x => x.debugInSceneView));
            debugGame = Unpack(fetch.Find(x => x.debugInGameView));
        }

        public override void OnInspectorGUI()
        {
            Draw(enable, "启用屏幕阴影", "显式关闭时，停止为当前相机发布 Ho Shadows 可见度。");
            if (HoVolumeEditorGUI.Section(ref showMain, "主光与角色"))
            {
                Draw(characterShadows, "角色局部阴影");
                Draw(characterResolution, "单角色分辨率");
                Draw(characterSoftnessRadius, "固定 PCF 半径（纹素）");
            }

            if (HoVolumeEditorGUI.Section(ref showFull, "Full 与附加灯"))
                Draw(additionalLightBudget, "附加灯预算", "设为 0 关闭本相机的附加灯解析。");

            if (HoVolumeEditorGUI.Section(ref showTransparent, "透明接收"))
            {
                Draw(earlyTransparent, "早队列透明");
                Draw(transparentEye, "常规透明");
                Draw(weightedOit, "加权 OIT");
            }

            if (HoVolumeEditorGUI.Section(ref showRayTraced, "光追阴影（RT Shadow）"))
            {
                PropertyField(rayTracedShadows);
                PropertyField(managedRayTracedShadows);
                Draw(rayReconstruction, "阴影重建");
                Draw(rayAngularDiameter, "默认光源角直径（度）");
                Draw(raySamples, "原始参考样本数");
                Draw(rayEstimates, "无历史同帧估计数");
                Draw(raySeed, "采样种子");
            }

            if (HoVolumeEditorGUI.Section(ref showDebug, "调试", LilUrpEditorSectionGui.EnumSummary(debugMode)))
                DrawDebug();
        }

        private void DrawDebug()
        {
            EditorGUI.BeginChangeCheck();
            Draw(debugMode, "调试模式", "查看屏幕实时结果。可见度用灰阶显示，黑色为遮挡，白色为无遮挡。");
            var selected = (HoShadowsDebugMode)debugMode.value.intValue;
            if (!debugMode.overrideState.boolValue || debugMode.overrideState.hasMultipleDifferentValues
                || debugMode.value.hasMultipleDifferentValues || selected is HoShadowsDebugMode.AdditionalVisibility or HoShadowsDebugMode.AdditionalSource)
            {
                Draw(debugLightSlot, "附加灯槽", "从 0 开始，选择当前相机已解析的附加灯输出层。");
            }
            Draw(debugScene, "显示在场景视图");
            Draw(debugGame, "显示在游戏视图");
            if (EditorGUI.EndChangeCheck())
                SceneView.RepaintAll();

            if (!debugMode.value.hasMultipleDifferentValues && debugMode.overrideState.boolValue
                && !debugMode.overrideState.hasMultipleDifferentValues
                && selected is HoShadowsDebugMode.MainSource or HoShadowsDebugMode.FullMainSource or HoShadowsDebugMode.AdditionalSource)
            {
                EditorGUILayout.HelpBox("蓝色为原生投影，橙色为角色局部，青绿色为 RT，紫色表示无结果。", MessageType.None);
            }
        }

        private void Draw(SerializedDataParameter property, string label, string tooltip = null)
            => PropertyField(property, new GUIContent(label, tooltip));
    }
}
