using lilToon.URP.Extensions.Debugging;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    public static class HoGeometryBufferDebugViewInfo
    {
        public static readonly HoDebugPerformanceInfo Performance = HoDebugPerformanceRegistry.Register(
            "GeometryBuffer", "GeoBuffer", "Ho-GeometryBuffer Output", "Ho-GeometryBuffer Sky", "Ho-GeometryBuffer Debug",
            "Ho-SurfaceBuffer", "Ho-SurfaceBuffer Semantic", "Ho-Surface Semantic Association", "Ho-SurfaceBuffer Debug");

        private const string FeatureName = "GeometryBuffer";
        private const string ShaderName = "Hidden/lilToon/URP/GeometryBuffer/DebugView";
        private const string ShaderAssetPath = "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/GeometryBuffer/Shaders/Debug/HoGeometryBufferDebug.shader";
        private const string MissingFallback = "GeometryBuffer debug view is skipped when the feature-local debug shader is missing.";

        public static readonly HoDebugViewInfo[] Views =
        {
            View("geometry.coverage", "Cover", HoGeometryBufferDebugMode.Coverage),
            View("geometry.linear-depth", "Depth", HoGeometryBufferDebugMode.LinearDepth),
            View("geometry.world-normal", "Normal", HoGeometryBufferDebugMode.WorldNormal),
            View("geometry.normal-validity", "NValid", HoGeometryBufferDebugMode.NormalValidity),
            View("geometry.outline-normal", "OLNormal", HoGeometryBufferDebugMode.OutlineNormal),
            View("geometry.outline-linear-depth", "OLDepth", HoGeometryBufferDebugMode.OutlineLinearDepth),
            View("geometry.sky-radiance", "Sky", HoGeometryBufferDebugMode.SkyRadiance),
            View("geometry.sky-contribution", "SkyA", HoGeometryBufferDebugMode.SkyContribution)
        };

        private static HoDebugViewInfo View(string viewId, string shortName, HoGeometryBufferDebugMode mode)
        {
            return new HoDebugViewInfo(FeatureName, viewId, shortName, (int)mode, ShaderName, ShaderAssetPath, true, MissingFallback, Performance);
        }
    }
}
