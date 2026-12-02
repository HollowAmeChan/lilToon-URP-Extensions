#pragma warning disable CS0618

using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEditor;

namespace lilToon.URP.Extensions.Editor.SurfaceBuffer
{
    [CustomEditor(typeof(HoSurfaceBufferRendererFeature))]
    internal sealed class HoLegacySurfaceBufferRendererFeatureEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                "表面数据由 Ho Geometry Buffer 发布。请选择此 Renderer Data，在 HoLil → 迁移 → Ho Geometry Buffer 中预检并迁移旧条目。",
                MessageType.Warning);
        }
    }
}
