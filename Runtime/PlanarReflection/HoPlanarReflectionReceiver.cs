using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.PlanarReflection
{
    [Serializable]
    public sealed class HoPlanarReflectionReceiver
    {
        internal const string ShaderResourceName = "HoPlanarReflectionReceiver";
        private const string EnvironmentSurfaceTag = "HoEnvironmentSurface";

        [SerializeField] private MeshRenderer targetRenderer;
        [SerializeField, Min(0)] private int sourceMaterialIndex;
        [SerializeField, Min(0)] private int submeshIndex;
        [SerializeField, InspectorName("捕获时保留底网格"), Tooltip("仅影响镜像相机中的底材质。多个子网格绑定到同一个 Renderer 时，任一条目开启即可保留整个 Renderer。")]
        private bool includeInCapture;
        [SerializeField, InspectorName("沿视线投到镜面"), Tooltip("把反射固定在探针平面上，适合迁移有微小高差的旧镜面。关闭时按接收网格的实际位置投影。")]
        private bool projectOnProbePlane;
        [SerializeField] private SurfaceParameters surface = new SurfaceParameters();
        [SerializeField] private ReflectionParameters reflection = new ReflectionParameters();
        [SerializeField, HideInInspector] private Material synchronizedMaterial;
        [SerializeField, HideInInspector] private bool importedReflectionParameters;

        [NonSerialized] private MaterialPropertyBlock properties;
        [NonSerialized] private List<Material> sourceMaterials;

        internal MeshRenderer Renderer => targetRenderer;
        internal int SubmeshIndex => submeshIndex;
        internal bool IncludeInCapture => includeInCapture;

        internal bool TryGetMesh(out Mesh mesh)
        {
            return TryGetBinding(out mesh, out Material sourceMaterial) && CanReceive(sourceMaterial);
        }

        private bool TryGetBinding(out Mesh mesh, out Material sourceMaterial)
        {
            mesh = null;
            sourceMaterial = null;
            if (targetRenderer == null || targetRenderer.isPartOfStaticBatch ||
                !targetRenderer.TryGetComponent(out MeshFilter filter))
                return false;

            Mesh candidate = filter.sharedMesh;
            if (candidate == null || submeshIndex < 0 || submeshIndex >= candidate.subMeshCount)
                return false;

            sourceMaterials ??= new List<Material>();
            targetRenderer.GetSharedMaterials(sourceMaterials);
            if (sourceMaterialIndex < 0 || sourceMaterialIndex >= sourceMaterials.Count)
                return false;

            // Unity assigns any slots beyond the mesh's submesh count to the final submesh.
            if (Mathf.Min(sourceMaterialIndex, candidate.subMeshCount - 1) != submeshIndex)
                return false;

            Material material = sourceMaterials[sourceMaterialIndex];
            if (!IsOpaqueDepthWriter(material))
                return false;

            mesh = candidate;
            sourceMaterial = material;
            return true;
        }

        private static bool IsOpaqueDepthWriter(Material material)
        {
            if (material == null || material.shader == null || material.renderQueue > (int)RenderQueue.GeometryLast ||
                material.IsKeywordEnabled("_ALPHATEST_ON") || material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))
                return false;

            string renderType = material.GetTag("RenderType", false);
            return renderType != "Transparent" && renderType != "TransparentCutout" &&
                GetFloat(material, "_Surface", 0) < 0.5f && GetFloat(material, "_AlphaClip", 0) < 0.5f &&
                GetFloat(material, "_AlphaToMask", 0) < 0.5f && GetFloat(material, "_ZWrite", 1) > 0.5f &&
                GetFloat(material, "_SrcBlend", (int)BlendMode.One) == (int)BlendMode.One &&
                GetFloat(material, "_DstBlend", (int)BlendMode.Zero) == (int)BlendMode.Zero;
        }

        private static float GetFloat(Material material, string property, float fallback)
            => material.HasProperty(property) ? material.GetFloat(property) : fallback;

        internal static bool IsEnvironmentSurface(Material material)
            => material && material.shader && material.GetTag(EnvironmentSurfaceTag, false) == "1";

        internal bool Synchronize()
        {
            if (!TryGetBinding(out _, out Material sourceMaterial) || !IsEnvironmentSurface(sourceMaterial))
                return false;

            SynchronizeEnvironment(sourceMaterial);
            return true;
        }

        private void SynchronizeEnvironment(Material material)
        {
            surface ??= new SurfaceParameters();
            reflection ??= new ReflectionParameters();
            surface.ReadFromEnvironment(material);
            if (!importedReflectionParameters)
            {
                reflection = new ReflectionParameters();
                if (material.HasProperty("_PlanarReflectionStrength"))
                    reflection.ReadFromEnvironment(material);
                importedReflectionParameters = true;
            }

            synchronizedMaterial = material;
        }

        private bool CanReceive(Material sourceMaterial)
        {
            if (synchronizedMaterial != sourceMaterial && IsEnvironmentSurface(sourceMaterial))
                SynchronizeEnvironment(sourceMaterial);
            surface ??= new SurfaceParameters();
            reflection ??= new ReflectionParameters();
            return surface.environmentWeight > 0f && reflection.strength > 0f && reflection.tint.a > 0f;
        }

        internal bool Draw(Camera camera, Material material, RenderTexture capture, Matrix4x4 captureVP,
            Transform plane, Vector3 influenceExtents)
        {
            if (camera == null || material == null || capture == null || !capture.IsCreated() || plane == null ||
                !TryGetBinding(out Mesh mesh, out Material sourceMaterial) ||
                !targetRenderer.enabled || targetRenderer.forceRenderingOff || !targetRenderer.gameObject.activeInHierarchy)
                return false;

            int layer = targetRenderer.gameObject.layer;
            if ((camera.cullingMask & (1 << layer)) == 0)
                return false;

            if (!CanReceive(sourceMaterial))
                return false;

            properties ??= new MaterialPropertyBlock();
            properties.Clear();
            surface.Apply(properties);
            reflection.Apply(properties);
            properties.SetTexture("_HoPLRCapture", capture);
            properties.SetMatrix("_HoPLRCaptureVP", captureVP);
            properties.SetFloat("_HoPLRMaxMip", Mathf.Max(0, capture.mipmapCount - 1));
            properties.SetVector("_HoPLRPlanePosition", plane.position);
            properties.SetVector("_HoPLRPlaneRight", plane.right);
            properties.SetVector("_HoPLRPlaneUp", plane.up);
            properties.SetVector("_HoPLRPlaneForward", plane.forward);
            properties.SetVector("_HoPLRInfluenceExtents", influenceExtents);
            properties.SetFloat("_HoPLRProjectOnProbePlane", projectOnProbePlane ? 1f : 0f);

            var renderParams = new RenderParams(material)
            {
                camera = camera,
                matProps = properties,
                layer = layer,
                worldBounds = targetRenderer.bounds,
                renderingLayerMask = targetRenderer.renderingLayerMask,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off,
                motionVectorMode = MotionVectorGenerationMode.ForceNoMotion
            };
            Graphics.RenderMesh(renderParams, mesh, submeshIndex, targetRenderer.localToWorldMatrix);
            return true;
        }

        [Serializable]
        private struct SurfaceTexture
        {
            public Texture texture;
            public Vector2 scale;
            public Vector2 offset;

            public static SurfaceTexture Identity => new SurfaceTexture { scale = Vector2.one };

            public static SurfaceTexture Read(Material material, string property)
            {
                return new SurfaceTexture
                {
                    texture = material.GetTexture(property),
                    scale = material.GetTextureScale(property),
                    offset = material.GetTextureOffset(property)
                };
            }

            public void Apply(MaterialPropertyBlock block, string property, string transformProperty, bool useShaderDefault = false)
            {
                if (texture != null || !useShaderDefault)
                    block.SetTexture(property, texture != null ? texture : Texture2D.whiteTexture);
                block.SetVector(transformProperty, new Vector4(scale.x, scale.y, offset.x, offset.y));
            }
        }

        [Serializable]
        private sealed class SurfaceParameters
        {
            [ColorUsage(false, true)] public Color baseColor = Color.white;
            public SurfaceTexture baseMap = SurfaceTexture.Identity;
            public CullMode cull = CullMode.Back;
            public bool useNormalMap;
            public bool flipBackfaceNormal;
            public SurfaceTexture normalMap = SurfaceTexture.Identity;
            [Range(0, 2)] public float normalStrength = 1;
            public bool usePackedPbr;
            public SurfaceTexture packedPbrMap = SurfaceTexture.Identity;
            public SurfaceTexture metallicMap = SurfaceTexture.Identity;
            public SurfaceTexture reflectanceMap = SurfaceTexture.Identity;
            public SurfaceTexture smoothnessMap = SurfaceTexture.Identity;
            [Range(0, 1)] public float metallic;
            [Range(0, 1)] public float reflectance = 0.04f;
            [Range(0, 1)] public float smoothness = 0.5f;
            public SurfaceTexture occlusionMap = SurfaceTexture.Identity;
            [Range(0, 3)] public float occlusionSource;
            [Range(0, 1)] public float bakedOcclusionStrength = 1;
            [Range(0, 1)] public float realtimeOcclusionStrength = 1;
            public bool realtimeOcclusionAffectsDiffuseOnly;
            [Min(0)] public float environmentWeight = 1;

            public void ReadFromEnvironment(Material material)
            {
                // Preserve the stored HDR value when passing it to a property block.
                baseColor = material.GetVector("_BaseColor");
                baseMap = SurfaceTexture.Read(material, "_BaseMap");
                cull = (CullMode)material.GetInt("_Cull");
                if (cull < CullMode.Off || cull > CullMode.Back)
                    cull = CullMode.Back;
                normalMap = SurfaceTexture.Read(material, "_BumpMap");
                useNormalMap = material.IsKeywordEnabled("_NORMALMAP");
                flipBackfaceNormal = material.GetFloat("_FlipNormal") > 0.5f;
                normalStrength = material.GetFloat("_BumpScale");
                usePackedPbr = material.GetFloat("_PBRInputMode") >= 0.5f;
                packedPbrMap = SurfaceTexture.Read(material, "_PBRMap");
                metallicMap = SurfaceTexture.Read(material, "_MetallicGlossMap");
                reflectanceMap = SurfaceTexture.Read(material, "_ReflectanceTex");
                smoothnessMap = SurfaceTexture.Read(material, "_SmoothnessTex");
                metallic = material.GetFloat("_Metallic");
                reflectance = material.GetFloat("_Reflectance");
                smoothness = material.GetFloat("_Smoothness");
                occlusionMap = SurfaceTexture.Read(material, "_AOMap");
                occlusionSource = material.GetFloat("_AOSource");
                bakedOcclusionStrength = material.GetFloat("_AOStrength");
                realtimeOcclusionStrength = material.GetFloat("_RealtimeAOStrength");
                realtimeOcclusionAffectsDiffuseOnly = material.IsKeywordEnabled("_ENVIRONMENT_DIFFUSE_AO");
                environmentWeight = material.GetFloat("_UseEnvironmentLighting") >= 0.5f &&
                    material.GetFloat("_EnvironmentReflections") > 0.5f
                    ? material.GetFloat("_EnvironmentReflectionStrength") : 0;
            }

            public void Apply(MaterialPropertyBlock block)
            {
                baseMap.Apply(block, "_BaseMap", "_BaseMap_ST");
                normalMap.Apply(block, "_BumpMap", "_BumpMap_ST", useShaderDefault: true);
                packedPbrMap.Apply(block, "_PBRMap", "_PBRMap_ST");
                metallicMap.Apply(block, "_MetallicGlossMap", "_MetallicGlossMap_ST");
                reflectanceMap.Apply(block, "_ReflectanceTex", "_ReflectanceTex_ST");
                smoothnessMap.Apply(block, "_SmoothnessTex", "_SmoothnessTex_ST");
                occlusionMap.Apply(block, "_AOMap", "_AOMap_ST");
                block.SetVector("_BaseColor", baseColor);
                block.SetFloat("_HoPLRCull", (float)cull);
                block.SetVector("_HoPLRSurfacePBR", new Vector4(metallic, reflectance, smoothness, normalStrength));
                block.SetVector("_HoPLRSurfaceFlags", new Vector4(
                    usePackedPbr ? 1 : 0, useNormalMap ? 1 : 0,
                    flipBackfaceNormal ? 1 : 0, realtimeOcclusionAffectsDiffuseOnly ? 1 : 0));
                block.SetVector("_HoPLRSurfaceAO", new Vector4(
                    occlusionSource, bakedOcclusionStrength, realtimeOcclusionStrength, environmentWeight));
            }
        }

        [Serializable]
        private sealed class ReflectionParameters
        {
            [Range(0, 2)] public float strength = 1;
            [ColorUsage(true, true)] public Color tint = Color.white;
            [Range(0, 1)] public float minimumSmoothness;
            [Range(0, 32)] public float edgeFade;
            public float fadeStart;
            public float fadeEnd;
            public bool flipY;

            public void ReadFromEnvironment(Material material)
            {
                strength = material.GetFloat("_PlanarReflectionStrength");
                tint = material.GetVector("_PlanarReflectionTint");
                minimumSmoothness = material.GetFloat("_PlanarReflectionMinSmoothness");
                edgeFade = material.GetFloat("_PlanarReflectionEdgeFade");
                fadeStart = material.GetFloat("_PlanarReflectionFadeStart");
                fadeEnd = material.GetFloat("_PlanarReflectionFadeEnd");
                flipY = material.GetFloat("_PlanarReflectionFlipY") > 0.5f;
            }

            public void Apply(MaterialPropertyBlock block)
            {
                block.SetVector("_HoPLRReflectionTint", tint);
                block.SetVector("_HoPLRReflectionResponse", new Vector4(strength, minimumSmoothness, edgeFade, flipY ? 1 : 0));
                block.SetVector("_HoPLRReflectionDistance", new Vector4(fadeStart, fadeEnd, 0, 0));
            }
        }
    }
}
