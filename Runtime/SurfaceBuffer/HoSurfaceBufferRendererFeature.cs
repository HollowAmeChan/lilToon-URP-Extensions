using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.SurfaceBuffer
{
    /// <summary>Serialized renderer entry read by the Geometry Buffer asset migration.</summary>
    [Obsolete("Migrate this renderer entry to Ho Geometry Buffer.")]
    public sealed class HoSurfaceBufferRendererFeature : ScriptableRendererFeature
    {
        [SerializeField]
        private HoSurfaceBufferSettings settings = new HoSurfaceBufferSettings();

        public HoSurfaceBufferSettings Settings => settings;

        public override void Create() { }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) { }
    }
}
