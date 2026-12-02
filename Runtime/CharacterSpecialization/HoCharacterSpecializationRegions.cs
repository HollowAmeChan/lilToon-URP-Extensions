using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;

namespace lilToon.URP.Extensions.CharacterSpecialization
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/Ho Character Specialization Regions")]
    public sealed class HoCharacterSpecializationRegions : MonoBehaviour
    {
        public HoObjectBufferGroup objectGroup;
        [InspectorName("主体轮廓")]
        public string subjectOutline;
        [InspectorName("脸色来源与前发投影接收")]
        public string face;
        [InspectorName("前发投射与脸色扩散接收")]
        public string frontHair;
        [InspectorName("眼透颜色来源")]
        public string eyes;
        [InspectorName("眼透范围")]
        public string eyeReveal;
        [InspectorName("配件遮罩")]
        public string accessory;
        [InspectorName("增强轮廓来源")]
        public string enhancedOutline;
        [HideInInspector] public string reserved;

        private void Reset() => objectGroup = GetComponentInParent<HoObjectBufferGroup>();
        private void OnEnable() => HoACSurfacePublicationPass.Register(this, () => objectGroup, SelectionForLane);
        private void OnDisable() => HoACSurfacePublicationPass.Unregister(this);
        private void OnValidate() => HoACSurfacePublicationPass.Invalidate();

        private string SelectionForLane(int lane) => lane switch
        {
            0 => subjectOutline,
            1 => face,
            2 => frontHair,
            3 => eyes,
            4 => eyeReveal,
            5 => accessory,
            6 => enhancedOutline,
            7 => reserved,
            _ => null,
        };
    }
}
