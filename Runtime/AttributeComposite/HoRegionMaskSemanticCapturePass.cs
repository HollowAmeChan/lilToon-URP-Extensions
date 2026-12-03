#pragma warning disable CS0618, CS0672

using System.Collections.Generic;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>
    /// Captures the material-supplied qualifiers for Region Mask.
    /// The owner and four RGBA8 attachments carry eight single-sample lanes.
    /// A zero semantic ID means unwritten; a matching ID with zero weight is explicitly written.
    /// </summary>
    internal sealed class HoRegionMaskSemanticCapturePass : ScriptableRenderPass
    {
        private static readonly ProfilingSampler ProfilingSampler = lilToon.URP.Extensions.Debugging.HoDebugPerformanceRegistry.GetSampler("Ho Region Mask Material Semantics");
        private static readonly Vector4[] LaneIds = new Vector4[2];
        private static readonly Vector4[] LaneTagMasks = new Vector4[2];

        private HoSurfaceBufferSettings settings;
        private FilteringSettings filteringSettings;
        private RenderStateBlock renderStateBlock;

        /// <summary>本帧这趟有没有产出（AC 的兼容路径拿不到纹理句柄，只能问这里）。</summary>
        internal static bool LastProduced { get; private set; }

        // 兼容（非 RenderGraph）路径的常驻目标。
        private RTHandle ownerTexture;
        private readonly RTHandle[] laneTextures = new RTHandle[HoRegionMaskSemanticShaderConstants.SemanticLaneTextureCount];
        private RTHandle depthTexture;
        private readonly RenderTargetIdentifier[] colorIdentifiers = new RenderTargetIdentifier[HoRegionMaskSemanticShaderConstants.SemanticAttachmentCount];

        private sealed class SemanticPassData
        {
            public RendererListHandle rendererList;
            public TextureHandle ownerTexture;
            public TextureHandle laneTexture0;
            public TextureHandle laneTexture1;
            public TextureHandle laneTexture2;
            public TextureHandle laneTexture3;
            public TextureHandle depthTexture;
            public Vector4 laneIds0;
            public Vector4 laneIds1;
            public Vector4 laneTagMasks0;
            public Vector4 laneTagMasks1;
        }

        public HoRegionMaskSemanticCapturePass()
        {
            renderStateBlock = new RenderStateBlock(RenderStateMask.Nothing);
        }

        public void Setup(HoSurfaceBufferSettings settings, in FilteringSettings filteringSettings)
        {
            this.settings = settings;
            this.filteringSettings = filteringSettings;
            // Surface query inputs are published before the material writer. Readers use single-sample lanes.
            renderPassEvent = settings != null ? settings.passEvent : RenderPassEvent.BeforeRenderingOpaques;
            ConfigureInput(ScriptableRenderPassInput.None);
        }

        public void Dispose()
        {
            ReleaseCompatibilityResources();
        }

        public void ReleaseCompatibilityResources()
        {
            ownerTexture?.Release();
            for (int i = 0; i < laneTextures.Length; i++)
            {
                laneTextures[i]?.Release();
                laneTextures[i] = null;
            }

            depthTexture?.Release();
            ownerTexture = null;
            depthTexture = null;
        }

        internal static void ResetGlobalState()
        {
            LastProduced = false;
            Shader.SetGlobalFloat(HoRegionMaskSemanticShaderConstants.SemanticActiveId, 0.0f);
        }

        /// <summary>
        /// 按 `HoSemanticSchema` 摊平成 lane → (SemanticId, 物体位掩码)。
        /// **不缓存**：schema 将来变成可编辑资产后，缓存会悄悄变旧（一次 8×8 比较，不值得冒这个风险）。
        /// </summary>
        private static void BuildLaneUniforms()
        {
            IReadOnlyList<HoSemanticEntry> declarations = HoSemanticSchema.Declarations;
            int laneCount = HoRegionMaskSemanticShaderConstants.SemanticLaneCount;
            for (int lane = 0; lane < laneCount; lane++)
            {
                float semanticId = 0.0f;
                for (int i = 0; i < declarations.Count; i++)
                {
                    if (declarations[i].laneIndex == lane)
                    {
                        semanticId = declarations[i].semanticId;
                        break;
                    }
                }

                float tagMask = HoSemanticSchema.ObjectTagMaskForLane(lane);
                int group = lane / 4;
                int slot = lane % 4;
                LaneIds[group][slot] = semanticId;
                LaneTagMasks[group][slot] = tagMask;
            }
        }

        private static void ApplyGlobalState(CommandBuffer cmd)
        {
            BuildLaneUniforms();
            cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneIdsId0, LaneIds[0]);
            cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneIdsId1, LaneIds[1]);
            cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneTagMasksId0, LaneTagMasks[0]);
            cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneTagMasksId1, LaneTagMasks[1]);
            cmd.SetGlobalFloat(HoRegionMaskSemanticShaderConstants.SemanticActiveId, 1.0f);
        }

        // ------------------------------------------------------------------ 兼容（非 RenderGraph）路径

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            if (!HoAttributeCompositeConsumerRegistry.Freeze(renderingData.cameraData.camera).NeedsLegacySemantic)
            {
                ReleaseCompatibilityResources(); ResetGlobalState(); ResetTarget();
                return;
            }
            if (settings == null || !settings.enabled || !settings.enableSemanticLanes)
            {
                return;
            }

            RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            // 单采样（见 Setup 的说明）：不再按多重采样纹理绑定。
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;

            AllocateIfNeeded(ref ownerTexture, descriptor, HoSurfaceBufferFormatUtility.GetOwnerGraphicsFormat(), HoRegionMaskSemanticShaderConstants.SemanticOwnerTextureName);
            for (int i = 0; i < laneTextures.Length; i++)
            {
                AllocateIfNeeded(ref laneTextures[i], descriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(),
                    string.Format(HoRegionMaskSemanticShaderConstants.SemanticLaneTextureNameFormat, i));
            }

            RenderTextureDescriptor depthDescriptor = descriptor;
            depthDescriptor.graphicsFormat = GraphicsFormat.None;
            depthDescriptor.depthStencilFormat = HoSurfaceBufferFormatUtility.GetDepthStencilFormat(renderingData.cameraData.cameraTargetDescriptor);
            // 自用深度只当附件、没人读它 ⇒ 不按多重采样纹理绑（颜色的那几张才需要 bindMS）。
            depthDescriptor.bindMS = false;
            RenderingUtils.ReAllocateIfNeeded(ref depthTexture, depthDescriptor, FilterMode.Point, TextureWrapMode.Clamp, name: "_HoSurfaceSemanticDepth");
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            LastProduced = false;
            if (!HoAttributeCompositeConsumerRegistry.Freeze(renderingData.cameraData.camera).NeedsLegacySemantic) return;
            if (settings == null || !settings.enabled || !settings.enableSemanticLanes || ownerTexture == null || depthTexture == null)
            {
                return;
            }

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, ProfilingSampler))
            {
                colorIdentifiers[HoRegionMaskSemanticShaderConstants.SemanticOwnerAttachment] = ownerTexture.nameID;
                for (int i = 0; i < laneTextures.Length; i++)
                {
                    colorIdentifiers[HoRegionMaskSemanticShaderConstants.SemanticLaneAttachmentBase + i] = laneTextures[i].nameID;
                }

                cmd.SetRenderTarget(colorIdentifiers, depthTexture.nameID);
                cmd.ClearRenderTarget(RTClearFlags.All, Color.clear, 1.0f, 0);
                ApplyGlobalState(cmd);
                // 兼容路径的句柄是常驻 RTHandle，AC 那趟只认全局名 —— 在这里绑好。
                cmd.SetGlobalTexture(HoRegionMaskSemanticShaderConstants.SemanticOwnerTextureId, ownerTexture.nameID);
                for (int i = 0; i < laneTextures.Length; i++)
                {
                    cmd.SetGlobalTexture(HoRegionMaskSemanticShaderConstants.GetSemanticLaneTextureId(i), laneTextures[i].nameID);
                }

                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                LastProduced = true;

                DrawingSettings drawingSettings = new DrawingSettings(HoRegionMaskSemanticShaderConstants.SemanticShaderTagId, new SortingSettings(renderingData.cameraData.camera) { criteria = SortingCriteria.CommonOpaque })
                {
                    perObjectData = renderingData.perObjectData,
                    enableDynamicBatching = renderingData.supportsDynamicBatching,
                    enableInstancing = true
                };

                context.DrawRenderers(renderingData.cullResults, ref drawingSettings, ref filteringSettings, ref renderStateBlock);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        // ------------------------------------------------------------------ RenderGraph 路径

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            ReleaseCompatibilityResources();
            LastProduced = false;
            if (settings == null || !settings.enabled || !settings.enableSemanticLanes)
            {
                return;
            }

            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!HoAttributeCompositeConsumerRegistry.Freeze(cameraData.camera).NeedsLegacySemantic) return;
            UniversalLightData lightData = frameData.Get<UniversalLightData>();

            // 单采样（见 Setup 的说明）。
            MSAASamples msaaSamples = MSAASamples.None;

            TextureHandle owner = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetOwnerGraphicsFormat(), HoRegionMaskSemanticShaderConstants.SemanticOwnerTextureName, msaaSamples);
            TextureHandle[] lanes = new TextureHandle[HoRegionMaskSemanticShaderConstants.SemanticLaneTextureCount];
            for (int i = 0; i < lanes.Length; i++)
            {
                lanes[i] = CreateTexture(renderGraph, cameraData.cameraTargetDescriptor, HoSurfaceBufferFormatUtility.GetUnormGraphicsFormat(),
                    string.Format(HoRegionMaskSemanticShaderConstants.SemanticLaneTextureNameFormat, i), msaaSamples);
            }

            TextureDesc depthDescriptor = new TextureDesc(cameraData.cameraTargetDescriptor.width, cameraData.cameraTargetDescriptor.height)
            {
                name = "_HoSurfaceSemanticDepth",
                format = GraphicsFormat.None,
                depthBufferBits = DepthBits.Depth24,
                msaaSamples = msaaSamples,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useDynamicScale = cameraData.cameraTargetDescriptor.useDynamicScale,
                vrUsage = cameraData.cameraTargetDescriptor.vrUsage
            };
            TextureHandle depth = renderGraph.CreateTexture(depthDescriptor);

            DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                new List<ShaderTagId> { HoRegionMaskSemanticShaderConstants.SemanticShaderTagId },
                renderingData,
                cameraData,
                lightData,
                SortingCriteria.CommonOpaque);
            RendererListParams rendererListParams = new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings);

            BuildLaneUniforms();

            using (var builder = renderGraph.AddRasterRenderPass<SemanticPassData>("Ho Region Mask Material Semantics", out SemanticPassData passData, ProfilingSampler))
            {
                passData.rendererList = renderGraph.CreateRendererList(rendererListParams);
                passData.ownerTexture = owner;
                passData.laneTexture0 = lanes[0];
                passData.laneTexture1 = lanes[1];
                passData.laneTexture2 = lanes[2];
                passData.laneTexture3 = lanes[3];
                passData.depthTexture = depth;
                passData.laneIds0 = LaneIds[0];
                passData.laneIds1 = LaneIds[1];
                passData.laneTagMasks0 = LaneTagMasks[0];
                passData.laneTagMasks1 = LaneTagMasks[1];

                builder.UseRendererList(passData.rendererList);
                HoAttributeCompositeBindings.ReadSurfaceSemantics(builder, frameData.GetOrCreate<HoAttributeCompositeRenderGraphResources>());
                // Cutout and empty pixels leave these attachments untouched. Retain their
                // clear load actions because D3D12 native MRT does not reliably clear
                // every attachment from the explicit clear command alone.
                builder.SetRenderAttachment(owner, HoRegionMaskSemanticShaderConstants.SemanticOwnerAttachment, AccessFlags.Write);
                for (int i = 0; i < lanes.Length; i++)
                {
                    builder.SetRenderAttachment(lanes[i], HoRegionMaskSemanticShaderConstants.SemanticLaneAttachmentBase + i, AccessFlags.Write);
                }

                builder.SetRenderAttachmentDepth(depth, AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(owner, HoRegionMaskSemanticShaderConstants.SemanticOwnerTextureId);
                for (int i = 0; i < lanes.Length; i++)
                {
                    builder.SetGlobalTextureAfterPass(lanes[i], HoRegionMaskSemanticShaderConstants.GetSemanticLaneTextureId(i));
                }

                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (SemanticPassData data, RasterGraphContext context) =>
                {
                    // owner/lane 清 0；同时重置私有 depth/stencil，不能让池化附件的旧 stencil 剔除当前 writer。
                    context.cmd.ClearRenderTarget(RTClearFlags.All, Color.clear, 1.0f, 0);
                    context.cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneIdsId0, data.laneIds0);
                    context.cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneIdsId1, data.laneIds1);
                    context.cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneTagMasksId0, data.laneTagMasks0);
                    context.cmd.SetGlobalVector(HoRegionMaskSemanticShaderConstants.SemanticLaneTagMasksId1, data.laneTagMasks1);
                    context.cmd.SetGlobalFloat(HoRegionMaskSemanticShaderConstants.SemanticActiveId, 1.0f);
                    context.cmd.DrawRendererList(data.rendererList);
                });
            }

            LastProduced = true;

            HoRegionMaskSemanticResources resources = frameData.GetOrCreate<HoRegionMaskSemanticResources>();
            resources.semanticOwnerTexture = owner;
            for (int i = 0; i < lanes.Length; i++)
            {
                resources.semanticLaneTextures[i] = lanes[i];
            }
        }

        private static TextureHandle CreateTexture(RenderGraph renderGraph, RenderTextureDescriptor cameraTextureDescriptor, GraphicsFormat format, string name, MSAASamples msaaSamples)
        {
            TextureDesc descriptor = new TextureDesc(cameraTextureDescriptor.width, cameraTextureDescriptor.height)
            {
                name = name,
                format = format,
                dimension = cameraTextureDescriptor.dimension,
                slices = cameraTextureDescriptor.volumeDepth,
                depthBufferBits = 0,
                msaaSamples = msaaSamples,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                // 单采样（`msaaSamples = None`）：`bindTextureMS` 必须是 0，否则会被当成多重采样
                // 纹理绑到非多重采样采样器上，整张贴图被摘掉（与 OB 的写法同一条纪律）。
                bindTextureMS = msaaSamples != MSAASamples.None,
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
