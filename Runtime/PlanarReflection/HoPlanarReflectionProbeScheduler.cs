using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace lilToon.URP.Extensions.PlanarReflection
{
    internal static class HoPlanarReflectionProbeScheduler
    {
        internal const int MaxProbesPerCamera = 3;
        private const int CameraCacheLifetime = 120;
        private const float MaxCachedViewerShiftSquared = 4f;
        private const float MinCachedViewerAlignment = 0.966f;

        private static readonly List<HoPlanarReflectionProbe> probes = new List<HoPlanarReflectionProbe>();
        private static readonly Dictionary<Camera, Viewer> viewers = new Dictionary<Camera, Viewer>();
        private static readonly List<Camera> expiredViewers = new List<Camera>();
        private static readonly List<Candidate> candidates = new List<Candidate>();
        private static readonly Plane[] frustum = new Plane[6];
        private static readonly List<(Renderer renderer, bool previous)> hidden = new List<(Renderer, bool)>();
        private static readonly HashSet<MeshRenderer> visibleDuringCapture = new HashSet<MeshRenderer>();
        private static readonly HashSet<(MeshRenderer renderer, int submesh)> submitted =
            new HashSet<(MeshRenderer, int)>();
        private static readonly List<(HoPlanarReflectionProbe probe, HoPlanarReflectionReceiver receiver)>
            transparentBindings = new List<(HoPlanarReflectionProbe, HoPlanarReflectionReceiver)>();

        private static Material receiverMaterial;
        private static Camera boundCamera;
        private static bool rendering;

        private readonly struct Candidate
        {
            internal readonly HoPlanarReflectionProbe probe;
            internal readonly float coverage;
            internal Candidate(HoPlanarReflectionProbe probe, float coverage)
            {
                this.probe = probe;
                this.coverage = coverage;
            }
        }

        private sealed class Viewer
        {
            internal readonly CaptureSlot[] captures = { new CaptureSlot(), new CaptureSlot(), new CaptureSlot() };
            internal int frame = -1;
            internal int captureCount;
            internal HoPlanarReflectionProbeSnapshot snapshot;

            internal void Reset()
            {
                foreach (CaptureSlot slot in captures)
                    slot.Reset();
            }

            internal bool HadProbe(HoPlanarReflectionProbe probe)
            {
                foreach (CaptureSlot slot in captures)
                    if (slot.probe == probe)
                        return true;
                return false;
            }

            internal CaptureSlot FindSlot(HoPlanarReflectionProbe probe)
            {
                foreach (CaptureSlot slot in captures)
                    if (slot.probe == probe)
                        return slot;
                foreach (CaptureSlot slot in captures)
                    if (!slot.probe)
                        return slot;
                return null;
            }
        }

        private sealed class CaptureSlot
        {
            internal readonly HoPlanarReflectionCapture capture = new HoPlanarReflectionCapture();
            internal HoPlanarReflectionProbe probe;
            internal int frame = -1;
            internal Matrix4x4 matrix;
            internal Matrix4x4 projection;
            internal Vector3 viewerPosition;
            internal Vector3 viewerForward;
            internal Vector3 planePosition;
            internal Vector3 planeNormal;
            internal HoPlanarReflectionCaptureSettings settings;

            internal void Reset()
            {
                capture.Dispose();
                probe = null;
                frame = -1;
            }

            internal bool HasValidData(Camera camera)
            {
                return probe && frame >= 0 && capture.IsReady
                    && projection == camera.nonJitteredProjectionMatrix
                    && settings.Equals(probe.CaptureSettings)
                    && planePosition == probe.transform.position && planeNormal == probe.transform.up
                    && Vector3.Dot(viewerForward, camera.transform.forward) >= MinCachedViewerAlignment
                    && (viewerPosition - camera.transform.position).sqrMagnitude <= MaxCachedViewerShiftSquared;
            }
        }

        internal static void Register(HoPlanarReflectionProbe probe)
        {
            if (probes.Contains(probe))
                return;
            if (probes.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering += RenderCamera;
                RenderPipelineManager.endCameraRendering += EndCamera;
            }
            probes.Add(probe);
        }

        internal static bool TryGetSnapshot(Camera camera, out HoPlanarReflectionProbeSnapshot snapshot)
        {
            if (camera && viewers.TryGetValue(camera, out Viewer viewer))
            {
                snapshot = viewer.snapshot;
                return true;
            }
            snapshot = default;
            return false;
        }

        internal static bool TryGetTexture(Camera camera, HoPlanarReflectionProbe probe, out RenderTexture texture)
        {
            if (camera && probe && viewers.TryGetValue(camera, out Viewer viewer))
            {
                foreach (CaptureSlot slot in viewer.captures)
                {
                    if (slot.probe == probe && slot.HasValidData(camera))
                    {
                        texture = slot.capture.Texture;
                        return true;
                    }
                }
            }
            texture = null;
            return false;
        }

        internal static void Unregister(HoPlanarReflectionProbe probe)
        {
            if (!probes.Remove(probe))
                return;
            for (int i = transparentBindings.Count - 1; i >= 0; i--)
            {
                if (transparentBindings[i].probe != probe)
                    continue;
                transparentBindings[i].receiver.RestoreTransparent();
                transparentBindings.RemoveAt(i);
            }
            foreach (Viewer viewer in viewers.Values)
                foreach (CaptureSlot slot in viewer.captures)
                    if (slot.probe == probe)
                        slot.Reset();
            if (probes.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering -= RenderCamera;
                RenderPipelineManager.endCameraRendering -= EndCamera;
                RestoreTransparentBindings();
                viewers.Clear();
                CoreUtils.Destroy(receiverMaterial);
                receiverMaterial = null;
            }
        }

        private static void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == boundCamera)
                RestoreTransparentBindings();
        }

        private static void RestoreTransparentBindings()
        {
            foreach (var binding in transparentBindings)
                binding.receiver.RestoreTransparent();
            transparentBindings.Clear();
            boundCamera = null;
        }

        private static void RenderCamera(ScriptableRenderContext context, Camera camera)
        {
            if (rendering || HoPlanarReflectionCapture.IsRendering)
                return;
            RestoreTransparentBindings();
            if (!camera || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
                return;

            bool sceneView = camera.cameraType == CameraType.SceneView;
            if (!sceneView && camera.cameraType != CameraType.Game)
                return;
            if (camera.TryGetComponent(out UniversalAdditionalCameraData cameraData) &&
                cameraData.renderType == CameraRenderType.Overlay)
                return;

            int frame = Application.isPlaying ? Time.frameCount : Time.renderedFrameCount;
            PruneViewers(frame);
            if (!viewers.TryGetValue(camera, out Viewer viewer))
            {
                viewer = new Viewer();
                viewers.Add(camera, viewer);
            }
            if (viewer.frame != frame)
            {
                viewer.frame = frame;
                viewer.captureCount = 0;
            }

            rendering = true;
            try
            {
                RenderVisible(context, camera, viewer, sceneView, frame);
            }
            catch
            {
                RestoreTransparentBindings();
                throw;
            }
            finally
            {
                candidates.Clear();
                submitted.Clear();
                rendering = false;
            }
        }

        private static void RenderVisible(ScriptableRenderContext context, Camera camera, Viewer viewer, bool sceneView, int frame)
        {
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            foreach (HoPlanarReflectionProbe probe in probes)
            {
                if (!probe || !probe.isActiveAndEnabled || (sceneView && !probe.ReflectSceneView))
                    continue;
                float coverage = Coverage(probe, camera);
                if (coverage > 0f)
                    candidates.Add(new Candidate(probe, coverage * (viewer.HadProbe(probe) ? 1.05f : 1f)));
            }
            candidates.Sort(CompareCandidates);
            int selected = Mathf.Min(MaxProbesPerCamera, candidates.Count);
            viewer.snapshot = new HoPlanarReflectionProbeSnapshot(candidates.Count, selected, viewer.captureCount, 0, 0, 0);
            foreach (CaptureSlot slot in viewer.captures)
            {
                bool keep = false;
                for (int i = 0; i < selected; ++i)
                    keep |= slot.probe == candidates[i].probe;
                if (!keep && slot.probe)
                    slot.Reset();
            }

            if (selected == 0)
                return;
            int cacheHits = 0;
            for (int i = 0; i < selected; ++i)
            {
                HoPlanarReflectionProbe probe = candidates[i].probe;
                CaptureSlot slot = viewer.FindSlot(probe);
                slot.probe = probe;
                bool valid = slot.HasValidData(camera);
                if ((!valid || frame - slot.frame >= probe.FrameInterval) && viewer.captureCount < MaxProbesPerCamera)
                {
                    viewer.captureCount++;
                    RefreshCapture(context, camera, probe, slot, frame);
                }
                else if (valid)
                {
                    cacheHits++;
                }
            }

            // Captures must finish before any material is bound to a source. The nested URP
            // capture camera skips begin/end callbacks and could otherwise sample a peer probe.
            boundCamera = camera;
            int receiverDraws = 0;
            for (int i = 0; i < selected; ++i)
            {
                HoPlanarReflectionProbe probe = candidates[i].probe;
                CaptureSlot slot = viewer.FindSlot(probe);
                if (!slot.HasValidData(camera))
                    continue;

                Bounds influence = probe.InfluenceBounds;
                foreach (HoPlanarReflectionReceiver receiver in probe.Receivers)
                {
                    if (!Visible(receiver, probe, camera, influence, out bool transparent) ||
                        !submitted.Add((receiver.Renderer, receiver.SubmeshIndex)))
                        continue;

                    if (transparent)
                    {
                        if (receiver.BindTransparent(slot.capture.Texture, slot.matrix, probe.transform, probe.InfluenceExtents))
                            transparentBindings.Add((probe, receiver));
                    }
                    else if (TryGetReceiverMaterial() &&
                        receiver.Draw(camera, receiverMaterial, slot.capture.Texture, slot.matrix, probe.transform, probe.InfluenceExtents))
                    {
                        receiverDraws++;
                    }
                }
            }
            viewer.snapshot = new HoPlanarReflectionProbeSnapshot(candidates.Count, selected, viewer.captureCount,
                cacheHits, receiverDraws, transparentBindings.Count);
        }

        private static bool TryGetReceiverMaterial()
        {
            if (receiverMaterial)
                return true;
            Shader shader = Resources.Load<Shader>(HoPlanarReflectionReceiver.ShaderResourceName);
            if (!shader || !shader.isSupported)
                return false;
            receiverMaterial = CoreUtils.CreateEngineMaterial(shader);
            return true;
        }

        private static void RefreshCapture(ScriptableRenderContext context, Camera camera,
            HoPlanarReflectionProbe probe, CaptureSlot slot, int frame)
        {
            slot.frame = -1;
            try
            {
                if (probe.HideReceiversInCapture)
                {
                    foreach (HoPlanarReflectionReceiver receiver in probe.Receivers)
                        if (receiver != null && receiver.Renderer && receiver.IncludeInCapture)
                            visibleDuringCapture.Add(receiver.Renderer);
                    foreach (HoPlanarReflectionReceiver receiver in probe.Receivers)
                    {
                        MeshRenderer renderer = receiver?.Renderer;
                        if (renderer && !renderer.forceRenderingOff && !visibleDuringCapture.Contains(renderer))
                        {
                            hidden.Add((renderer, renderer.forceRenderingOff));
                            renderer.forceRenderingOff = true;
                        }
                    }
                }
                slot.settings = probe.CaptureSettings;
                slot.planePosition = probe.transform.position;
                slot.planeNormal = probe.transform.up;
                slot.capture.EnsureResources(camera, slot.settings, $"Ho PLR ({probe.name}, {camera.name})");
                if (!slot.capture.Render(context, camera, slot.planePosition, slot.planeNormal))
                    return;
                slot.matrix = slot.capture.ViewProjection;
                slot.projection = camera.nonJitteredProjectionMatrix;
                slot.viewerPosition = camera.transform.position;
                slot.viewerForward = camera.transform.forward;
                slot.frame = frame;
            }
            catch (Exception error)
            {
                Debug.LogException(error, probe);
            }
            finally
            {
                foreach (var entry in hidden)
                    if (entry.renderer)
                        entry.renderer.forceRenderingOff = entry.previous;
                hidden.Clear();
                visibleDuringCapture.Clear();
            }
        }

        private static float Coverage(HoPlanarReflectionProbe probe, Camera camera)
        {
            Bounds influence = probe.InfluenceBounds;
            float coverage = 0f;
            foreach (HoPlanarReflectionReceiver receiver in probe.Receivers)
            {
                if (!Visible(receiver, probe, camera, influence, out _))
                    continue;
                Bounds bounds = receiver.Renderer.bounds;
                float distance = Mathf.Max(camera.nearClipPlane,
                    Vector3.Dot(bounds.center - camera.transform.position, camera.transform.forward) - bounds.extents.magnitude);
                float halfHeight = camera.orthographic ? camera.orthographicSize
                    : distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float screenRadius = bounds.extents.magnitude / Mathf.Max(0.001f, halfHeight);
                coverage += Mathf.Clamp01(screenRadius * screenRadius);
            }
            return coverage;
        }

        private static bool Visible(HoPlanarReflectionReceiver receiver, HoPlanarReflectionProbe probe, Camera camera,
            Bounds influence, out bool transparent)
        {
            transparent = false;
            if (receiver == null || !receiver.HasBinding(out transparent))
                return false;
            MeshRenderer renderer = receiver.Renderer;
            if (!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy ||
                (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                return false;
            Bounds bounds = renderer.bounds;
            if (!bounds.Intersects(influence) || !GeometryUtility.TestPlanesAABB(frustum, bounds))
                return false;
            float distance = probe.MaxViewDistance;
            return distance <= 0f || bounds.SqrDistance(camera.transform.position) <= distance * distance;
        }

        private static int CompareCandidates(Candidate a, Candidate b)
        {
            int priority = b.probe.Priority.CompareTo(a.probe.Priority);
            if (priority != 0) return priority;
            int coverage = b.coverage.CompareTo(a.coverage);
            return coverage != 0 ? coverage : a.probe.GetInstanceID().CompareTo(b.probe.GetInstanceID());
        }

        private static void PruneViewers(int frame)
        {
            foreach (var pair in viewers)
                if (!pair.Key || frame - pair.Value.frame > CameraCacheLifetime)
                    expiredViewers.Add(pair.Key);
            foreach (Camera camera in expiredViewers)
            {
                viewers[camera].Reset();
                viewers.Remove(camera);
            }
            expiredViewers.Clear();
        }
    }
}
