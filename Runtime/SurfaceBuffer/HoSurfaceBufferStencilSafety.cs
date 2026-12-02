using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.SurfaceBuffer
{
    internal static class HoSurfaceBufferStencilSafety
    {
        private enum Writer { None, StencilFree, MaterialStencil, Unknown }

        private static readonly ShaderTagId LightMode = new ShaderTagId("LightMode");
        private static readonly int Compare = Shader.PropertyToID("_StencilComp");
        private static readonly int WriteMask = Shader.PropertyToID("_StencilWriteMask");
        private static readonly int Pass = Shader.PropertyToID("_StencilPass");
        private static readonly int Fail = Shader.PropertyToID("_StencilFail");
        private static readonly int ZFail = Shader.PropertyToID("_StencilZFail");
        private static readonly Dictionary<Shader, Writer> Writers = new Dictionary<Shader, Writer>();
        private static readonly ProfilerMarker Scan = new ProfilerMarker("Ho Surface Stencil Safety");

        public static bool TryFindRisk(in FilteringSettings filteringSettings, out string reason)
        {
            using var scope = Scan.Auto();
            RenderQueueRange queues = filteringSettings.renderQueueRange;
            Writers.Clear();
            try
            {
                // A native renderer list may contain procedural and batch submissions. A scene
                // Renderer scan cannot rule those out, so include loaded materials even if they
                // cannot be attached to a scene object in this camera. False positives keep D/S.
                foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (!material || material.renderQueue < queues.lowerBound || material.renderQueue > queues.upperBound)
                        continue;
                    Shader shader = material.shader;
                    if (!shader || !material.GetShaderPassEnabled(HoSurfaceBufferShaderConstants.ShaderPassName))
                        continue;
                    if (!Writers.TryGetValue(shader, out Writer writer))
                    {
                        writer = Classify(shader);
                        Writers.Add(shader, writer);
                    }
                    if (writer == Writer.Unknown || (writer == Writer.MaterialStencil && UsesStencil(material)))
                    {
                        reason = writer == Writer.Unknown ? "Unverified Surface writer: " + shader.name
                            : "Surface stencil: " + material.name;
                        return true;
                    }
                }
            }
            finally
            {
                Writers.Clear();
            }

            reason = null;
            return false;
        }

        private static Writer Classify(Shader shader)
        {
            for (int i = 0; i < shader.passCount; i++)
            {
                if (shader.FindPassTagValue(i, LightMode) != HoSurfaceBufferShaderConstants.ShaderTagId)
                    continue;

                // The bundled HoShader numeric passes below are the audited contract. Any
                // other shader with HoSurfaceBuffer may have hard-coded or inherited stencil.
                switch (shader.name)
                {
                    case "Ho/Environment/URP/Lit":
                        return Writer.StencilFree;
                    case "Ho/Cloth/URP/Cloth":
                    case "Ho/Hair/URP/Hair":
                    case "Ho/Skin/URP/Stylized":
                    case "Ho/Skin/URP/Eye":
                    case "Ho/Effect/URP/Layered Toon":
                        return Writer.MaterialStencil;
                    default:
                        return Writer.Unknown;
                }
            }
            return Writer.None;
        }

        private static bool UsesStencil(Material material)
        {
            if (!material.HasProperty(Compare) || !material.HasProperty(WriteMask) ||
                !material.HasProperty(Pass) || !material.HasProperty(Fail) || !material.HasProperty(ZFail))
                return true;

            float compare = material.GetFloat(Compare);
            if (compare != (int)CompareFunction.Always && compare != (int)CompareFunction.Disabled)
                return true;

            return material.GetFloat(WriteMask) != 0 &&
                (material.GetFloat(Pass) != (int)StencilOp.Keep || material.GetFloat(Fail) != (int)StencilOp.Keep ||
                 material.GetFloat(ZFail) != (int)StencilOp.Keep);
        }
    }
}
