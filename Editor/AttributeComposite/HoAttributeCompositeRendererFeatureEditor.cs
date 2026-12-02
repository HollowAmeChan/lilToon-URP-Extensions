#pragma warning disable CS0618

using lilToon.URP.Extensions.AttributeComposite;
using UnityEditor;

namespace lilToon.URP.Extensions.Editor.AttributeComposite
{
    [CustomEditor(typeof(HoAttributeCompositeRendererFeature))]
    internal sealed class HoAttributeCompositeRendererFeatureEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox("请选择 Renderer Data，使用 HoLil 菜单中的「迁移 Ho Region Mask」预检并迁移此条目。",
                MessageType.Warning);
        }
    }
}
