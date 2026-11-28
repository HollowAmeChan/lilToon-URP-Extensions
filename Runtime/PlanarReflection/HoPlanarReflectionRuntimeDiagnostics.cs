using UnityEngine;

namespace lilToon.URP.Extensions.PlanarReflection
{
    public readonly struct HoPlanarReflectionRuntimeDiagnosticSnapshot
    {
        public readonly bool IsValid;
        public readonly int FrameCount;
        public readonly string CameraName;
        public readonly int SurfaceCount;
        public readonly int ActiveSurfaceCount;
        public readonly bool Ready;
        public readonly string Reason;

        internal HoPlanarReflectionRuntimeDiagnosticSnapshot(
            bool isValid,
            int frameCount,
            string cameraName,
            int surfaceCount,
            int activeSurfaceCount,
            bool ready,
            string reason)
        {
            IsValid = isValid;
            FrameCount = frameCount;
            CameraName = cameraName ?? string.Empty;
            SurfaceCount = surfaceCount;
            ActiveSurfaceCount = activeSurfaceCount;
            Ready = ready;
            Reason = reason ?? string.Empty;
        }
    }

    public static class HoPlanarReflectionRuntimeDiagnostics
    {
        private static HoPlanarReflectionRuntimeDiagnosticSnapshot currentSnapshot =
            new HoPlanarReflectionRuntimeDiagnosticSnapshot(false, 0, string.Empty, 0, 0, false, string.Empty);

        public static HoPlanarReflectionRuntimeDiagnosticSnapshot CurrentSnapshot => currentSnapshot;

        public static bool TryGetProbeSnapshot(Camera camera, out HoPlanarReflectionProbeSnapshot snapshot) =>
            HoPlanarReflectionProbeScheduler.TryGetSnapshot(camera, out snapshot);

        public static bool TryGetProbeTexture(Camera camera, HoPlanarReflectionProbe probe, out RenderTexture texture) =>
            HoPlanarReflectionProbeScheduler.TryGetTexture(camera, probe, out texture);

        internal static void Publish(Camera camera, HoPlanarReflectionRenderStats stats)
        {
            currentSnapshot = new HoPlanarReflectionRuntimeDiagnosticSnapshot(
                true,
                Time.frameCount,
                camera != null ? camera.name : "<no camera>",
                stats.SurfaceCount,
                stats.ActiveSurfaceCount,
                stats.ActiveSurfaceCount > 0,
                stats.Reason);
        }
    }

    public readonly struct HoPlanarReflectionProbeSnapshot
    {
        public readonly int Candidates;
        public readonly int Selected;
        public readonly int CapturesThisFrame;
        public readonly int CacheHits;
        public readonly int ReceiverDraws;
        public readonly int TransparentBindings;

        internal HoPlanarReflectionProbeSnapshot(int candidates, int selected, int captures, int cacheHits,
            int receiverDraws, int transparentBindings)
        {
            Candidates = candidates;
            Selected = selected;
            CapturesThisFrame = captures;
            CacheHits = cacheHits;
            ReceiverDraws = receiverDraws;
            TransparentBindings = transparentBindings;
        }
    }
}
