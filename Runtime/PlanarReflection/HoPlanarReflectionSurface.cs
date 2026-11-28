using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.PlanarReflection
{
    internal readonly struct HoPlanarReflectionRenderSettings
    {
        public readonly bool Enabled;
        public readonly bool RenderGameView;
        public readonly bool RenderSceneView;
        public readonly int MaxSurfacesPerCamera;
        public readonly bool CompositeEnabled;

        public HoPlanarReflectionRenderSettings(
            bool enabled,
            bool renderGameView,
            bool renderSceneView,
            int maxSurfacesPerCamera,
            bool compositeEnabled)
        {
            Enabled = enabled;
            RenderGameView = renderGameView;
            RenderSceneView = renderSceneView;
            MaxSurfacesPerCamera = Mathf.Max(0, maxSurfacesPerCamera);
            CompositeEnabled = compositeEnabled;
        }
    }

    internal readonly struct HoPlanarReflectionRenderStats
    {
        public readonly int SurfaceCount;
        public readonly int ActiveSurfaceCount;
        public readonly string Reason;

        public HoPlanarReflectionRenderStats(int surfaceCount, int activeSurfaceCount, string reason)
        {
            SurfaceCount = surfaceCount;
            ActiveSurfaceCount = activeSurfaceCount;
            Reason = reason ?? string.Empty;
        }
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Rendering/lilToon URP/Ho 平面反射表面")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "lilToon.URP.Extensions.PlanarReflection", null, "LILPlanarReflectionSurface")]
    public sealed class HoPlanarReflectionSurface : MonoBehaviour
    {
        private static readonly List<HoPlanarReflectionSurface> ActiveSurfaces = new List<HoPlanarReflectionSurface>();
        private static readonly int UsePlanarReflectionId = HoPlanarReflectionShaderConstants.UsePlanarReflectionId;
        private static readonly int ReflectionTextureId = HoPlanarReflectionShaderConstants.ReflectionTextureId;
        private static readonly int ReflectionTextureMatrixId = HoPlanarReflectionShaderConstants.ReflectionTextureMatrixId;
        private static readonly int ReflectionParamsId = HoPlanarReflectionShaderConstants.ReflectionParamsId;
        private static bool isRenderingReflection;

        internal static int SurfaceCount => ActiveSurfaces.Count;

        [Header("目标")]
        [SerializeField, InspectorName("目标渲染器"), Tooltip("接收平面反射纹理和材质参数的 Renderer。留空时会自动使用当前物体上的 Renderer。")]
        private Renderer targetRenderer;

        [Header("反射平面")]
        [SerializeField, InspectorName("反射平面锚点"), Tooltip("指定反射平面的位置和法线。留空时会自动使用目标渲染器作为平面来源。")]
        private Transform planeTransform;

        [SerializeField, InspectorName("使用渲染器中心"), Tooltip("未指定反射平面锚点时，用目标渲染器的包围盒中心作为反射平面位置，避免组件挂载物体的 Transform 偏移影响反射。")]
        private bool useTargetRendererBoundsCenter = true;

        [Header("反射渲染")]
        [SerializeField, InspectorName("反射层遮罩"), Tooltip("只有这些层会被渲染进平面反射。")]
        private LayerMask reflectionMask = -1;

        [SerializeField, Range(64, 4096), InspectorName("反射分辨率"), Tooltip("反射纹理的宽度。高度会按源相机宽高比自动计算。")]
        private int resolution = 1024;

        [SerializeField, Min(0.0f), InspectorName("裁剪平面偏移"), Tooltip("把反射相机的裁剪面沿反射平面法线偏移，0 表示精确贴合反射平面。")]
        private float clipPlaneOffset = 0.0f;

        [SerializeField, InspectorName("使用平面裁剪"), Tooltip("开启后用反射平面作为斜裁剪面，避免镜面背后的物体进入反射。关闭后使用普通相机裁剪，适合排查裁剪导致的反射消失。")]
        private bool useObliqueClipPlane = true;

        [SerializeField, Min(0.0f), InspectorName("最小裁剪距离"), Tooltip("源相机太贴近反射平面时，把裁剪面略微后退，避免斜裁剪面贴到反射相机导致整张反射消失。")]
        private float minClipPlaneDistance = 0.02f;

        [SerializeField, Min(0.001f), InspectorName("反射相机近裁剪"), Tooltip("反射相机的最小 near clip。调小可减少贴近镜面时的裁切，调大可减少近处穿模噪声。")]
        private float reflectionNearClipPlane = 0.01f;

        [SerializeField, InspectorName("反射中隐藏本体"), Tooltip("渲染反射时临时隐藏目标渲染器，避免平面自己递归反射。")]
        private bool hideSurfaceInReflection = true;

        [SerializeField, InspectorName("自动启用材质开关"), Tooltip("通过 MaterialPropertyBlock 自动写入 _UsePlanarReflection。关闭后需要在材质上手动启用平面反射。")]
        private bool overrideMaterialToggle = true;

        [Header("背景")]
        [SerializeField, InspectorName("复制相机清屏设置"), Tooltip("开启时使用源相机的清屏方式和背景色；关闭时使用下面的备用设置。")]
        private bool copyCameraClearFlags = true;

        [SerializeField, InspectorName("备用清屏方式")]
        private CameraClearFlags fallbackClearFlags = CameraClearFlags.SolidColor;

        [SerializeField, InspectorName("备用背景色")]
        private Color fallbackBackgroundColor = Color.black;

        [Header("调试与性能")]
        [SerializeField, InspectorName("反射场景视图"), Tooltip("在 Scene View 相机中也渲染平面反射，方便编辑时预览。")]
        private bool reflectSceneView = true;

        [SerializeField, Min(1), InspectorName("更新帧间隔"), Tooltip("每隔多少帧更新一次反射。1 表示每帧更新。")]
        private int frameInterval = 1;

        private readonly HoPlanarReflectionCapture capture = new HoPlanarReflectionCapture();
        private RenderTexture reflectionCameraTexture;
        private RenderTexture reflectionTexture;
        private MaterialPropertyBlock propertyBlock;
        private int lastRenderedFrame = -1;

        internal static RenderTexture CurrentReflectionTexture { get; private set; }
        internal static RTHandle CurrentReflectionTextureHandle { get; private set; }

        private Renderer TargetRenderer
        {
            get
            {
                if (targetRenderer == null)
                {
                    targetRenderer = GetComponent<Renderer>();
                }

                return targetRenderer;
            }
        }

        private void OnEnable()
        {
            Register();
            ApplyDisabledPropertyBlock();
        }

        private void OnDisable()
        {
            ActiveSurfaces.Remove(this);
            ApplyDisabledPropertyBlock();
            ResetGlobalState();
            ReleaseResources();
        }

        private void OnDestroy()
        {
            ReleaseResources();
        }

        private void OnValidate()
        {
            resolution = Mathf.Clamp(resolution, 64, 4096);
            frameInterval = Mathf.Max(1, frameInterval);
            clipPlaneOffset = Mathf.Max(0.0f, clipPlaneOffset);
            minClipPlaneDistance = Mathf.Max(0.0f, minClipPlaneDistance);
            reflectionNearClipPlane = Mathf.Max(0.001f, reflectionNearClipPlane);

            if (isActiveAndEnabled)
            {
                ApplyDisabledPropertyBlock();
            }
        }

        internal static HoPlanarReflectionRenderStats RenderAllSurfaces(
            ScriptableRenderContext context,
            Camera camera,
            HoPlanarReflectionRenderSettings settings)
        {
            ResetGlobalState();

            if (!settings.Enabled)
            {
                DisableAllSurfaces();
                return new HoPlanarReflectionRenderStats(ActiveSurfaces.Count, 0, "RendererFeature 已关闭。");
            }

            if (isRenderingReflection || camera == null)
            {
                return new HoPlanarReflectionRenderStats(ActiveSurfaces.Count, 0, "反射渲染递归或相机为空。");
            }

            if (camera.cameraType == CameraType.Reflection || camera.cameraType == CameraType.Preview)
            {
                return new HoPlanarReflectionRenderStats(ActiveSurfaces.Count, 0, "当前 camera type 不支持。");
            }

            if (camera.cameraType == CameraType.SceneView && !settings.RenderSceneView)
            {
                DisableAllSurfaces();
                return new HoPlanarReflectionRenderStats(ActiveSurfaces.Count, 0, "Scene View 反射已关闭。");
            }

            if (camera.cameraType == CameraType.Game && !settings.RenderGameView)
            {
                DisableAllSurfaces();
                return new HoPlanarReflectionRenderStats(ActiveSurfaces.Count, 0, "Game View 反射已关闭。");
            }

            isRenderingReflection = true;
            int activeSurfaceCount = 0;
            try
            {
                int maxSurfaces = settings.MaxSurfacesPerCamera;
                for (int i = 0; i < ActiveSurfaces.Count; i++)
                {
                    if (maxSurfaces > 0 && activeSurfaceCount >= maxSurfaces)
                    {
                        ActiveSurfaces[i]?.ApplyDisabledPropertyBlock();
                        continue;
                    }

                    HoPlanarReflectionSurface surface = ActiveSurfaces[i];
                    if (surface != null && surface.RenderReflection(context, camera))
                    {
                        activeSurfaceCount++;
                    }
                }
            }
            finally
            {
                isRenderingReflection = false;
            }

            bool compositeReady = activeSurfaceCount == 1 && settings.CompositeEnabled;
            SetCompositeGlobalState(compositeReady);

            string reason;
            if (activeSurfaceCount <= 0)
            {
                reason = "没有可渲染的 PLR 表面。";
            }
            else if (settings.CompositeEnabled && activeSurfaceCount > 1)
            {
                reason = "多平面 ForwardLit 输入有效；特殊 fullscreen 合成需要唯一 source，已自动关闭。";
            }
            else
            {
                reason = "PLR 输入有效。";
            }

            return new HoPlanarReflectionRenderStats(
                ActiveSurfaces.Count,
                activeSurfaceCount,
                reason);
        }

        private static void DisableAllSurfaces()
        {
            for (int i = 0; i < ActiveSurfaces.Count; i++)
            {
                ActiveSurfaces[i]?.ApplyDisabledPropertyBlock();
            }
        }

        internal static void ResetGlobalState()
        {
            CurrentReflectionTexture = null;
            CurrentReflectionTextureHandle = null;
            Shader.SetGlobalFloat(HoPlanarReflectionShaderConstants.CompositeActiveId, 0.0f);
            Shader.SetGlobalTexture(ReflectionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(HoPlanarReflectionShaderConstants.ProcessedReflectionTextureId, Texture2D.blackTexture);
            Shader.SetGlobalMatrix(ReflectionTextureMatrixId, Matrix4x4.identity);
            Shader.SetGlobalVector(ReflectionParamsId, Vector4.zero);
        }

        private static void SetCompositeGlobalState(bool compositeActive)
        {
            Shader.SetGlobalFloat(HoPlanarReflectionShaderConstants.CompositeActiveId, compositeActive ? 1.0f : 0.0f);
        }

        private void Register()
        {
            if (!ActiveSurfaces.Contains(this))
            {
                ActiveSurfaces.Add(this);
            }
        }

        private bool RenderReflection(ScriptableRenderContext context, Camera sourceCamera)
        {
            if (!isActiveAndEnabled || sourceCamera == null)
            {
                return false;
            }

            if (sourceCamera.cameraType == CameraType.SceneView && !reflectSceneView)
            {
                ApplyDisabledPropertyBlock();
                return false;
            }

            if (frameInterval > 1 && lastRenderedFrame >= 0 && Time.frameCount - lastRenderedFrame < frameInterval)
            {
                ApplyEnabledPropertyBlock();
                return true;
            }

            Renderer surfaceRenderer = TargetRenderer;
            if (surfaceRenderer == null || !surfaceRenderer.enabled)
            {
                ApplyDisabledPropertyBlock();
                return false;
            }

            EnsureResources(sourceCamera);
            bool previousForceRenderingOff = surfaceRenderer.forceRenderingOff;
            if (hideSurfaceInReflection)
                surfaceRenderer.forceRenderingOff = true;
            bool rendered;
            try
            {
                rendered = capture.Render(context, sourceCamera, GetPlanePosition(surfaceRenderer), GetPlaneNormal(surfaceRenderer));
            }
            finally
            {
                if (hideSurfaceInReflection)
                    surfaceRenderer.forceRenderingOff = previousForceRenderingOff;
            }

            if (!rendered)
            {
                ApplyDisabledPropertyBlock();
                return false;
            }

            lastRenderedFrame = Time.frameCount;
            ApplyEnabledPropertyBlock();
            return true;
        }

        private Vector3 GetPlanePosition(Renderer surfaceRenderer)
        {
            if (planeTransform != null)
            {
                return planeTransform.position;
            }

            if (useTargetRendererBoundsCenter && surfaceRenderer != null)
            {
                return surfaceRenderer.bounds.center;
            }

            return transform.position;
        }

        private Vector3 GetPlaneNormal(Renderer surfaceRenderer)
        {
            Transform normalSource = planeTransform;
            if (normalSource == null && surfaceRenderer != null)
            {
                normalSource = surfaceRenderer.transform;
            }

            if (normalSource == null)
            {
                normalSource = transform;
            }

            Vector3 normal = normalSource.up;
            return normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.zero;
        }

        private void EnsureResources(Camera sourceCamera)
        {
            var settings = new HoPlanarReflectionCaptureSettings
            {
                layerMask = reflectionMask,
                resolution = resolution,
                clipPlaneOffset = clipPlaneOffset,
                useObliqueClipPlane = useObliqueClipPlane,
                minClipPlaneDistance = minClipPlaneDistance,
                reflectionNearClipPlane = reflectionNearClipPlane,
                copyCameraClearFlags = copyCameraClearFlags,
                fallbackClearFlags = fallbackClearFlags,
                fallbackBackgroundColor = fallbackBackgroundColor
            };
            capture.EnsureResources(sourceCamera, settings, $"{nameof(HoPlanarReflectionSurface)} ({name})");
            if (CurrentReflectionTexture == reflectionTexture && reflectionTexture != capture.Texture)
            {
                CurrentReflectionTexture = null;
                CurrentReflectionTextureHandle = null;
            }

            // Legacy stage tools read these fields.
            reflectionCameraTexture = capture.CameraTexture;
            reflectionTexture = capture.Texture;
        }

        private void BuildReflectionPrefilter(CommandBuffer cmd) => capture.BuildReflectionPrefilter(cmd);

        private void ReleaseResources()
        {
            if (CurrentReflectionTexture == reflectionTexture && reflectionTexture != null)
            {
                CurrentReflectionTexture = null;
                CurrentReflectionTextureHandle = null;
            }
            capture.Dispose();
            reflectionCameraTexture = null;
            reflectionTexture = null;
        }

        private void ApplyEnabledPropertyBlock()
        {
            Renderer surfaceRenderer = TargetRenderer;
            if (surfaceRenderer == null || reflectionTexture == null || !capture.IsReady)
            {
                ApplyDisabledPropertyBlock();
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            surfaceRenderer.GetPropertyBlock(propertyBlock);
            if (overrideMaterialToggle)
            {
                propertyBlock.SetFloat(UsePlanarReflectionId, 1.0f);
            }
            propertyBlock.SetTexture(ReflectionTextureId, reflectionTexture);
            propertyBlock.SetMatrix(ReflectionTextureMatrixId, capture.ViewProjection);
            propertyBlock.SetVector(ReflectionParamsId, CreateReflectionParams(reflectionTexture));
            surfaceRenderer.SetPropertyBlock(propertyBlock);
            PublishGlobalReflectionState();
        }

        private void ApplyDisabledPropertyBlock()
        {
            Renderer surfaceRenderer = TargetRenderer;
            if (surfaceRenderer == null)
            {
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            surfaceRenderer.GetPropertyBlock(propertyBlock);
            if (overrideMaterialToggle)
            {
                propertyBlock.SetFloat(UsePlanarReflectionId, 0.0f);
            }
            propertyBlock.SetVector(ReflectionParamsId, Vector4.zero);
            surfaceRenderer.SetPropertyBlock(propertyBlock);
        }

        private void PublishGlobalReflectionState()
        {
            Matrix4x4 reflectionViewProjection = capture.ViewProjection;
            CurrentReflectionTexture = reflectionTexture;
            CurrentReflectionTextureHandle = capture.TextureHandle;
            Shader.SetGlobalTexture(ReflectionTextureId, reflectionTexture);
            Shader.SetGlobalTexture(HoPlanarReflectionShaderConstants.ProcessedReflectionTextureId, reflectionTexture);
            Shader.SetGlobalMatrix(ReflectionTextureMatrixId, reflectionViewProjection);
            Shader.SetGlobalVector(ReflectionParamsId, CreateReflectionParams(reflectionTexture));
        }

        private static Vector4 CreateReflectionParams(RenderTexture texture)
        {
            return texture == null
                ? Vector4.zero
                : new Vector4(1.0f, texture.width, texture.height, Mathf.Max(0, texture.mipmapCount - 1));
        }

    }
}
