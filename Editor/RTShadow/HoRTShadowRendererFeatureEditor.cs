using System.Collections.Generic;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.RT;
using lilToon.URP.Extensions.RTShadow;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Editor.RTShadow
{
    [CustomEditor(typeof(HoRTShadowRendererFeature)), CanEditMultipleObjects]
    internal sealed class HoRTShadowRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showLights = true;
        private bool showQuality;
        private bool showAdvanced;
        private bool showStatus;
        private SerializedProperty settings;

        private void OnEnable() => settings = serializedObject.FindProperty("settings");

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (targets.Length == 1)
            {
                var path = AssetDatabase.GetAssetPath(target);
                var renderer = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path) as ScriptableRendererData;
                foreach (string warning in DependencyWarnings(renderer, (HoRTShadowRendererFeature)target))
                    EditorGUILayout.HelpBox(warning, MessageType.Error);
            }
            if (HoVolumeEditorGUI.Section(ref showLights, "灯与投射范围", "需要相机的 Ho Geometry Buffer Volume 启用材质表面。阴影启用与调试在 Ho RTShadow Volume。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw("lightSelection", "请求灯范围", "场景声明模式读取灯上的 Ho RTShadow Light。全灯模式的成本随灯数增加。");
                    Draw("lightLayers", "灯所在层");
                    Draw("geometryLayers", "投射物层");
                    Draw("excludedRayMaterials", "排除投射材质");
                    Draw("inSceneView", "场景视图生产");
                }

            if (HoVolumeEditorGUI.Section(ref showQuality, "重建默认值", "Ho RTShadow Volume 可覆盖当前相机的重建参数。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw("reconstruction", "阴影重建");
                    Draw("angularDiameter", "默认角直径（度）", "逐灯角度优先。0 度为硬阴影。");
                    Draw("samplesPerPixel", "原始参考样本数");
                    Draw("singleFrameEstimates", "无历史同帧估计数", "SIGMA 对每次估计独立降噪后平均，成本随估计数增加。");
                    Draw("samplingSeed", "采样种子");
                }

            if (HoVolumeEditorGUI.Section(ref showAdvanced, "高级", "射线参数和着色资源。"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Draw("rayBias", "射线偏移（米）");
                    Draw("maxDistance", "射线距离上限（米）");
                    foreach (string field in new[] { "shader", "visibilityMaterialShader", "sigmaShader", "sigmaPipelines", "debugShader" })
                        EditorGUILayout.PropertyField(serializedObject.FindProperty(field), true);
                }
            serializedObject.ApplyModifiedProperties();
            if (targets.Length == 1) DrawStatus((HoRTShadowRendererFeature)target);
        }
        private void DrawStatus(HoRTShadowRendererFeature feature)
        {
            if (!HoVolumeEditorGUI.Section(ref showStatus, "运行状态", "查看当前相机已请求的灯槽、有效质量和不可用原因。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.LabelField("当前相机", feature.LastCamera != null ? feature.LastCamera.name : "暂无帧");
                EditorGUILayout.LabelField(new GUIContent("生产状态", "生产数表示已调度。逐像素有效性见 Volume 的状态调试。"),
                    new GUIContent(feature.Status), EditorStyles.wordWrappedLabel);
                var effective = feature.LastEffectiveSettings;
                if (effective != null)
                {
                    EditorGUILayout.LabelField("Volume 覆盖字段", feature.VolumeOverrideCount.ToString());
                    EditorGUILayout.LabelField("当前请求质量", $"{effective.reconstruction} / Raw {effective.samplesPerPixel} / 无历史 {effective.singleFrameEstimates}");
                    EditorGUILayout.LabelField("当前默认角度", effective.angularDiameter.ToString("0.####") + "°");
                    EditorGUILayout.LabelField("当前调试", effective.debugMode + " / slot " + effective.debugLight);
                }
                foreach (var item in feature.LightDiagnostics)
                {
                    EditorGUILayout.LabelField($"Slot {item.Slot} · ID {item.LightId}", item.Light != null ? item.Light.name : "已销毁");
                    EditorGUILayout.LabelField("  实际输出", $"{item.Width}×{item.Height} / {item.Reconstruction} / history {item.HistoryFrame}" + (item.HistoryReset ? " / reset" : ""));
                    EditorGUILayout.LabelField("  实际请求", $"{item.AngularDiameter:0.####}° / samples {item.Samples} / estimates {item.Estimates} / receivers {item.Receivers}");
                }
                foreach (var item in feature.UnavailableProducts)
                    EditorGUILayout.HelpBox($"{(item.Light != null ? item.Light.name : "已销毁")} · ID {item.LightId} · {item.Status}\n{item.Reason}", MessageType.Warning);
            }
        }
        internal static List<string> DependencyWarnings(ScriptableRendererData renderer, HoRTShadowRendererFeature feature)
        {
            var warnings = new List<string>();
            if (renderer == null) return warnings;
            var features = renderer.rendererFeatures;
            int consumer = features.IndexOf(feature);
            if (consumer < 0) return warnings;
            int host = features.FindIndex(item => item is HoRTRendererFeature && item.isActive);
            if (host < 0) warnings.Add("请添加 Ho RT Feature 并放在 Ho RTShadow 前面。");
            else if (host > consumer) warnings.Add("Ho RT 必须位于 Ho RTShadow 前面。pre-cull 请求依赖 Renderer 列表顺序。");
            int gb = features.FindIndex(item => item is HoGeometryBufferRendererFeature && item.isActive);
            if (gb < 0) warnings.Add("请添加 Ho Geometry Buffer Feature 并放在 Ho RTShadow 前面。");
            else
            {
                var geometry = (HoGeometryBufferRendererFeature)features[gb];
                CheckProducer(HoVolumeNames.SurfaceBuffer, gb, geometry.Settings.passEvent);
                CheckProducer(HoVolumeNames.SurfaceBuffer + " 材质表面", gb, geometry.SurfaceSettings.passEvent);
                if (geometry.Settings.renderScale != HoGeometryBufferRenderScale.Full)
                    warnings.Add("Ho Geometry Buffer 的几何分辨率须设为 Full，以便 Ho RTShadow 使用同一采样域。");
            }
            return warnings;

            void CheckProducer(string name, int producer, RenderPassEvent eventValue)
            {
                if (eventValue > RenderPassEvent.BeforeRenderingOpaques)
                    warnings.Add(name + " 的时机晚于 Ho RTShadow。请将时机调整为 BeforeRenderingOpaques 或更早，单独调整列表位置无效。");
                else if (eventValue == RenderPassEvent.BeforeRenderingOpaques && producer > consumer)
                    warnings.Add(name + " 排在 Ho RTShadow 后面，且两者同为 BeforeRenderingOpaques，输入尚未产出。请将 Ho RTShadow 下移。");
            }
        }
        private SerializedProperty Find(string name) => settings.FindPropertyRelative(name);
        private void Draw(string name, string label, string tooltip = null)
        {
            var property = Find(name);
            if (property != null)
                EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip ?? property.tooltip), true);
        }
    }
}
