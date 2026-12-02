using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.CharacterShadow;
using lilToon.URP.Extensions.RTShadow;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.Shadows
{
    public sealed class HoNativeMainShadowFrameData : ContextItem
    {
        public TextureHandle Visibility { get; internal set; }
        public TextureHandle SurfaceDepth { get; internal set; }
        public TextureHandle CharacterVisibility { get; internal set; }
        public int CameraInstanceId { get; internal set; }
        public bool IsValid => Visibility.IsValid();

        public override void Reset()
        {
            Visibility = TextureHandle.nullHandle;
            SurfaceDepth = TextureHandle.nullHandle;
            CharacterVisibility = TextureHandle.nullHandle;
            CameraInstanceId = 0;
        }
    }

    [DisallowMultipleRendererFeature("Ho-Shadows")]
    public sealed class HoShadowsRendererFeature : ScriptableRendererFeature
    {
        [SerializeField, Range(0, 16)] private int additionalLightBudget = 4;
        [SerializeField] private bool earlyTransparentShadows;
        [SerializeField] private bool transparentEyeShadows;
        [SerializeField] private bool weightedOitShadows;
        [SerializeField] private bool managedCharacterShadows;
        [SerializeField] private HoShadowsCharacterSettings characterSettings = new();
        [SerializeField] private bool rayTracedShadows;
        [SerializeField] private HoRTShadowSettings rayTracedShadowSettings = new();
        [SerializeField] private RayTracingShader rayTracedShadowProgram;
        [SerializeField] private Shader rayVisibilityMaterial;
        [SerializeField] private ComputeShader rayShadowReconstruction;
        [SerializeField] private ComputeShader[] rayShadowReconstructionPasses;
        [SerializeField] private Shader rayShadowDebugShader;

        private Material resolveMaterial;
        private NativeMainShadowPass resolvePass;
        private Material characterMaterial;
        private HoCharacterScreenShadowPass characterPass;
        private Material additionalMaterial;
        private HoAdditionalScreenShadowPass additionalPass;
        private HoOpaqueScreenShadowBindingPass bindOpaque;
        private HoOpaqueScreenShadowBindingPass clearOpaque;
        private HoRTShadowProducer rayProducer;
        private Material rayResolveMaterial;
        private HoRayTracedScreenShadowPass rayResolvePass;
        private Material transparentMaterial;
        private Material transparentAdditionalMaterial;
        private HoTransparentShadowSurfacePass transparentSurface;
        private HoTransparentScreenShadowPass transparentResolve;
        private HoTransparentScreenShadowPass clearTransparent;
        private HoTransparentShadowSurfacePass earlyTransparentSurface;
        private HoTransparentScreenShadowPass earlyTransparentResolve;
        private HoTransparentScreenShadowPass clearEarlyTransparent;
        private HoWeightedOitShadowSetupPass weightedOitSetup;
        private HoCharacterShadowAtlasProducer characterProducer;
        private HoCharacterShadowSettings characterProducerSettings;
        private VolumeStack ownedVolumeStack;
        private VolumeStack preCullVolumeStack;
        private Camera preCullCamera;
        private DisableCaptureShadowPass disableCapturePass;
        private Material debugMaterial;
        private HoShadowsDebugPass debugPass;

        public bool RayTracedShadowsEnabled
        {
            get => rayTracedShadows;
            set => rayTracedShadows = value;
        }

        public HoRTShadowSettings RayTracedShadowSettings => rayTracedShadowSettings;

        public bool EarlyTransparentShadowsEnabled
        {
            get => earlyTransparentShadows;
            set => earlyTransparentShadows = value;
        }

        public bool TransparentEyeShadowsEnabled
        {
            get => transparentEyeShadows;
            set => transparentEyeShadows = value;
        }

        public bool WeightedOitShadowsEnabled
        {
            get => weightedOitShadows;
            set => weightedOitShadows = value;
        }

        public bool ManagedCharacterShadowsEnabled
        {
            get => managedCharacterShadows;
            set => managedCharacterShadows = value;
        }

        public HoShadowsCharacterSettings CharacterSettings => characterSettings;

        public override void Create()
        {
            CoreUtils.Destroy(resolveMaterial);
            Shader shader = Resources.Load<Shader>("HoNativeMainShadowResolve");
            resolveMaterial = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
            resolvePass = resolveMaterial != null ? new NativeMainShadowPass(resolveMaterial) : null;
            HoAttributeCompositeConsumerRegistry.Remove(characterMaterial);
            CoreUtils.Destroy(characterMaterial);
            Shader characterShader = Resources.Load<Shader>("HoCharacterScreenShadowResolve");
            characterMaterial = characterShader != null ? CoreUtils.CreateEngineMaterial(characterShader) : null;
            characterPass = characterMaterial != null ? new HoCharacterScreenShadowPass(characterMaterial) : null;
            CoreUtils.Destroy(additionalMaterial);
            Shader additionalShader = Resources.Load<Shader>("HoAdditionalScreenShadowResolve");
            additionalMaterial = additionalShader != null ? CoreUtils.CreateEngineMaterial(additionalShader) : null;
            additionalPass = additionalMaterial != null ? new HoAdditionalScreenShadowPass(additionalMaterial) : null;
            bindOpaque = new HoOpaqueScreenShadowBindingPass(false);
            clearOpaque = new HoOpaqueScreenShadowBindingPass(true);
            disableCapturePass = new DisableCaptureShadowPass();
            ReleaseRayTracedShadows();
            Shader rayResolveShader = Resources.Load<Shader>("HoRayTracedScreenShadowResolve");
            rayResolveMaterial = rayResolveShader != null ? CoreUtils.CreateEngineMaterial(rayResolveShader) : null;
            rayResolvePass = rayResolveMaterial != null ? new HoRayTracedScreenShadowPass(rayResolveMaterial) : null;
            ReleaseLayeredShadows();
            ReleaseCharacterProducer();
            ReleaseVolumeStack();
            ReleaseDebug();
        }

        public override void OnCameraPreCull(ScriptableRenderer renderer, in CameraData cameraData)
        {
            preCullCamera = null;
            preCullVolumeStack = null;
            if (!rayTracedShadows || rayTracedShadowSettings == null || !rayTracedShadowSettings.enabled)
                ReleaseRayTracedProducer();
            if (!SupportsOpaqueCamera(renderer, cameraData))
                return;

            preCullVolumeStack = ResolveVolumeStack(cameraData);
            preCullCamera = cameraData.camera;
            if (!rayTracedShadows || rayTracedShadowSettings == null || !rayTracedShadowSettings.enabled
                || !SystemInfo.supportsRayTracing)
                return;

            if (rayProducer == null)
            {
                if (!HoShadowsVolume.ResolveRayTracedEnable(preCullVolumeStack, rayTracedShadowSettings.enabled))
                    return;
                if (rayResolvePass == null)
                    return;
                rayProducer = new HoRTShadowProducer(this);
                rayProducer.ConfigureForManaged(rayTracedShadowSettings);
                rayProducer.ConfigureManagedShaders(rayTracedShadowProgram, rayVisibilityMaterial, rayShadowReconstruction,
                    rayShadowReconstructionPasses, rayShadowDebugShader);
            }
            rayProducer.OnCameraPreCull(renderer, in cameraData, preCullVolumeStack);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!SupportsOpaqueCamera(renderer, renderingData.cameraData))
                return;

            var cameraData = renderingData.cameraData;
            HoAttributeCompositeConsumerRegistry.Remove(characterMaterial, cameraData.camera);
            VolumeStack stack = preCullCamera == cameraData.camera ? preCullVolumeStack : ResolveVolumeStack(cameraData);
            preCullCamera = null;
            preCullVolumeStack = null;
            HoShadowsVolume volume = HoShadowsVolume.GetActive(stack);
            if (!HoShadowsVolume.Value(volume?.enable, true))
            {
                renderer.EnqueuePass(disableCapturePass);
                rayProducer?.AddRenderPasses(renderer, ref renderingData);
                EnqueueDebug(renderer, cameraData.camera, volume);
                return;
            }

            bool characterAtlasScheduled = false;
            if (managedCharacterShadows && characterSettings != null)
            {
                if (HoCharacterShadow.Active.Count != 0)
                {
                    if (characterProducer == null)
                    {
                        characterProducerSettings = new HoCharacterShadowSettings();
                        characterProducer = new HoCharacterShadowAtlasProducer(filterPaddingTexels: 2.0f);
                        characterProducer.Create();
                    }
                    characterSettings.SetAtlasSettings(characterProducerSettings);
                    characterAtlasScheduled = characterProducer.TryEnqueue(renderer, ref renderingData, characterProducerSettings,
                        stack?.GetComponent<HoCharacterShadowVolume>(), volume, characterSettings.softnessRadius);
                }
            }
            else
                ReleaseCharacterProducer();

            if (resolvePass != null && renderingData.shadowData.supportsMainLightShadows
                && renderingData.lightData.mainLightIndex >= 0)
            {
                renderer.EnqueuePass(resolvePass);
                if (characterPass != null && HoCharacterScreenShadowPass.IsFormatSupported
                    && (cameraData.cameraType == CameraType.Game || cameraData.cameraType == CameraType.SceneView)
                    && !(GraphicsSettings.TryGetRenderPipelineSettings<RenderGraphSettings>(out var graphSettings)
                        && graphSettings.enableRenderCompatibilityMode))
                {
                    var resources = HoACDemandResources.CharacterScreenShadow;
                    if (characterAtlasScheduled)
                        resources |= HoACDemandResources.CharacterShadowAtlas;
                    HoAttributeCompositeConsumerRegistry.DeclareForCamera(cameraData.camera, characterMaterial,
                        "Character screen shadow", System.Array.Empty<HoACQueryDescriptor>(), null, resources);
                    renderer.EnqueuePass(characterPass);
                }
            }
            int budget = HoShadowsVolume.Value(volume?.additionalLightBudget, additionalLightBudget);
            if (additionalPass != null && budget > 0 && renderingData.shadowData.supportsAdditionalLightShadows)
            {
                additionalPass.Budget = Mathf.Min(budget, 16);
                renderer.EnqueuePass(additionalPass);
            }
            if (rayTracedShadows && rayProducer != null)
                rayProducer.AddRenderPasses(renderer, ref renderingData);
            // A standalone producer can publish the same camera resources without a managed request.
            if (rayResolvePass != null && HoShadowsVolume.Value(volume?.rayTracedShadows, true))
                renderer.EnqueuePass(rayResolvePass);
            if (bindOpaque != null)
            {
                renderer.EnqueuePass(bindOpaque);
                renderer.EnqueuePass(clearOpaque);
            }
            var universal = (UniversalRenderer)renderer;
            bool early = earlyTransparentShadows && HoShadowsVolume.Value(volume?.earlyTransparentShadows, true)
                && universal.TryGetEarlyTransparentShadowLayerMask(in renderingData.cameraData, out _);
            bool transparent = transparentEyeShadows && HoShadowsVolume.Value(volume?.transparentEyeShadows, true);
            bool oit = weightedOitShadows && HoShadowsVolume.Value(volume?.weightedOitShadows, true);
            if ((early || transparent || oit) && universal.shadowTransparentReceive && SetupLayeredShadows())
            {
                if (early)
                {
                    renderer.EnqueuePass(earlyTransparentSurface);
                    renderer.EnqueuePass(earlyTransparentResolve);
                    renderer.EnqueuePass(clearEarlyTransparent);
                }
                if (oit) renderer.EnqueuePass(weightedOitSetup);
                if (transparent)
                {
                    renderer.EnqueuePass(transparentSurface);
                    renderer.EnqueuePass(transparentResolve);
                    renderer.EnqueuePass(clearTransparent);
                }
            }
            EnqueueDebug(renderer, cameraData.camera, volume);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(resolveMaterial);
            resolveMaterial = null;
            resolvePass = null;
            HoAttributeCompositeConsumerRegistry.Remove(characterMaterial);
            CoreUtils.Destroy(characterMaterial);
            characterMaterial = null;
            characterPass = null;
            CoreUtils.Destroy(additionalMaterial);
            additionalMaterial = null;
            additionalPass = null;
            bindOpaque = null;
            clearOpaque = null;
            disableCapturePass = null;
            ReleaseRayTracedShadows();
            ReleaseLayeredShadows();
            ReleaseCharacterProducer();
            ReleaseVolumeStack();
            ReleaseDebug();
        }

        private VolumeStack ResolveVolumeStack(CameraData data)
        {
            var manager = VolumeManager.instance;
            var camera = data.camera;
            var updateMode = camera.GetVolumeFrameworkUpdateMode();
            if (updateMode == VolumeFrameworkUpdateMode.UsePipelineSettings && UniversalRenderPipeline.asset != null)
                updateMode = UniversalRenderPipeline.asset.volumeFrameworkUpdateMode;
            bool useCachedStack = updateMode == VolumeFrameworkUpdateMode.ViaScripting && camera.cameraType != CameraType.SceneView;
#if UNITY_EDITOR
            useCachedStack &= Application.isPlaying;
#endif
            if (useCachedStack && camera.TryGetComponent<UniversalAdditionalCameraData>(out var additionalData)
                && additionalData.volumeStack?.isValid == true)
                return additionalData.volumeStack;

            if (ownedVolumeStack != null && !ownedVolumeStack.isValid)
                ReleaseVolumeStack();
            ownedVolumeStack ??= manager.CreateStack();
            LayerMask mask = data.volumeLayerMask;
            Transform trigger = data.volumeTrigger != null ? data.volumeTrigger : camera.transform;
            if (camera.cameraType == CameraType.SceneView && Camera.main != null
                && Camera.main.TryGetComponent<UniversalAdditionalCameraData>(out var mainData))
            {
                mask = mainData.volumeLayerMask;
                if (mainData.volumeTrigger != null)
                    trigger = mainData.volumeTrigger;
            }

            // A SingleCameraRequest can bypass the pipeline's global stack update.
            manager.Update(ownedVolumeStack, trigger, mask);
            return ownedVolumeStack;
        }

        private void ReleaseVolumeStack()
        {
            preCullCamera = null;
            preCullVolumeStack = null;
            if (ownedVolumeStack == null) return;
            VolumeManager.instance.DestroyStack(ownedVolumeStack);
            ownedVolumeStack = null;
        }

        private void EnqueueDebug(ScriptableRenderer renderer, Camera camera, HoShadowsVolume volume)
        {
            var mode = HoShadowsVolume.Value(volume?.debugMode, HoShadowsDebugMode.Off);
            if (mode == HoShadowsDebugMode.Off) return;
            bool show = camera.cameraType == CameraType.SceneView ? HoShadowsVolume.Value(volume?.debugInSceneView, true)
                : camera.cameraType == CameraType.Game && HoShadowsVolume.Value(volume?.debugInGameView, false);
            if (!show) return;
            if (debugPass == null)
            {
                var shader = Resources.Load<Shader>(HoShadowsDebugViewInfo.ShaderResource);
                if (shader == null) return;
                debugMaterial = CoreUtils.CreateEngineMaterial(shader);
                debugPass = new HoShadowsDebugPass(debugMaterial);
            }
            debugPass.Enqueue(renderer, camera, mode, HoShadowsVolume.Value(volume?.debugLightSlot, 0));
        }

        private void ReleaseDebug()
        {
            debugPass?.ReleaseDebugResources();
            debugPass = null;
            CoreUtils.Destroy(debugMaterial);
            debugMaterial = null;
        }

        internal sealed class CaptureSuppressed : ContextItem
        {
            internal bool Value;
            public override void Reset() => Value = false;
        }

        private sealed class DisableCaptureShadowPass : ScriptableRenderPass
        {
            internal DisableCaptureShadowPass() => renderPassEvent = RenderPassEvent.BeforeRenderingShadows;
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData) =>
                frameData.GetOrCreate<CaptureSuppressed>().Value = true;
        }

        private static bool SupportsOpaqueCamera(ScriptableRenderer renderer, CameraData cameraData)
        {
            var camera = cameraData.camera;
            return renderer is UniversalRenderer && camera != null
                && IsSurfaceCamera(cameraData.cameraType) && cameraData.renderType == CameraRenderType.Base
                && !cameraData.xrRendering && cameraData.cameraTargetDescriptor.msaaSamples <= 1
                && !camera.allowDynamicResolution && camera.rect == new Rect(0, 0, 1, 1)
                && !UniversalRenderer.IsOffscreenDepthTexture(ref cameraData);
        }

        private static bool IsSurfaceCamera(CameraType type) =>
            type == CameraType.Game || type == CameraType.SceneView || type == CameraType.Reflection;

        private void ReleaseRayTracedShadows()
        {
            ReleaseRayTracedProducer();
            CoreUtils.Destroy(rayResolveMaterial);
            rayResolveMaterial = null;
            rayResolvePass = null;
        }

        private void ReleaseRayTracedProducer()
        {
            rayProducer?.Dispose();
            rayProducer = null;
        }

        private bool SetupLayeredShadows()
        {
            if (transparentResolve != null)
                return true;
            var shader = Resources.Load<Shader>("HoTransparentScreenShadowResolve");
            if (shader == null)
                return false;
            transparentMaterial = CoreUtils.CreateEngineMaterial(shader);
            if (additionalMaterial != null)
            {
                transparentAdditionalMaterial = CoreUtils.CreateEngineMaterial(additionalMaterial.shader);
                transparentAdditionalMaterial.EnableKeyword("_HO_TRANSPARENT_SHADOW_SURFACE");
            }
            transparentSurface = new HoTransparentShadowSurfacePass();
            transparentResolve = new HoTransparentScreenShadowPass(transparentMaterial, transparentAdditionalMaterial);
            clearTransparent = new HoTransparentScreenShadowPass(null, clear: true);
            earlyTransparentSurface = new HoTransparentShadowSurfacePass(HoLayeredShadowScope.OpaqueQueue);
            earlyTransparentResolve = new HoTransparentScreenShadowPass(transparentMaterial, transparentAdditionalMaterial,
                scope: HoLayeredShadowScope.OpaqueQueue);
            clearEarlyTransparent = new HoTransparentScreenShadowPass(null, clear: true, scope: HoLayeredShadowScope.OpaqueQueue);
            weightedOitSetup = new HoWeightedOitShadowSetupPass(transparentResolve);
            return true;
        }

        private void ReleaseLayeredShadows()
        {
            CoreUtils.Destroy(transparentMaterial);
            CoreUtils.Destroy(transparentAdditionalMaterial);
            transparentMaterial = null;
            transparentAdditionalMaterial = null;
            transparentSurface = null;
            transparentResolve = null;
            clearTransparent = null;
            earlyTransparentSurface = null;
            earlyTransparentResolve = null;
            clearEarlyTransparent = null;
            weightedOitSetup = null;
        }

        private void ReleaseCharacterProducer()
        {
            if (characterProducer == null)
                return;
            characterProducer.Dispose();
            characterProducer = null;
            characterProducerSettings = null;
        }

        private sealed class NativeMainShadowPass : ScriptableRenderPass
        {
            private static readonly int DepthId = Shader.PropertyToID("_HoNativeMainShadowDepth");
            private static readonly int AtlasId = Shader.PropertyToID("_HoNativeMainShadowAtlas");
            private static readonly int CascadeCountId = Shader.PropertyToID("_HoNativeMainCascadeCount");

            private readonly Material material;

            private sealed class PassData
            {
                public Material material;
                public TextureHandle depth;
                public TextureHandle atlas;
                public int cascadeCount;
            }

            public NativeMainShadowPass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var lights = frameData.Get<UniversalLightData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var shadows = frameData.Get<UniversalShadowData>();
                TextureHandle depth = resources.cameraDepthTexture;
                TextureHandle atlas = resources.mainShadowsTexture;
                int index = lights.mainLightIndex;

                if (!depth.IsValid() || !atlas.IsValid() || !shadows.supportsMainLightShadows
                    || index < 0 || index >= lights.visibleLights.Length)
                    return;
                var main = lights.visibleLights[index];
                if (main.lightType != LightType.Directional || main.light == null
                    || main.light.shadows == LightShadows.None || main.light.shadowStrength <= 0
                    || !rendering.cullResults.GetShadowCasterBounds(index, out _))
                    return;

                var desc = depth.GetDescriptor(graph);
                desc.name = "Ho Native Main Shadow Visibility";
                desc.depthBufferBits = DepthBits.None;
                desc.colorFormat = GraphicsFormat.R16_SFloat;
                desc.msaaSamples = MSAASamples.None;
                desc.bindTextureMS = false;
                desc.filterMode = FilterMode.Point;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.clearBuffer = false;

                TextureHandle output = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass<PassData>("Ho Native Main Shadow Resolve", out var pass);
                pass.material = material;
                pass.depth = depth;
                pass.atlas = atlas;
                pass.cascadeCount = shadows.mainLightShadowCascadesCount;
                builder.UseTexture(depth, AccessFlags.Read);
                builder.UseTexture(atlas, AccessFlags.Read);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    var properties = context.renderGraphPool.GetTempMaterialPropertyBlock();
                    properties.SetTexture(DepthId, (Texture)data.depth);
                    properties.SetTexture(AtlasId, (Texture)data.atlas);
                    properties.SetFloat(CascadeCountId, data.cascadeCount);
                    CoreUtils.DrawFullScreen(context.cmd, data.material, properties);
                });

                var product = frameData.GetOrCreate<HoNativeMainShadowFrameData>();
                product.Visibility = output;
                product.SurfaceDepth = depth;
                product.CameraInstanceId = frameData.Get<UniversalCameraData>().camera.GetInstanceID();
            }
        }
    }
}
