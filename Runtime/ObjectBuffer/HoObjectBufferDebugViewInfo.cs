using lilToon.URP.Extensions.Debugging;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    public static class HoObjectBufferDebugViewInfo
    {
        public static readonly HoDebugPerformanceInfo Performance = HoDebugPerformanceRegistry.Register(
            "Region Mask", "RegionMask", "Ho-ObjectBuffer Output", "Ho-ObjectBuffer MSAA Resolve", "Ho-ObjectBuffer Debug",
            "Ho Region Mask Publish Surface Queries", "Ho Region Mask Screen Resolve", "Ho Region Mask Query Debug",
            "Ho Region Mask Material Semantics", "Ho Region Mask Material Association");

        private const string FeatureName = "Region Mask";
        private const string ShaderName = "Hidden/lilToon/URP/ObjectBuffer/DebugView";
        private const string ShaderAssetPath = "Packages/jp.lilxyzw.liltoon.urp.extensions/Runtime/ObjectBuffer/Shaders/Debug/HoObjectBufferDebug.shader";
        private const string MissingFallback = "Region Mask 调试着色器不可用。";

        /// <summary>
        /// 每个通道都要有视图（OB 架构 §5.9①）：没有视图的成本与错误都只能在 Frame Debugger 里猜。
        /// ID 视图按 palette 的显示色上色，所以"未注册"会直接显示成洋红的 unknown 行。
        /// </summary>
        public static readonly HoDebugViewInfo[] Views =
        {
            View("object.id0", "ID0", HoObjectBufferDebugMode.Id0),
            View("object.id1", "ID1", HoObjectBufferDebugMode.Id1),
            View("object.id2", "ID2", HoObjectBufferDebugMode.Id2),
            View("object.id3", "ID3", HoObjectBufferDebugMode.Id3),
            View("object.coverage-total", "Cov", HoObjectBufferDebugMode.CoverageTotal),
            View("object.coverage-layers", "CovL", HoObjectBufferDebugMode.CoverageLayers),
            View("object.selection", "Sel", HoObjectBufferDebugMode.Selection),
            View("object.palette-row", "Pal", HoObjectBufferDebugMode.PaletteRow),
            View("object.valid", "Valid", HoObjectBufferDebugMode.Valid),
            View("object.sample-count", "N", HoObjectBufferDebugMode.SampleCount)
        };

        private static HoDebugViewInfo View(string viewId, string shortName, HoObjectBufferDebugMode mode)
        {
            return new HoDebugViewInfo(FeatureName, viewId, shortName, (int)mode, ShaderName, ShaderAssetPath, true, MissingFallback, Performance);
        }
    }
}
