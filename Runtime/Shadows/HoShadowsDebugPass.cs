using System.Runtime.CompilerServices;
using lilToon.URP.Extensions.Debugging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Shadows
{
    /// <summary>Reads this camera's opaque shadow products and uses the shared debug presentation pass.</summary>
    internal sealed class HoShadowsDebugPass : HoDebugRenderPass
    {
        private static readonly ProfilingSampler Sampler = HoDebugPerformanceRegistry.GetSampler(HoShadowsDebugViewInfo.PassName);
        private static readonly int MainId = Shader.PropertyToID("_HoShadowsDebugMain");
        private static readonly int CharacterId = Shader.PropertyToID("_HoShadowsDebugCharacter");
        private static readonly int AdditionalId = Shader.PropertyToID("_HoShadowsDebugAdditional");
        private static readonly int RayTracedId = Shader.PropertyToID("_HoShadowsDebugRayTraced");
        private static readonly int DepthId = Shader.PropertyToID("_HoShadowsDebugDepth");
        private static readonly int SettingsId = Shader.PropertyToID("_HoShadowsDebugSettings");
        private static readonly int TextureSizeId = Shader.PropertyToID("_HoShadowsDebugTextureSize");

        private readonly Material material;
        private readonly ConditionalWeakTable<Camera, Selection> selections = new();

        private sealed class Selection
        {
            public HoShadowsDebugMode mode;
            public int additionalSlot;
        }

        private sealed class PassData
        {
            public Material material;
            public TextureHandle main, character, additional, rayTraced, depth;
            public Vector4 settings, textureSize;
        }

        internal HoShadowsDebugPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        internal void Enqueue(ScriptableRenderer renderer, Camera camera, HoShadowsDebugMode mode, int additionalLightSlot)
        {
            if (camera == null || material == null || !material.shader.isSupported || mode == HoShadowsDebugMode.Off
                || (GraphicsSettings.TryGetRenderPipelineSettings<RenderGraphSettings>(out var graphSettings)
                    && graphSettings.enableRenderCompatibilityMode))
                return;

            var selection = selections.GetOrCreateValue(camera);
            selection.mode = mode;
            selection.additionalSlot = additionalLightSlot;
            base.Enqueue(renderer, camera, HoShadowsDebugViewInfo.Performance);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var camera = frameData.Get<UniversalCameraData>().camera;
            if (camera == null || !selections.TryGetValue(camera, out var selection))
                return;

            selections.Remove(camera);
            int cameraId = camera.GetInstanceID();
            TextureHandle main = default, character = default, additional = default, rayTraced = default, depth = default;
            int additionalSlice = -1, raySlice = -1;
            bool isAdditional = selection.mode is HoShadowsDebugMode.AdditionalVisibility or HoShadowsDebugMode.AdditionalSource;
            bool usesRayTraced = isAdditional || selection.mode is HoShadowsDebugMode.FullMainVisibility or HoShadowsDebugMode.FullMainSource;
            int shaderLightIndex = HoRayTracedScreenShadowPass.MainLightIndex;

            if (isAdditional && frameData.Contains<HoAdditionalShadowFrameData>())
            {
                var frame = frameData.Get<HoAdditionalShadowFrameData>();
                if (frame.CameraInstanceId == cameraId && frame.Visibility.IsValid() && frame.SurfaceDepth.IsValid()
                    && (uint)selection.additionalSlot < (uint)frame.Count)
                {
                    additional = frame.Visibility;
                    depth = frame.SurfaceDepth;
                    additionalSlice = selection.additionalSlot;
                    shaderLightIndex = frame.GetShaderLightIndex(additionalSlice);
                }
            }
            else if (!isAdditional && frameData.Contains<HoNativeMainShadowFrameData>())
            {
                var frame = frameData.Get<HoNativeMainShadowFrameData>();
                if (frame.CameraInstanceId == cameraId && frame.IsValid && frame.SurfaceDepth.IsValid())
                {
                    main = frame.Visibility;
                    character = frame.CharacterVisibility;
                    depth = frame.SurfaceDepth;
                }
            }

            if (usesRayTraced && (!isAdditional || additionalSlice >= 0) && frameData.Contains<HoRayTracedScreenShadowFrameData>())
            {
                var frame = frameData.Get<HoRayTracedScreenShadowFrameData>();
                if (frame.CameraInstanceId == cameraId && frame.Visibility.IsValid() && frame.SurfaceDepth.IsValid())
                {
                    for (int slice = 0; slice < frame.Count; slice++)
                    {
                        if (frame.GetLightIndex(slice) != shaderLightIndex)
                            continue;
                        rayTraced = frame.Visibility;
                        raySlice = slice;
                        if (!depth.IsValid()) depth = frame.SurfaceDepth;
                        break;
                    }
                }
            }

            TextureHandle destination = CreateDebugTarget(graph, frameData);
            Vector2Int size = DebugSize(graph, destination);
            Vector2Int sourceSize = depth.IsValid() ? DebugSize(graph, depth) : Vector2Int.one;
            using var builder = graph.AddRasterRenderPass<PassData>(HoShadowsDebugViewInfo.PassName, out var pass, Sampler);
            pass.material = material;
            pass.main = main;
            pass.character = character;
            pass.additional = additional;
            pass.rayTraced = rayTraced;
            pass.depth = depth;
            int available = (depth.IsValid() ? 1 : 0) | (main.IsValid() ? 2 : 0) | (character.IsValid() ? 4 : 0);
            pass.settings = new Vector4((int)selection.mode, additionalSlice, raySlice, available);
            pass.textureSize = new Vector4(sourceSize.x, sourceSize.y, 1f / Mathf.Max(1, size.x), 1f / Mathf.Max(1, size.y));
            if (main.IsValid()) builder.UseTexture(main, AccessFlags.Read);
            if (character.IsValid()) builder.UseTexture(character, AccessFlags.Read);
            if (additional.IsValid()) builder.UseTexture(additional, AccessFlags.Read);
            if (rayTraced.IsValid()) builder.UseTexture(rayTraced, AccessFlags.Read);
            if (depth.IsValid()) builder.UseTexture(depth, AccessFlags.Read);
            builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
            {
                var properties = context.renderGraphPool.GetTempMaterialPropertyBlock();
                properties.SetVector(SettingsId, data.settings);
                properties.SetVector(TextureSizeId, data.textureSize);
                if (data.main.IsValid()) properties.SetTexture(MainId, (Texture)data.main);
                if (data.character.IsValid()) properties.SetTexture(CharacterId, (Texture)data.character);
                if (data.additional.IsValid()) properties.SetTexture(AdditionalId, (Texture)data.additional);
                if (data.rayTraced.IsValid()) properties.SetTexture(RayTracedId, (Texture)data.rayTraced);
                if (data.depth.IsValid()) properties.SetTexture(DepthId, (Texture)data.depth);
                CoreUtils.DrawFullScreen(context.cmd, data.material, properties);
            });
        }
    }
}
