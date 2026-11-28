using System;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.GTAO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.PlanarReflection
{
    [Serializable]
    internal struct HoPlanarReflectionCaptureSettings
    {
        [InspectorName("反射层遮罩")] public LayerMask layerMask;
        [Range(64, 4096), InspectorName("反射分辨率")] public int resolution;
        [Min(0f), InspectorName("裁剪平面偏移")] public float clipPlaneOffset;
        [InspectorName("使用平面裁剪")] public bool useObliqueClipPlane;
        [Min(0f), InspectorName("最小裁剪距离")] public float minClipPlaneDistance;
        [Min(0.001f), InspectorName("反射相机近裁剪")] public float reflectionNearClipPlane;
        [InspectorName("复制相机清屏设置")] public bool copyCameraClearFlags;
        [InspectorName("备用清屏方式")] public CameraClearFlags fallbackClearFlags;
        [InspectorName("备用背景色")] public Color fallbackBackgroundColor;

        internal static HoPlanarReflectionCaptureSettings Default => new HoPlanarReflectionCaptureSettings
        {
            layerMask = -1,
            resolution = 1024,
            useObliqueClipPlane = true,
            minClipPlaneDistance = 0.02f,
            reflectionNearClipPlane = 0.01f,
            copyCameraClearFlags = true,
            fallbackClearFlags = CameraClearFlags.SolidColor,
            fallbackBackgroundColor = Color.black
        };
    }

    internal sealed class HoPlanarReflectionCapture : IDisposable
    {
        private static readonly int PrefilterRadiusId = Shader.PropertyToID("_HoPLRPrefilterRadius");
        private const string PrefilterShaderResource = "HoPlanarReflectionPrefilter";
        private const float DegeneratePlaneDistance = 0.0001f;
        private static readonly Rect FullViewportRect = new Rect(0f, 0f, 1f, 1f);

        private HoPlanarReflectionCaptureSettings settings;
        private string label;
        private Camera reflectionCamera;
        private RenderTexture reflectionCameraTexture;
        private RTHandle reflectionCameraTextureHandle;
        private RenderTexture reflectionTexture;
        private RTHandle reflectionTextureHandle;
        private RenderTexture[] reflectionPrefilterTextures;
        private RTHandle[] reflectionPrefilterTextureHandles;
        private Material reflectionPrefilterMaterial;

        internal static bool IsRendering { get; private set; }
        internal RenderTexture CameraTexture => reflectionCameraTexture;
        internal RenderTexture Texture => reflectionTexture;
        internal RTHandle TextureHandle => reflectionTextureHandle;
        internal Matrix4x4 ViewProjection { get; private set; }
        internal bool IsReady => reflectionCamera && reflectionCameraTexture && reflectionTexture
            && reflectionCameraTexture.IsCreated() && reflectionTexture.IsCreated();

        internal void EnsureResources(Camera sourceCamera, HoPlanarReflectionCaptureSettings options, string captureLabel)
        {
            settings = options;
            label = captureLabel;
            EnsureReflectionCamera();
            EnsurePrefilterMaterial();
            EnsureReflectionTexture(sourceCamera);
        }

        internal bool Render(ScriptableRenderContext context, Camera sourceCamera, Vector3 planePosition, Vector3 planeNormal)
        {
            if (!IsReady || IsRendering || planeNormal.sqrMagnitude < 0.0001f)
                return false;

            Vector4 plane = new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, -Vector3.Dot(planeNormal, planePosition));
            Matrix4x4 reflectionMatrix = CalculateReflectionMatrix(plane);
            Vector3 sourcePosition = sourceCamera.transform.position;
            float signedDistance = Vector3.Dot(sourcePosition - planePosition, planeNormal);
            Vector3 clipNormal = signedDistance >= 0f ? planeNormal : -planeNormal;
            float distance = Mathf.Abs(signedDistance);
            if (distance < DegeneratePlaneDistance)
            {
                sourcePosition += clipNormal * (DegeneratePlaneDistance - distance);
                distance = DegeneratePlaneDistance;
            }

            ConfigureReflectionCamera(sourceCamera, reflectionMatrix, sourcePosition, planePosition, clipNormal, distance);
            Matrix4x4 captureViewProjection = GetReflectionViewProjectionMatrix(reflectionCamera);
            bool previousInvertCulling = GL.invertCulling;
            GL.invertCulling = !previousInvertCulling;
            IsRendering = true;
            try
            {
                using (HoAttributeCompositeConsumerRegistry.BeginStandaloneCamera(reflectionCamera))
                    RenderProfiledReflectionCamera(context);
            }
            finally
            {
                IsRendering = false;
                GL.invertCulling = previousInvertCulling;
            }

            CopyReflectionCameraTexture(context);
            ViewProjection = captureViewProjection;
            return true;
        }

        private void EnsurePrefilterMaterial()
        {
            if (reflectionPrefilterMaterial != null)
            {
                return;
            }

            Shader shader = Resources.Load<Shader>(PrefilterShaderResource);
            if (shader && shader.isSupported)
            {
                reflectionPrefilterMaterial = CoreUtils.CreateEngineMaterial(shader);
            }
        }

        private void EnsureReflectionCamera()
        {
            if (reflectionCamera != null)
            {
                return;
            }

            GameObject cameraObject = new GameObject($"{label} Camera");
            cameraObject.hideFlags = HideFlags.HideAndDontSave;
            reflectionCamera = cameraObject.AddComponent<Camera>();
            reflectionCamera.enabled = false;
            reflectionCamera.cameraType = CameraType.Reflection;
        }

        private void EnsureReflectionTexture(Camera sourceCamera)
        {
            int width = Mathf.Clamp(settings.resolution, 64, 4096);
            int height = Mathf.Max(64, Mathf.RoundToInt(width / Mathf.Max(sourceCamera.aspect, 0.01f)));
            height = Mathf.Clamp(height, 64, 4096);

            if (reflectionCameraTexture != null
                && reflectionCameraTexture.IsCreated()
                && reflectionCameraTexture.width == width
                && reflectionCameraTexture.height == height
                && IsCameraReflectionTexture(reflectionCameraTexture)
                && reflectionTexture != null
                && reflectionTexture.IsCreated()
                && reflectionTexture.width == width
                && reflectionTexture.height == height
                && IsColorOnlyReflectionTexture(reflectionTexture))
            {
                return;
            }

            ReleaseReflectionTextures();

            bool enableMipMap = SupportsReflectionMipmaps(width, height);

            RenderTextureDescriptor colorDescriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.DefaultHDR, 0)
            {
                depthBufferBits = 0,
                depthStencilFormat = GraphicsFormat.None,
                msaaSamples = 1,
                useMipMap = enableMipMap,
                autoGenerateMips = false,
                mipCount = enableMipMap ? UnityEngine.Texture.GenerateAllMips : 1
            };

            RenderTextureDescriptor cameraDescriptor = colorDescriptor;
            cameraDescriptor.depthBufferBits = 24;
            cameraDescriptor.depthStencilFormat = GetReflectionDepthStencilFormat();
            cameraDescriptor.useMipMap = false;
            cameraDescriptor.autoGenerateMips = false;
            cameraDescriptor.mipCount = 1;

            reflectionCameraTexture = new RenderTexture(cameraDescriptor)
            {
                name = $"{label} Camera RT",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            reflectionCameraTexture.Create();
            reflectionCameraTextureHandle = RTHandles.Alloc(reflectionCameraTexture);

            reflectionTexture = new RenderTexture(colorDescriptor)
            {
                name = $"{label} RT",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            reflectionTexture.Create();
            reflectionTextureHandle = RTHandles.Alloc(reflectionTexture);
            AllocatePrefilterTextures(colorDescriptor, reflectionTexture.mipmapCount);
        }

        private void AllocatePrefilterTextures(RenderTextureDescriptor baseDescriptor, int mipCount)
        {
            int levelCount = Mathf.Max(0, mipCount - 1);
            reflectionPrefilterTextures = new RenderTexture[levelCount];
            reflectionPrefilterTextureHandles = new RTHandle[levelCount];

            for (int index = 0; index < levelCount; index++)
            {
                int mipLevel = index + 1;
                RenderTextureDescriptor descriptor = baseDescriptor;
                descriptor.width = Mathf.Max(1, baseDescriptor.width >> mipLevel);
                descriptor.height = Mathf.Max(1, baseDescriptor.height >> mipLevel);
                descriptor.useMipMap = false;
                descriptor.autoGenerateMips = false;
                descriptor.mipCount = 1;

                RenderTexture texture = new RenderTexture(descriptor)
                {
                    name = $"{label} Prefilter Mip {mipLevel}",
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                texture.Create();
                reflectionPrefilterTextures[index] = texture;
                reflectionPrefilterTextureHandles[index] = RTHandles.Alloc(texture);
            }
        }

        private static GraphicsFormat GetReflectionDepthStencilFormat()
        {
            GraphicsFormat depthStencilFormat = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            return depthStencilFormat != GraphicsFormat.None
                ? depthStencilFormat
                : GraphicsFormat.D24_UNorm_S8_UInt;
        }

        private static bool IsCameraReflectionTexture(RenderTexture texture)
        {
            if (texture == null)
            {
                return false;
            }

            RenderTextureDescriptor descriptor = texture.descriptor;
            return descriptor.depthStencilFormat != GraphicsFormat.None;
        }

        private static bool IsColorOnlyReflectionTexture(RenderTexture texture)
        {
            if (texture == null)
            {
                return false;
            }

            RenderTextureDescriptor descriptor = texture.descriptor;
            return texture.depth == 0
                && descriptor.depthBufferBits == 0
                && descriptor.depthStencilFormat == GraphicsFormat.None;
        }

        private static bool SupportsReflectionMipmaps(int width, int height)
        {
            return SystemInfo.npotSupport == NPOTSupport.Full
                || (IsPowerOfTwo(width) && IsPowerOfTwo(height));
        }

        private static bool IsPowerOfTwo(int value)
        {
            return value > 0 && (value & (value - 1)) == 0;
        }

        private void ConfigureReflectionCamera(
            Camera sourceCamera,
            Matrix4x4 reflectionMatrix,
            Vector3 sourcePosition,
            Vector3 planePosition,
            Vector3 clipNormal,
            float cameraPlaneDistance)
        {
            reflectionCamera.CopyFrom(sourceCamera);
            reflectionCamera.enabled = false;
            reflectionCamera.cameraType = CameraType.Reflection;
            reflectionCamera.targetTexture = reflectionCameraTexture;
            reflectionCamera.rect = FullViewportRect;
            reflectionCamera.pixelRect = new Rect(0.0f, 0.0f, reflectionCameraTexture.width, reflectionCameraTexture.height);
            reflectionCamera.aspect = sourceCamera.aspect;
            reflectionCamera.cullingMask = settings.layerMask;
            reflectionCamera.allowMSAA = false;
            reflectionCamera.useOcclusionCulling = false;
            reflectionCamera.nearClipPlane = Mathf.Max(0.001f, settings.reflectionNearClipPlane);
            if (reflectionCamera.farClipPlane <= reflectionCamera.nearClipPlane)
            {
                reflectionCamera.farClipPlane = reflectionCamera.nearClipPlane + 0.001f;
            }

            if (!settings.copyCameraClearFlags)
            {
                reflectionCamera.clearFlags = settings.fallbackClearFlags;
                reflectionCamera.backgroundColor = settings.fallbackBackgroundColor;
            }

            Vector3 reflectedPosition = reflectionMatrix.MultiplyPoint(sourcePosition);
            Vector3 reflectedForward = reflectionMatrix.MultiplyVector(sourceCamera.transform.forward);
            Vector3 reflectedUp = reflectionMatrix.MultiplyVector(sourceCamera.transform.up);
            reflectionCamera.transform.SetPositionAndRotation(reflectedPosition, Quaternion.LookRotation(reflectedForward, reflectedUp));

            Vector3 sourceOffset = sourcePosition - sourceCamera.transform.position;
            Matrix4x4 sourceWorldToCamera = sourceCamera.worldToCameraMatrix;
            if (sourceOffset.sqrMagnitude > 0.0f)
            {
                sourceWorldToCamera *= Matrix4x4.Translate(-sourceOffset);
            }

            Matrix4x4 worldToCamera = sourceWorldToCamera * reflectionMatrix;
            reflectionCamera.worldToCameraMatrix = worldToCamera;

            // The reflection target can be rounded or clamped to a different aspect. Keep
            // the source frustum in XYW, while the reflection camera owns its depth range.
            Matrix4x4 sourceProjection = sourceCamera.projectionMatrix;
            Matrix4x4 captureProjection = reflectionCamera.projectionMatrix;
            captureProjection.SetRow(0, sourceProjection.GetRow(0));
            captureProjection.SetRow(1, sourceProjection.GetRow(1));
            captureProjection.SetRow(3, sourceProjection.GetRow(3));
            reflectionCamera.projectionMatrix = captureProjection;
            if (settings.useObliqueClipPlane)
            {
                Vector3 clipPlanePosition = planePosition;
                if (cameraPlaneDistance < settings.minClipPlaneDistance)
                {
                    clipPlanePosition += clipNormal * (settings.minClipPlaneDistance - cameraPlaneDistance);
                }

                Vector4 clipPlane = CameraSpacePlane(reflectionCamera, clipPlanePosition, clipNormal, settings.clipPlaneOffset);
                reflectionCamera.projectionMatrix = reflectionCamera.CalculateObliqueMatrix(clipPlane);
            }

            reflectionCamera.nonJitteredProjectionMatrix = reflectionCamera.projectionMatrix;
            reflectionCamera.useJitteredProjectionMatrixForTransparentRendering = false;
            reflectionCamera.ResetCullingMatrix();
        }

        private void RenderProfiledReflectionCamera(ScriptableRenderContext context)
        {
            ProfilingSampler sampler = HoDebugPerformanceRegistry.GetSampler("Ho-PLR Reflection Camera");
            CommandBuffer cmd = CommandBufferPool.Get("Ho-PLR Reflection Camera");
            sampler.Begin(cmd);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
#pragma warning disable CS0618
            try
            {
                using (new HoAOStandaloneCameraScope(context))
                    UniversalRenderPipeline.RenderSingleCamera(context, reflectionCamera);
            }
#pragma warning restore CS0618
            finally
            {
                sampler.End(cmd);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }

        private void CopyReflectionCameraTexture(ScriptableRenderContext context)
        {
            if (reflectionCameraTextureHandle == null || reflectionTextureHandle == null)
            {
                return;
            }

            CommandBuffer cmd = CommandBufferPool.Get("Ho-PLR Copy");
            using (new ProfilingScope(cmd, HoDebugPerformanceRegistry.GetSampler("Ho-PLR Copy Prefilter")))
            {
                Blitter.BlitCameraTexture(cmd, reflectionCameraTextureHandle, reflectionTextureHandle);
                BuildReflectionPrefilter(cmd);
            }
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        internal void BuildReflectionPrefilter(CommandBuffer cmd)
        {
            int expectedLevelCount = reflectionTexture != null ? Mathf.Max(0, reflectionTexture.mipmapCount - 1) : 0;
            if (expectedLevelCount == 0)
                return;

            bool prefilterReady = reflectionPrefilterMaterial != null
                && reflectionPrefilterTextures != null
                && reflectionPrefilterTextureHandles != null
                && reflectionPrefilterTextures.Length == expectedLevelCount
                && reflectionPrefilterTextureHandles.Length == expectedLevelCount;

            if (!prefilterReady)
            {
                cmd.GenerateMips(reflectionTexture);
                return;
            }

            RTHandle source = reflectionTextureHandle;
            for (int index = 0; index < expectedLevelCount; index++)
            {
                int mipLevel = index + 1;
                RTHandle destination = reflectionPrefilterTextureHandles[index];
                cmd.SetGlobalFloat(PrefilterRadiusId, 1.0f + mipLevel * 0.25f);
                Blitter.BlitCameraTexture(cmd, source, destination, reflectionPrefilterMaterial, 0);
                cmd.CopyTexture(reflectionPrefilterTextures[index], 0, 0, reflectionTexture, 0, mipLevel);
                source = destination;
            }

            cmd.SetGlobalFloat(PrefilterRadiusId, 1.0f);
        }

        public void Dispose()
        {
            ReleaseReflectionTextures();

            if (reflectionPrefilterMaterial != null)
            {
                CoreUtils.Destroy(reflectionPrefilterMaterial);
                reflectionPrefilterMaterial = null;
            }

            if (reflectionCamera != null)
            {
                DestroyUnityObject(reflectionCamera.gameObject);
                reflectionCamera = null;
            }
        }

        private void ReleaseReflectionTextures()
        {
            ReleasePrefilterTextures();
            ReleaseReflectionTextureHandle();
            if (reflectionTexture != null)
            {
                reflectionTexture.Release();
                DestroyUnityObject(reflectionTexture);
                reflectionTexture = null;
            }

            ReleaseReflectionCameraTextureHandle();
            if (reflectionCameraTexture != null)
            {
                reflectionCameraTexture.Release();
                DestroyUnityObject(reflectionCameraTexture);
                reflectionCameraTexture = null;
            }
        }

        private void ReleasePrefilterTextures()
        {
            if (reflectionPrefilterTextureHandles != null)
            {
                for (int i = 0; i < reflectionPrefilterTextureHandles.Length; i++)
                {
                    reflectionPrefilterTextureHandles[i]?.Release();
                }
            }

            if (reflectionPrefilterTextures != null)
            {
                for (int i = 0; i < reflectionPrefilterTextures.Length; i++)
                {
                    RenderTexture texture = reflectionPrefilterTextures[i];
                    if (texture == null)
                    {
                        continue;
                    }

                    texture.Release();
                    DestroyUnityObject(texture);
                }
            }

            reflectionPrefilterTextureHandles = null;
            reflectionPrefilterTextures = null;
        }

        private void ReleaseReflectionTextureHandle()
        {
            if (reflectionTextureHandle == null)
            {
                return;
            }

            reflectionTextureHandle.Release();
            reflectionTextureHandle = null;
        }

        private void ReleaseReflectionCameraTextureHandle()
        {
            if (reflectionCameraTextureHandle == null)
            {
                return;
            }

            reflectionCameraTextureHandle.Release();
            reflectionCameraTextureHandle = null;
        }

        private static void DestroyUnityObject(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }

        private static Matrix4x4 GetReflectionViewProjectionMatrix(Camera camera)
        {
            Matrix4x4 projection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true);
            return projection * camera.worldToCameraMatrix;
        }

        private static Vector4 CameraSpacePlane(Camera camera, Vector3 position, Vector3 normal, float clipPlaneOffset)
        {
            Vector3 offsetPosition = position + normal * clipPlaneOffset;
            Matrix4x4 worldToCamera = camera.worldToCameraMatrix;
            Vector3 cameraPosition = worldToCamera.MultiplyPoint(offsetPosition);
            Vector3 cameraNormal = worldToCamera.MultiplyVector(normal).normalized;
            return new Vector4(cameraNormal.x, cameraNormal.y, cameraNormal.z, -Vector3.Dot(cameraPosition, cameraNormal));
        }

        private static Matrix4x4 CalculateReflectionMatrix(Vector4 plane)
        {
            Matrix4x4 reflection = Matrix4x4.identity;
            reflection.m00 = 1.0f - 2.0f * plane[0] * plane[0];
            reflection.m01 = -2.0f * plane[0] * plane[1];
            reflection.m02 = -2.0f * plane[0] * plane[2];
            reflection.m03 = -2.0f * plane[3] * plane[0];

            reflection.m10 = -2.0f * plane[1] * plane[0];
            reflection.m11 = 1.0f - 2.0f * plane[1] * plane[1];
            reflection.m12 = -2.0f * plane[1] * plane[2];
            reflection.m13 = -2.0f * plane[3] * plane[1];

            reflection.m20 = -2.0f * plane[2] * plane[0];
            reflection.m21 = -2.0f * plane[2] * plane[1];
            reflection.m22 = 1.0f - 2.0f * plane[2] * plane[2];
            reflection.m23 = -2.0f * plane[3] * plane[2];

            reflection.m30 = 0.0f;
            reflection.m31 = 0.0f;
            reflection.m32 = 0.0f;
            reflection.m33 = 1.0f;
            return reflection;
        }
    }
}
