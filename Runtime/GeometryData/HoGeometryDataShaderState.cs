using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.GeometryData
{
    internal static class HoGeometryDataShaderState
    {
        private static GraphicsBuffer emptyBuffer;
        private static bool shuttingDown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitializePlayer()
        {
            Initialize();
            ReleasePublishedData();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BeforeSceneLoad() => ResetBindings();

        internal static void Initialize()
        {
            shuttingDown = false;
            RenderPipelineManager.beginCameraRendering -= ResetCamera;
            RenderPipelineManager.beginCameraRendering += ResetCamera;
            RenderPipelineManager.endCameraRendering -= ResetCamera;
            RenderPipelineManager.endCameraRendering += ResetCamera;
#if !UNITY_EDITOR
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;
#endif
            ResetBindings();
        }

        internal static void ReleasePublishedData()
        {
            HoOutlineDataRegistry.ReleaseResources();
            HoTensionDataRegistry.ReleaseResources();
        }

        internal static void Shutdown()
        {
            shuttingDown = true;
            RenderPipelineManager.beginCameraRendering -= ResetCamera;
            RenderPipelineManager.endCameraRendering -= ResetCamera;
            ReleasePublishedData();
            emptyBuffer?.Dispose();
            emptyBuffer = null;
        }

        private static void ResetCamera(ScriptableRenderContext context, Camera camera) => ResetBindings();

        internal static void ResetBindings()
        {
            BindEmpty(HoOutlineDataRegistry.EntriesId, HoOutlineDataRegistry.ValuesId,
                HoOutlineDataRegistry.CountId, HoOutlineDataRegistry.AvailableId);
            BindEmpty(HoTensionDataRegistry.EntriesId, HoTensionDataRegistry.ValuesId,
                HoTensionDataRegistry.CountId, HoTensionDataRegistry.AvailableId);
        }

        internal static void BindEmpty(int entriesId, int valuesId, int countId, int availableId)
        {
            Shader.SetGlobalFloat(availableId, 0);
            Shader.SetGlobalInt(countId, 0);
            if (shuttingDown || SystemInfo.graphicsShaderLevel < 45 ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

            // The entries and values both have a 16-byte stride. D3D12 requires
            // valid SRVs even when the shader branches away from these reads.
            if (emptyBuffer == null || !emptyBuffer.IsValid())
            {
                emptyBuffer?.Dispose();
                emptyBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 16)
                    { name = "Ho-GD Empty Data" };
                emptyBuffer.SetData(new[] { Vector4.zero });
            }
            Shader.SetGlobalBuffer(entriesId, emptyBuffer);
            Shader.SetGlobalBuffer(valuesId, emptyBuffer);
        }
    }
}
