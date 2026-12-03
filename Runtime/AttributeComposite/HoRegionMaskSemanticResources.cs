using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>Camera-local material qualifier inputs for Region Mask.</summary>
    internal sealed class HoRegionMaskSemanticResources : ContextItem
    {
        public TextureHandle semanticOwnerTexture;
        public readonly TextureHandle[] semanticLaneTextures = new TextureHandle[HoRegionMaskSemanticShaderConstants.SemanticLaneTextureCount];
        public TextureHandle semanticWrittenCoverageTexture;
        public TextureHandle semanticWeightedCoverageTexture;
        public TextureHandle semanticAssociationStatusTexture;
        public HoSemanticSampleDomain semanticSampleDomain;
        public string semanticPrecisionStatus = "Not recorded";

        public bool HasSemanticLanes => semanticOwnerTexture.IsValid() && semanticLaneTextures[0].IsValid();
        public bool HasCorrelatedSemantics => semanticSampleDomain.IsValid && semanticWrittenCoverageTexture.IsValid() &&
            semanticWeightedCoverageTexture.IsValid() && semanticAssociationStatusTexture.IsValid();

        public override void Reset()
        {
            semanticOwnerTexture = TextureHandle.nullHandle;
            semanticWrittenCoverageTexture = TextureHandle.nullHandle;
            semanticWeightedCoverageTexture = TextureHandle.nullHandle;
            semanticAssociationStatusTexture = TextureHandle.nullHandle;
            semanticSampleDomain = default;
            semanticPrecisionStatus = "Not recorded";
            System.Array.Fill(semanticLaneTextures, TextureHandle.nullHandle);
        }
    }
}
