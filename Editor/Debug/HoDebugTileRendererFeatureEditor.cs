using System.Collections.Generic;
using lilToon.URP.Extensions.Debugging;
using UnityEditor;

namespace lilToon.URP.Extensions.Editor.Debugging
{
    [CustomEditor(typeof(HoDebugTileRendererFeature))]
    internal sealed class HoDebugTileRendererFeatureEditor : UnityEditor.Editor
    {
        private bool showRegistry;

        public override void OnInspectorGUI()
        {
            DrawRegistry();
        }

        private void DrawRegistry()
        {
            HoDebugPerformanceRegistry.EnsureInitialized();
            IReadOnlyList<HoDebugPerformanceInfo> entries = HoDebugPerformanceRegistry.All;
            if (!HoVolumeEditorGUI.Section(ref showRegistry, $"已登记计时项（{entries.Count}）",
                "在 Ho DebugHUD Volume 启用性能叠加。HUD 仅显示当前相机参与渲染的 Feature。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    HoDebugPerformanceInfo entry = entries[i];
                    EditorGUILayout.LabelField(entry.FeatureName, entry.DisplayName, EditorStyles.miniLabel);
                }
            }
        }
    }
}
