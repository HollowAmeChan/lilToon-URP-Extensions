using lilToon.URP.Extensions.AttributeComposite;
using UnityEditor;

namespace lilToon.URP.Extensions.Editor.AttributeComposite
{
    [CustomEditor(typeof(HoAttributeCompositeVolume))]
    internal sealed class HoAttributeCompositeVolumeEditor : HoVolumeComponentEditor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                "此配置仍有旧 AC 调试设置。请选择对应的 Volume Profile，在 HoLil → 迁移 → Ho Region Mask 中先预检，再迁移所选资源。",
                MessageType.Warning);
        }
    }
}
