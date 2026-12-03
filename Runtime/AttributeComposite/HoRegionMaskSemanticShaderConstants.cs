using UnityEngine;
using UnityEngine.Rendering;

namespace lilToon.URP.Extensions.AttributeComposite
{
    internal static class HoRegionMaskSemanticShaderConstants
    {
        /// <summary>语义 pass 的 LightMode：**与数值 pass 分开**（附件格式与数值面不同）。</summary>
        public const string SemanticShaderPassName = "HoSurfaceSemantic";
        public const string SemanticActiveName = "_HoSurfaceSemanticActive";
        /// <summary>逐像素的 owner（16-bit IdentityId，两个字节；与数值 owner 同一个值）。</summary>
        public const string SemanticOwnerTextureName = "_HoSurfaceSemanticOwnerTexture";
        /// <summary>4 张 RGBA8，每张两条 `(SemanticId, value)`：lane 0/1、2/3、4/5、6/7。</summary>
        public const string SemanticLaneTextureNameFormat = "_HoSurfaceSemanticLane{0}Texture";
        /// <summary>lane j 的 SemanticId（来自 `HoSemanticSchema`；身份与遮罩合成共用一份声明）。</summary>
        public const string SemanticLaneIdsNameFormat = "_HoSemanticLaneIds{0}";
        /// <summary>lane j 的物体位掩码（0 = 这条 lane 没有物体位 ⇒ 材质遮罩不写它）。</summary>
        public const string SemanticLaneTagMaskNameFormat = "_HoSemanticLaneTagMasks{0}";

        /// <summary>4 张 RGBA8 = 8 条 lane；词表变宽（&gt; 8 位）时再上 16-lane 分批。</summary>
        public const int SemanticLaneTextureCount = 4;
        public const int SemanticLaneCount = SemanticLaneTextureCount * 2;
        public const int SemanticLaneCountPerTexture = 2;

        /// <summary>语义附件的 MRT 序：0 是 owner，1..4 是四张 lane 图。</summary>
        public const int SemanticOwnerAttachment = 0;
        public const int SemanticLaneAttachmentBase = 1;
        public const int SemanticAttachmentCount = SemanticLaneAttachmentBase + SemanticLaneTextureCount;

        public static readonly int SemanticActiveId = Shader.PropertyToID(SemanticActiveName);
        public static readonly int SemanticOwnerTextureId = Shader.PropertyToID(SemanticOwnerTextureName);
        public static readonly int SemanticLaneIdsId0 = Shader.PropertyToID(string.Format(SemanticLaneIdsNameFormat, 0));
        public static readonly int SemanticLaneIdsId1 = Shader.PropertyToID(string.Format(SemanticLaneIdsNameFormat, 1));
        public static readonly int SemanticLaneTagMasksId0 = Shader.PropertyToID(string.Format(SemanticLaneTagMaskNameFormat, 0));
        public static readonly int SemanticLaneTagMasksId1 = Shader.PropertyToID(string.Format(SemanticLaneTagMaskNameFormat, 1));

        public static readonly ShaderTagId SemanticShaderTagId = new ShaderTagId(SemanticShaderPassName);

        public static int GetSemanticLaneTextureId(int index)
        {
            return Shader.PropertyToID(string.Format(SemanticLaneTextureNameFormat, index));
        }
    }
}
