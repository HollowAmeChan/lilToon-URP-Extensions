using UnityEngine;

namespace lilToon.URP.Extensions.AttributeComposite
{
    public enum HoACQueryKind
    {
        [InspectorName("物体总覆盖率")] TotalCoverage = 0,
        [InspectorName("材质语义覆盖率")] Semantic = 1,
        [InspectorName("区域遮罩范围")] Group = 2,
        [InspectorName("完整身份")] Identity = 3,
        [InspectorName("场景几何")] Geometry = 4,
        [InspectorName("描边视觉壳")] Outline = 5,
        [InspectorName("全屏")] Screen = 6,
        [InspectorName("具名选区")] SelectionGroup = 7,
        [InspectorName("具名选区 + 材质限定")] SelectionWithMaterial = 8
    }

    public enum HoACMaskDomain
    {
        [InspectorName("全屏")] Screen = 0,
        [InspectorName("已登记物体")] Objects = 1,
        [InspectorName("场景几何")] Geometry = 2,
        [InspectorName("描边视觉壳")] Outline = 3
    }

    /// <summary>名字只在 CPU 解析；GPU 接收类型、数值、范围和解析状态，不混用 ID 空间。</summary>
    public readonly struct HoACQueryDescriptor
    {
        public readonly HoACQueryKind Kind;
        public readonly int Value;
        public readonly HoACMaskDomain Domain;
        public readonly int SemanticId;
        public readonly int MaterialLane;
        public readonly string Error;
        public bool IsValid => SemanticId > 0 && Error == null;
        public bool NeedsIdentity => Kind == HoACQueryKind.TotalCoverage || Kind == HoACQueryKind.Group ||
            Kind == HoACQueryKind.Identity || NeedsNamedSelection || Domain == HoACMaskDomain.Objects;
        public bool NeedsNamedSelection => Kind is HoACQueryKind.SelectionGroup or HoACQueryKind.SelectionWithMaterial;
        public bool NeedsSelection => Kind is HoACQueryKind.Semantic or HoACQueryKind.SelectionWithMaterial;
        public bool NeedsGeometry => Kind == HoACQueryKind.Geometry || Domain == HoACMaskDomain.Geometry;
        public bool NeedsOutline => Kind == HoACQueryKind.Outline || Domain == HoACMaskDomain.Outline;
        // w = expected semantic ID (or 1 for other query kinds); 0 = resolution failed.
        public Vector4 ShaderValue => new Vector4((int)Kind, Value, (int)Domain,
            IsValid ? Kind == HoACQueryKind.SelectionWithMaterial ? MaterialLane * 256 + SemanticId : SemanticId : 0);

        internal string DescribeMissingInput(bool published, Vector4 flags)
        {
            if (!IsValid) return Error ?? "AC 查询尚未解析。";
            if (!published) return "AC 本相机未发布输入，请检查 Feature 启用与顺序。";
            if (NeedsIdentity && flags.x < 0.5f) return "AC 缺少区域遮罩的表面身份。";
            if (NeedsSelection && flags.y < 0.5f) return "AC 缺少 Selection 池。";
            if (NeedsGeometry && flags.z < 0.5f) return "AC 缺少 GB 场景几何。";
            if (NeedsOutline && flags.w < 0.5f) return "AC 缺少 GB 描边视觉壳。";
            return null;
        }

        private HoACQueryDescriptor(HoACQueryKind kind, int value, HoACMaskDomain domain, int semanticId, string error, int materialLane = 0)
        {
            Kind = kind; Value = value; Domain = domain; SemanticId = semanticId; Error = error; MaterialLane = materialLane;
        }

        internal static HoACQueryDescriptor ResolveLocalSelection(ObjectBuffer.HoObjectBufferGroup mask, string localId, HoACMaskDomain domain)
        {
            int id = HoACSurfaceCatalog.ResolveLocalSelection(mask, localId);
            return new HoACQueryDescriptor(HoACQueryKind.SelectionGroup, id, domain, 1, id == 0 ? "未指定有效的选区。" : null);
        }

        public static HoACQueryDescriptor Resolve(HoACQueryKind kind, string semanticName, int id, HoACMaskDomain domain, string materialSemantic = null)
        {
            string error = null;
            int value = id;
            int semanticId = 1;
            if (!System.Enum.IsDefined(typeof(HoACQueryKind), kind) ||
                !System.Enum.IsDefined(typeof(HoACMaskDomain), domain))
                error = "未知的 AC 查询类型或范围。";
            else if (kind == HoACQueryKind.Semantic)
            {
                if (!HoSemanticSchema.TryGetByName(semanticName, out HoSemanticEntry entry))
                    error = $"未声明的语义：'{semanticName}'。";
                else if (entry.laneIndex < 0 || entry.laneIndex >= HoSemanticSchema.ResolvedLaneCount)
                    error = $"语义 '{semanticName}' 尚无 Selection 产出。";
                else { value = entry.laneIndex; semanticId = entry.semanticId; }
            }
            else if (kind is HoACQueryKind.SelectionGroup or HoACQueryKind.SelectionWithMaterial)
            {
                value = HoACSurfaceCatalog.ResolveSharedSelection(semanticName);
                if (value == 0) error = $"找不到共享选区 '{semanticName}'。请检查区域遮罩中发布的共享名称。";
                else if (kind == HoACQueryKind.SelectionWithMaterial)
                {
                    var material = Resolve(HoACQueryKind.Semantic, materialSemantic, 0, domain);
                    if (!material.IsValid) error = material.Error;
                    else return new HoACQueryDescriptor(kind, value, domain, material.SemanticId, null, material.Value);
                }
            }
            else if (kind == HoACQueryKind.Group && (id < 1 || id > 255))
                error = "遮罩 ID 必须在 1..255。";
            else if (kind == HoACQueryKind.Identity && (id < 256 || id > 65535))
                error = "完整身份必须包含非零遮罩 ID，表面槽位可以为 0。";
            return new HoACQueryDescriptor(kind, value, domain, semanticId, error);
        }
    }
}
