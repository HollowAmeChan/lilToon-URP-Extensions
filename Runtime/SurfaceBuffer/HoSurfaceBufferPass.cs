#pragma warning disable CS0618, CS0672

using Unity.Collections;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.GeometryBuffer;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.SurfaceBuffer
{
    /// <summary>
    /// SB 的数值 pass：六张数值图（含 HDR Emission）+ owner，共七个 MRT。
    /// <list type="bullet">
    /// <item>数值深度供消费者验证表面关联。只在合格相机上借用已就绪的不透明预通道深度。</item>
    /// <item>**透明不生产**：队列上限压在上不透明段末尾（多层透明没有唯一表面真值，<see cref="HoSurfaceBufferSettings.maxRenderQueue"/>）。</item>
    /// <item>**owner = RSUV 的低 16 bit**（与 OB 写的 `partId` 同一个值），所以 AC 能用它跟 OB 层 0 的 IdentityId 逐像素对齐。</item>
    /// </list>
    /// </summary>
    internal sealed class HoSurfaceBufferPass : ScriptableRenderPass
    {
        private static readonly ProfilingSampler ProfilingSampler = HoDebugPerformanceRegistry.GetSampler("Ho-SurfaceBuffer");
        private static readonly Color[] ClearColors = new Color[HoSurfaceBufferShaderConstants.ValueAttachmentCount];
        private static readonly ShaderTagId[] CameraDepthStateTags = { ShaderTagId.none };
        private static readonly RenderStateBlock[] CameraDepthStates =
        {
            new RenderStateBlock(RenderStateMask.Depth | RenderStateMask.Stencil)
            {
                depthState = new DepthState(false, CompareFunction.Equal),
                stencilState = default
            }
        };

        private HoSurfaceBufferSettings settings;
        private FilteringSettings filteringSettings;
        private RenderStateBlock renderStateBlock;
        private bool compatibilityRequested;

        // 兼容（非 RenderGraph）路径的常驻目标。
        private RTHandle colorTexture;
        private RTHandle emissionTexture;
        private RTHandle normalTexture;
        private RTHandle materialTexture;
        private RTHandle reflectionTexture;
        private RTHandle classificationTexture;
        private RTHandle ownerTexture;
        private RTHandle depthTexture;
        private readonly RenderTargetIdentifier[] colorIdentifiers = new RenderTargetIdentifier[HoSurfaceBufferShaderConstants.ValueAttachmentCount];
        private readonly RTHandle[] colorAttachments = new RTHandle[HoSurfaceBufferShaderConstants.ValueAttachmentCount];

        private sealed class SurfacePassData
        {
            public RendererListHandle rendererList;
            public TextureHandle colorTexture;
            public TextureHandle emissionTexture;
            public TextureHandle normalTexture;
            public TextureHandle materialTexture;
            public TextureHandle reflectionTexture;
            public TextureHandle classificationTexture;
            public TextureHandle ownerTexture;
            public TextureHandle depthTexture;
        }

        public HoSurfaceBufferPass()
        {
            renderStateBlock = new RenderStateBlock(RenderStateMask.Nothing);
        }

        public void Setup(HoSurfaceBufferSettings settings, in FilteringSettings filteringSettings)
        {
            this.settings = settings;
            this.filteringSettings = filteringSettings;
            renderPassEvent = settings != null ? settings.passEvent : RenderPassEvent.BeforeRenderingOpaques;
            ConfigureInput(ScriptableRenderPassInput.None);
        }

        public void Dispose()
        {
            ReleaseCompatibilityResources();
        }

        public void ReleaseCompatibilityResources()
        {
            if (CompatibilityDepthTexture == depthTexture && depthTexture != null) ResetGlobalState();
            colorTexture?.Release();
            emissionTexture?.Release();
            normalTexture?.Release();
            materialTexture?.Release();
            reflectionTexture?.Release();
            classificationTexture?.Release();
            ownerTexture?.Release();
            depthTexture?.Release();
            colorTexture = null;
            emissionTexture = null;
            normalTexture = null;
            materialTexture = null;
            reflectionTexture = null;
            classificationTexture = null;
            ownerTexture = null;
            depthTexture = null;
        }

        internal static void ResetGlobalState()
        {
            CompatibilityProduced = false;
            Shader.SetGlobalFloat(HoSurfaceBufferShaderConstants.ActiveId, 0.0f);
            Shader.SetGlobalFloat(HoSurfaceBufferShaderConstants.UnifiedPackingId, 0.0f);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ColorTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.EmissionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.DepthTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.NormalTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.MaterialTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ReflectionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.ClassificationTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoSurfaceBufferShaderConstants.OwnerTextureId, Texture2D.blackTexture);
            CompatibilityDepthTexture = null;
            CompatibilityWriterTexture = null;
            CompatibilitySource = null;
        }
        internal static bool CompatibilityProduced { get; private set; }
        internal static RTHandle CompatibilityDepthTexture { get; private set; }
        internal static RTHandle CompatibilityWriterTexture { get; private set; }
        internal static HoSurfaceBufferPass CompatibilitySource { get; private set; }
        internal RTHandle ColorTexture => colorTexture;
        internal RTHandle NormalTexture => normalTexture;
        internal RTHandle MaterialTexture => materialTexture;
        internal RTHandle ReflectionTexture => reflectionTexture;
        internal RTHandle OwnerTexture => ownerTexture;

        // ------------------------------------------------------------------ 兼容（非 RenderGraph）路径

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            compatibilityRequested = TryGetDemand(camera, out HoAttributeCompositeDemandSnapshot demand);
            if (!compatibilityRequested)
            {
                // A demanded camera may have used this same pass earlier. Leave its cached targets
                // untouched for reuse, but remove the MRT override from this camera's pass setup.
                ResetTarget();
                return;
            }

            RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;

            AllocateIfNeeded(ref colorTexture, descriptor, HoSurfaceBufferFormatUtility.GetColorGraphicsFormat(), HoSurfaceBufferShaderConstants.ColorTextureName);
            AllocateIfNeeded(ref emissionTexture, descriptor, HoSurfaceBufferFormatUtility.GetEmissionGraphicsFormat(), HoSurfaceBufferShaderConstants.EmissionTextureName);
            AllocateIfNeeded(ref normalTexture, descriptor, HoSurfaceBufferFormatUtility.GetNormalGraphicsFormat(demand?.NeedsHighPrecisionSurfaceNormal == true), HoSurfaceBufferShaderConstants.NormalTextureName);
            AllocateIfNeeded(ref materialTexture, descriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.MaterialTextureName);
            AllocateIfNeeded(ref reflectionTexture, descriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.ReflectionTextureName);
            AllocateIfNeeded(ref classificationTexture, descriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.ClassificationTextureName);
            AllocateIfNeeded(ref ownerTexture, descriptor, HoSurfaceBufferFormatUtility.GetOwnerGraphicsFormat(), HoSurfaceBufferShaderConstants.OwnerTextureName);

            RenderTextureDescriptor depthDescriptor = descriptor;
            depthDescriptor.graphicsFormat = GraphicsFormat.None;
            depthDescriptor.depthStencilFormat = HoSurfaceBufferFormatUtility.GetDepthStencilFormat(renderingData.cameraData.cameraTargetDescriptor);
            RenderingUtils.ReAllocateIfNeeded(ref depthTexture, depthDescriptor, FilterMode.Point, TextureWrapMode.Clamp, name: HoSurfaceBufferShaderConstants.DepthTextureName);
            colorAttachments[HoSurfaceBufferShaderConstants.ColorAttachment] = colorTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.EmissionAttachment] = emissionTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.NormalAttachment] = normalTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.MaterialAttachment] = materialTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.ReflectionAttachment] = reflectionTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.ClassificationAttachment] = classificationTexture;
            colorAttachments[HoSurfaceBufferShaderConstants.OwnerAttachment] = ownerTexture;
            // Keep URP's attachment cache in sync with this private MRT. A raw
            // SetRenderTarget alone lets subsequent opaque draws overwrite SB
            // when the camera switches to an intermediate colour attachment.
            ConfigureTarget(colorAttachments, depthTexture);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!compatibilityRequested || colorTexture == null || depthTexture == null)
            {
                return;
            }

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, ProfilingSampler))
            {
                colorIdentifiers[HoSurfaceBufferShaderConstants.ColorAttachment] = colorTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.EmissionAttachment] = emissionTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.NormalAttachment] = normalTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.MaterialAttachment] = materialTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.ReflectionAttachment] = reflectionTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.ClassificationAttachment] = classificationTexture.nameID;
                colorIdentifiers[HoSurfaceBufferShaderConstants.OwnerAttachment] = ownerTexture.nameID;

                cmd.SetRenderTarget(colorIdentifiers, depthTexture.nameID);
                cmd.ClearRenderTarget(RTClearFlags.All, ClearColors, 1.0f, 0);
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();

                DrawingSettings drawingSettings = new DrawingSettings(HoSurfaceBufferShaderConstants.ShaderTagId, new SortingSettings(renderingData.cameraData.camera) { criteria = SortingCriteria.CommonOpaque })
                {
                    perObjectData = renderingData.perObjectData,
                    enableDynamicBatching = renderingData.supportsDynamicBatching,
                    enableInstancing = true
                };

                cmd.SetGlobalFloat(HoSurfaceBufferShaderConstants.ActiveId, 1.0f);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.ColorTextureId, colorTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.EmissionTextureId, emissionTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.DepthTextureId, depthTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.NormalTextureId, normalTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.MaterialTextureId, materialTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.ReflectionTextureId, reflectionTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.ClassificationTextureId, classificationTexture.nameID);
                cmd.SetGlobalTexture(HoSurfaceBufferShaderConstants.OwnerTextureId, ownerTexture.nameID);
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                context.DrawRenderers(renderingData.cullResults, ref drawingSettings, ref filteringSettings, ref renderStateBlock);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
            CompatibilityProduced = true;
            CompatibilityDepthTexture = depthTexture;
            CompatibilityWriterTexture = emissionTexture;
            CompatibilitySource = this;
        }

        // ------------------------------------------------------------------ RenderGraph 路径

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            ReleaseCompatibilityResources();
            if (frameData.GetOrCreate<HoSurfaceBufferRenderGraphResources>().unifiedOpaque)
                return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!TryGetDemand(cameraData.camera, out HoAttributeCompositeDemandSnapshot demand))
            {
                return;
            }

            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();

            TextureHandle color = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetColorGraphicsFormat(), HoSurfaceBufferShaderConstants.ColorTextureName);
            TextureHandle emission = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetEmissionGraphicsFormat(), HoSurfaceBufferShaderConstants.EmissionTextureName);
            TextureHandle normal = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetNormalGraphicsFormat(demand?.NeedsHighPrecisionSurfaceNormal == true), HoSurfaceBufferShaderConstants.NormalTextureName);
            TextureHandle material = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.MaterialTextureName);
            TextureHandle reflection = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.ReflectionTextureName);
            TextureHandle classification = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(), HoSurfaceBufferShaderConstants.ClassificationTextureName);
            TextureHandle owner = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetOwnerGraphicsFormat(), HoSurfaceBufferShaderConstants.OwnerTextureName);

            TextureDesc depthDescriptor = new TextureDesc(cameraData.cameraTargetDescriptor.width, cameraData.cameraTargetDescriptor.height)
            {
                name = HoSurfaceBufferShaderConstants.DepthTextureName,
                format = GraphicsFormat.None,
                dimension = cameraData.cameraTargetDescriptor.dimension,
                slices = cameraData.cameraTargetDescriptor.volumeDepth,
                depthBufferBits = DepthBits.Depth24,
                clearBuffer = true,
                msaaSamples = MSAASamples.None,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useDynamicScale = cameraData.cameraTargetDescriptor.useDynamicScale,
                useDynamicScaleExplicit = cameraData.cameraTargetDescriptor.useDynamicScaleExplicit,
                vrUsage = cameraData.cameraTargetDescriptor.vrUsage
            };
            TextureHandle cameraDepth = settings.reuseCameraDepth
                ? GetReusableCameraDepth(renderGraph, frameData, cameraData, depthDescriptor)
                : TextureHandle.nullHandle;
            bool useCameraDepth = cameraDepth.IsValid();
            TextureHandle depth = useCameraDepth ? cameraDepth : renderGraph.CreateTexture(depthDescriptor);

            DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                new System.Collections.Generic.List<ShaderTagId> { HoSurfaceBufferShaderConstants.ShaderTagId },
                renderingData,
                cameraData,
                lightData,
                SortingCriteria.CommonOpaque);
            RendererListParams rendererListParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);

            string passName = useCameraDepth ? "Ho-SurfaceBuffer Surface (Camera Depth)" : "Ho-SurfaceBuffer Surface";
            using (var builder = renderGraph.AddRasterRenderPass<SurfacePassData>(passName, out SurfacePassData passData, ProfilingSampler))
            {
                passData.rendererList = CreateRendererList(renderGraph, rendererListParams, useCameraDepth);
                passData.colorTexture = color;
                passData.emissionTexture = emission;
                passData.normalTexture = normal;
                passData.materialTexture = material;
                passData.reflectionTexture = reflection;
                passData.classificationTexture = classification;
                passData.ownerTexture = owner;
                passData.depthTexture = depth;

                builder.UseRendererList(passData.rendererList);
                // Geometry and cutout do not overwrite every pixel. Preserve
                // the descriptor clear so every MRT starts at zero on reuse.
                builder.SetRenderAttachment(color, HoSurfaceBufferShaderConstants.ColorAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(emission, HoSurfaceBufferShaderConstants.EmissionAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(normal, HoSurfaceBufferShaderConstants.NormalAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(material, HoSurfaceBufferShaderConstants.MaterialAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(reflection, HoSurfaceBufferShaderConstants.ReflectionAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(classification, HoSurfaceBufferShaderConstants.ClassificationAttachment, AccessFlags.Write);
                builder.SetRenderAttachment(owner, HoSurfaceBufferShaderConstants.OwnerAttachment, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, useCameraDepth ? AccessFlags.Read : AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(color, HoSurfaceBufferShaderConstants.ColorTextureId);
                builder.SetGlobalTextureAfterPass(emission, HoSurfaceBufferShaderConstants.EmissionTextureId);
                builder.SetGlobalTextureAfterPass(depth, HoSurfaceBufferShaderConstants.DepthTextureId);
                builder.SetGlobalTextureAfterPass(normal, HoSurfaceBufferShaderConstants.NormalTextureId);
                builder.SetGlobalTextureAfterPass(material, HoSurfaceBufferShaderConstants.MaterialTextureId);
                builder.SetGlobalTextureAfterPass(reflection, HoSurfaceBufferShaderConstants.ReflectionTextureId);
                builder.SetGlobalTextureAfterPass(classification, HoSurfaceBufferShaderConstants.ClassificationTextureId);
                builder.SetGlobalTextureAfterPass(owner, HoSurfaceBufferShaderConstants.OwnerTextureId);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (SurfacePassData data, RasterGraphContext context) =>
                {
                    // Attachment load actions clear all numeric targets and
                    // owner, including pixels discarded by the material.
                    context.cmd.SetGlobalFloat(HoSurfaceBufferShaderConstants.ActiveId, 1.0f);
                    context.cmd.DrawRendererList(data.rendererList);
                });
            }

            HoSurfaceBufferRenderGraphResources resources = frameData.GetOrCreate<HoSurfaceBufferRenderGraphResources>();
            resources.colorTexture = color;
            resources.emissionTexture = emission;
            resources.depthTexture = depth;
            resources.normalTexture = normal;
            resources.materialTexture = material;
            resources.reflectionTexture = reflection;
            resources.classificationTexture = classification;
            resources.ownerTexture = owner;

        }

        private TextureHandle GetReusableCameraDepth(RenderGraph graph, ContextContainer frame,
            UniversalCameraData camera, in TextureDesc privateDepth)
        {
            if (camera.camera == null || camera.renderType != CameraRenderType.Base || camera.xr.enabled
                || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)
                || camera.cameraTargetDescriptor.msaaSamples != 1 || camera.camera.rect != new Rect(0, 0, 1, 1)
                || privateDepth.dimension != TextureDimension.Tex2D || privateDepth.slices != 1
                || privateDepth.useDynamicScale || privateDepth.useDynamicScaleExplicit)
                return TextureHandle.nullHandle;

            var resources = frame.Get<UniversalResourceData>();
            var depth = resources.cameraDepthTexture;
            if (!resources.cameraDepthTexturePrepassProduced || !depth.IsValid() || depth.Equals(resources.activeDepthTexture))
                return TextureHandle.nullHandle;

            var descriptor = graph.GetTextureDesc(depth);
            if (descriptor.format != privateDepth.format || descriptor.width != privateDepth.width || descriptor.height != privateDepth.height
                || descriptor.dimension != privateDepth.dimension || descriptor.slices != privateDepth.slices
                || descriptor.msaaSamples != MSAASamples.None || descriptor.bindTextureMS
                || descriptor.useDynamicScale || descriptor.useDynamicScaleExplicit
                || HoSurfaceBufferStencilSafety.TryFindRisk(in filteringSettings, out _))
                return TextureHandle.nullHandle;
            return depth;
        }

        private static RendererListHandle CreateRendererList(RenderGraph graph, RendererListParams parameters, bool useCameraDepth)
        {
            if (!useCameraDepth)
                return graph.CreateRendererList(parameters);

            // The camera attachment is read-only. The caller has already
            // verified that the potentially drawn materials don't need stencil.
            using var tags = new NativeArray<ShaderTagId>(CameraDepthStateTags, Allocator.Temp);
            using var states = new NativeArray<RenderStateBlock>(CameraDepthStates, Allocator.Temp);
            parameters.tagValues = tags;
            parameters.stateBlocks = states;
            return graph.CreateRendererList(parameters);
        }

        private bool TryGetDemand(Camera camera, out HoAttributeCompositeDemandSnapshot demand)
        {
            demand = HoAttributeCompositeConsumerRegistry.Freeze(camera);
            if (settings?.enabled == true && (settings.alwaysProduce || demand?.NeedsMaterialSurface == true))
            {
                HoDebugPerformanceRegistry.TrackPass(camera, this, HoGeometryBufferDebugViewInfo.Performance);
                return true;
            }

            ResetGlobalState();
            return false;
        }

        internal static TextureHandle CreateTexture(RenderGraph renderGraph, RenderTextureDescriptor cameraTextureDescriptor, GraphicsFormat format, string name)
        {
            TextureDesc descriptor = new TextureDesc(cameraTextureDescriptor.width, cameraTextureDescriptor.height)
            {
                name = name,
                format = format,
                dimension = cameraTextureDescriptor.dimension,
                slices = cameraTextureDescriptor.volumeDepth,
                depthBufferBits = 0,
                // 数值图单采样：材质值属于最近的那个面（SB 架构 §1.2），MSAA resolve 会把两个面平均掉。
                msaaSamples = MSAASamples.None,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                bindTextureMS = false,
                useDynamicScale = cameraTextureDescriptor.useDynamicScale,
                useDynamicScaleExplicit = cameraTextureDescriptor.useDynamicScaleExplicit,
                vrUsage = cameraTextureDescriptor.vrUsage
            };
            return renderGraph.CreateTexture(descriptor);
        }

        private static void AllocateIfNeeded(ref RTHandle target, RenderTextureDescriptor descriptor, GraphicsFormat format, string name)
        {
            RenderTextureDescriptor targetDescriptor = descriptor;
            targetDescriptor.graphicsFormat = format;
            RenderingUtils.ReAllocateIfNeeded(ref target, targetDescriptor, FilterMode.Point, TextureWrapMode.Clamp, name: name);
        }
    }
}
