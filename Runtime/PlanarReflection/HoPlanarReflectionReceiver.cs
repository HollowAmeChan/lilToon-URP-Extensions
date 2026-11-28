using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.PlanarReflection
{
    [Serializable]
    public sealed class HoPlanarReflectionReceiver
    {
        private const string ProbeReceiverTag = "HoPlanarProbeReceiver";
        private const string TransparentProbeTag = "HoPlanarProbeTransparent";
        private static readonly int CaptureValid = Shader.PropertyToID("_HoPLRCaptureValid");

        [SerializeField] private MeshRenderer targetRenderer;
        [SerializeField, Min(0)] private int sourceMaterialIndex;
        [SerializeField, Min(0)] private int submeshIndex;
        [SerializeField, InspectorName("捕获时保留底网格"), Tooltip("仅影响镜像相机中的底材质。多个子网格绑定到同一个 Renderer 时，任一条目开启即可保留整个 Renderer。")]
        private bool includeInCapture;
        [SerializeField, InspectorName("沿视线投到镜面"), Tooltip("把反射固定在探针平面上，适合迁移有微小高差的旧镜面。关闭时按接收网格的实际位置投影。")]
        private bool projectOnProbePlane;
        [SerializeField] private ReflectionParameters reflection = new ReflectionParameters();

        [NonSerialized] private MaterialPropertyBlock properties;
        [NonSerialized] private List<Material> sourceMaterials;
        [NonSerialized] private MaterialPropertyBlock originalSlotProperties;
        [NonSerialized] private MeshRenderer boundRenderer;
        [NonSerialized] private int boundMaterialIndex;

        internal MeshRenderer Renderer => targetRenderer;
        internal int MaterialIndex => sourceMaterialIndex;
        internal bool IncludeInCapture => includeInCapture;

        internal bool HasBinding(out bool transparent)
        {
            return TryGetSourceMaterial(out Material material, out transparent) &&
                material.GetFloat("_UseEnvironmentLighting") > 0.5f &&
                material.GetFloat("_EnvironmentReflections") > 0.5f &&
                material.GetFloat("_EnvironmentReflectionStrength") > 0f &&
                reflection != null && reflection.strength > 0f && reflection.tint.a > 0f;
        }

        internal bool TryGetSourceMaterial(out Material sourceMaterial, out bool transparent)
        {
            sourceMaterial = null;
            transparent = false;
            if (targetRenderer == null || !targetRenderer.TryGetComponent(out MeshFilter filter))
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
            if (!material || material.GetTag(ProbeReceiverTag, false) != "1")
                return false;

            transparent = material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT");
            if (transparent ? material.GetTag(TransparentProbeTag, false) != "1" ||
                material.renderQueue < (int)RenderQueue.Transparent : material.renderQueue > (int)RenderQueue.GeometryLast)
                return false;
            sourceMaterial = material;
            return true;
        }

        internal void Bind(RenderTexture capture, Matrix4x4 captureVP, Transform plane, Vector3 influenceExtents)
        {
            properties ??= new MaterialPropertyBlock();
            originalSlotProperties ??= new MaterialPropertyBlock();
            targetRenderer.GetPropertyBlock(originalSlotProperties, sourceMaterialIndex);
            if (originalSlotProperties.isEmpty)
                targetRenderer.GetPropertyBlock(properties);
            else
                targetRenderer.GetPropertyBlock(properties, sourceMaterialIndex);

            ApplyCapture(properties, capture, captureVP, plane, influenceExtents);
            properties.SetFloat(CaptureValid, 1f);
            targetRenderer.SetPropertyBlock(properties, sourceMaterialIndex);
            boundRenderer = targetRenderer;
            boundMaterialIndex = sourceMaterialIndex;
        }

        internal void RestoreBinding()
        {
            if (boundRenderer)
                boundRenderer.SetPropertyBlock(originalSlotProperties.isEmpty ? null : originalSlotProperties, boundMaterialIndex);
            boundRenderer = null;
        }

        private void ApplyCapture(MaterialPropertyBlock block, RenderTexture capture, Matrix4x4 captureVP,
            Transform plane, Vector3 influenceExtents)
        {
            reflection.Apply(block);
            block.SetTexture("_HoPLRCapture", capture);
            block.SetMatrix("_HoPLRCaptureVP", captureVP);
            block.SetFloat("_HoPLRMaxMip", Mathf.Max(0, capture.mipmapCount - 1));
            block.SetVector("_HoPLRPlanePosition", plane.position);
            block.SetVector("_HoPLRPlaneRight", plane.right);
            block.SetVector("_HoPLRPlaneUp", plane.up);
            block.SetVector("_HoPLRPlaneForward", plane.forward);
            block.SetVector("_HoPLRInfluenceExtents", influenceExtents);
            block.SetFloat("_HoPLRProjectOnProbePlane", projectOnProbePlane ? 1f : 0f);
        }

        [Serializable]
        private sealed class ReflectionParameters
        {
            [Range(0, 2)] public float strength = 1;
            [ColorUsage(true, true)] public Color tint = Color.white;
            [Range(0, 1), InspectorName("最低光滑度"),
             Tooltip("低于此值的表面不显示探针反射。设为 1 时仅完全光滑的镜面可见。模糊程度由来源材质的光滑度与反射 mip 决定。")]
            public float minimumSmoothness;
            [Range(0, 32)] public float edgeFade;
            public float fadeStart;
            public float fadeEnd;
            public bool flipY;

            public void Apply(MaterialPropertyBlock block)
            {
                block.SetVector("_HoPLRReflectionTint", tint);
                block.SetVector("_HoPLRReflectionResponse", new Vector4(strength, minimumSmoothness, edgeFade, flipY ? 1 : 0));
                block.SetVector("_HoPLRReflectionDistance", new Vector4(fadeStart, fadeEnd, 0, 0));
            }
        }
    }
}
