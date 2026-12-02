#pragma warning disable CS0618, CS0672

using System;
using System.Collections.Generic;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.AttributeComposite
{
    /// <summary>Publishes the scene catalog before any pass needs per-draw surface queries.</summary>
    internal sealed class HoACSurfacePublicationPass : ScriptableRenderPass
    {
        private static readonly int RegionInfoId = Shader.PropertyToID("_HoACRegionInfo");
        private static readonly int MembershipId = Shader.PropertyToID("_HoACRegionMembership");
        // Binding names are also used by installed material writers.
        private static readonly int SemanticBindingsId = Shader.PropertyToID("_HoCharacterRegionMasks");
        private static readonly int SemanticBindingsEnabledId = Shader.PropertyToID("_HoCharacterRegionMasksEnabled");
        private static readonly List<(Component owner, Func<HoObjectBufferGroup> scope, Func<int, string> selection)> Sources = new();
        private static readonly HashSet<int> CompiledScopes = new();
        private static readonly uint[] SemanticBits = new uint[1 << 16];
        private static GraphicsBuffer semanticBuffer;
        private static GraphicsBuffer emptyBuffer;
        private static int lastCatalogRevision = -1;
        private static bool projectionDirty = true;
        private static bool projectionUploadDirty;

        internal HoACSurfacePublicationPass() { renderPassEvent = RenderPassEvent.BeforeRendering; }

        private sealed class PassData
        {
            public BufferHandle membership;
            public BufferHandle semanticBindings;
            public Vector4 regionInfo;
        }

        internal static void Register(Component owner, Func<HoObjectBufferGroup> scope, Func<int, string> selection)
        {
            Unregister(owner);
            Sources.Add((owner, scope, selection));
        }

        internal static void Unregister(Component owner)
        {
            Sources.RemoveAll(source => source.owner == owner);
            Invalidate();
        }

        internal static void Invalidate() => projectionDirty = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        private static void Initialize()
        {
            if (HoObjectBufferRegistry.SupportsStructuredBuffer)
            {
                emptyBuffer ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, sizeof(uint)) { name = "Ho AC Empty Surface Data" };
                emptyBuffer.SetData(new uint[1]);
                Shader.SetGlobalBuffer(MembershipId, emptyBuffer);
                Shader.SetGlobalBuffer(SemanticBindingsId, emptyBuffer);
            }
            ResetGlobalState();
            Application.quitting -= Release;
            Application.quitting += Release;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Release;
            UnityEditor.EditorApplication.quitting -= Release;
            UnityEditor.EditorApplication.quitting += Release;
#endif
        }

        internal static void ResetGlobalState()
        {
            Shader.SetGlobalVector(RegionInfoId, Vector4.zero);
            Shader.SetGlobalFloat(SemanticBindingsEnabledId, 0);
        }

        private static void Release()
        {
            semanticBuffer?.Dispose();
            emptyBuffer?.Dispose();
            semanticBuffer = null;
            emptyBuffer = null;
            Invalidate();
            ResetGlobalState();
        }

        private static void RebuildSemanticBits()
        {
            int revision = HoACSurfaceCatalog.Revision;
            if (!projectionDirty && lastCatalogRevision == revision) return;
            projectionDirty = false;
            lastCatalogRevision = revision;
            Array.Clear(SemanticBits, 0, SemanticBits.Length);
            CompiledScopes.Clear();
            foreach (var source in Sources)
            {
                if (source.owner == null) continue;
                var mask = source.scope();
                if (HoACSurfaceCatalog.TryGetScope(mask, out int scope) && CompiledScopes.Add(scope))
                    HoACSurfaceCatalog.ProjectSemanticLanes(mask, scope, source.selection, SemanticBits);
            }
            projectionUploadDirty = true;
        }

        internal static uint GetSemanticBits(uint identity)
        {
            RebuildSemanticBits();
            return identity < SemanticBits.Length ? SemanticBits[identity] : 0;
        }

        private static Vector4 Capture(out GraphicsBuffer membership, out GraphicsBuffer bindings)
        {
            RebuildSemanticBits();
            bool hasBindings = CompiledScopes.Count != 0;
            if (hasBindings)
            {
                if (semanticBuffer == null || !semanticBuffer.IsValid())
                {
                    semanticBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, SemanticBits.Length, sizeof(uint))
                        { name = "Ho AC Surface Semantic Bindings" };
                    projectionUploadDirty = true;
                }
                if (projectionUploadDirty)
                {
                    semanticBuffer.SetData(SemanticBits);
                    projectionUploadDirty = false;
                }
            }
            membership = HoObjectBufferRegistry.MembershipBuffer ?? emptyBuffer;
            bindings = hasBindings ? semanticBuffer : emptyBuffer;
            return new Vector4(HoObjectBufferRegistry.SelectionCount, HoObjectBufferRegistry.PartRowCount, hasBindings ? 1 : 0, 0);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            if (emptyBuffer == null || !emptyBuffer.IsValid()) return;
            Vector4 info = Capture(out GraphicsBuffer membership, out GraphicsBuffer bindings);
            var resources = frameData.GetOrCreate<HoAttributeCompositeRenderGraphResources>();
            using (var builder = graph.AddRasterRenderPass<PassData>("Ho-AC Publish Surface Queries", out var data))
            {
                data.membership = resources.regionMembership = graph.ImportBuffer(membership);
                data.semanticBindings = resources.surfaceSemanticBindings = membership == bindings
                    ? data.membership : graph.ImportBuffer(bindings);
                data.regionInfo = info;
                builder.UseBuffer(data.membership, AccessFlags.Read);
                if (membership != bindings) builder.UseBuffer(data.semanticBindings, AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext c) =>
                {
                    c.cmd.SetGlobalBuffer(MembershipId, d.membership);
                    c.cmd.SetGlobalBuffer(SemanticBindingsId, d.semanticBindings);
                    c.cmd.SetGlobalVector(RegionInfoId, d.regionInfo);
                    c.cmd.SetGlobalFloat(SemanticBindingsEnabledId, d.regionInfo.z);
                });
            }
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData data)
        {
            if (emptyBuffer == null || !emptyBuffer.IsValid()) return;
            Vector4 info = Capture(out GraphicsBuffer membership, out GraphicsBuffer bindings);
            CommandBuffer cmd = CommandBufferPool.Get("Ho-AC Publish Surface Queries");
            cmd.SetGlobalBuffer(MembershipId, membership);
            cmd.SetGlobalBuffer(SemanticBindingsId, bindings);
            cmd.SetGlobalVector(RegionInfoId, info);
            cmd.SetGlobalFloat(SemanticBindingsEnabledId, info.z);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
