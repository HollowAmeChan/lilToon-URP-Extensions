using lilToon.URP.Extensions.RT;
using UnityEditor;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.RT
{
    [CustomEditor(typeof(HoRTRendererFeature))]
    internal sealed class HoRTRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showStatus;

        public override void OnInspectorGUI()
        {
            var feature = (HoRTRendererFeature)target;
            if (!HoVolumeEditorGUI.Section(ref showStatus, "运行状态",
                "在 Ho RT Volume 启用公共光追资源，并将此 Feature 排在 RTDI、RTGI 和 RTShadow 之前。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.LabelField("状态", feature.Status, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField("活动 Renderer 域", feature.ActiveDomainCount.ToString());
                EditorGUILayout.LabelField("场景 View", feature.ViewCount.ToString());
                EditorGUILayout.LabelField("累计共享姿态 Bake", feature.BakeCount.ToString());
                EditorGUILayout.LabelField(new GUIContent("上次准备等待（ms）", "宿主准备阶段的 CPU fence 等待。"),
                    new GUIContent(feature.LastPrepareWaitMilliseconds.ToString("0.###")));
                EditorGUILayout.LabelField("待退休域 / 消费资源", $"{HoRTRendererFeature.RetiredDomainCount} / {HoRTRendererFeature.RetiredResourceCount}");
            }
        }
    }
}
