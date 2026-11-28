using UnityEngine;

namespace lilToon.URP.Extensions.PlanarReflection
{
    public static class HoPlanarReflectionRuntimeDiagnostics
    {
        public static bool TryGetProbeSnapshot(Camera camera, out HoPlanarReflectionProbeSnapshot snapshot) =>
            HoPlanarReflectionProbeScheduler.TryGetSnapshot(camera, out snapshot);

        public static bool TryGetProbeTexture(Camera camera, HoPlanarReflectionProbe probe, out RenderTexture texture) =>
            HoPlanarReflectionProbeScheduler.TryGetTexture(camera, probe, out texture);
    }

    public readonly struct HoPlanarReflectionProbeSnapshot
    {
        public readonly int Candidates;
        public readonly int Selected;
        public readonly int CapturesThisFrame;
        public readonly int CacheHits;
        public readonly int OpaqueBindings;
        public readonly int TransparentBindings;

        internal HoPlanarReflectionProbeSnapshot(int candidates, int selected, int captures, int cacheHits,
            int opaqueBindings, int transparentBindings)
        {
            Candidates = candidates;
            Selected = selected;
            CapturesThisFrame = captures;
            CacheHits = cacheHits;
            OpaqueBindings = opaqueBindings;
            TransparentBindings = transparentBindings;
        }
    }
}
