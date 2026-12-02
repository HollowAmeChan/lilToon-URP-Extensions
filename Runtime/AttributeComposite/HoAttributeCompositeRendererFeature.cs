using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>Serialized asset source for the Region Mask migration.</summary>
    [Obsolete("Migrate this renderer entry to Ho Region Mask.")]
    public sealed class HoAttributeCompositeRendererFeature : ScriptableRendererFeature
    {
        [SerializeField]
        private HoAttributeCompositeSettings settings = new HoAttributeCompositeSettings();

        public HoAttributeCompositeSettings Settings => settings;

        public override void Create() { }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) { }
    }
}
