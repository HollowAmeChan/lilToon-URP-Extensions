using System;
using UnityEngine;

namespace lilToon.URP.Extensions.CharacterSpecialization
{
    /// <summary>
    /// 角色合成的最近一帧输入状态，包含 Region Mask、Geometry Buffer 和相机颜色。
    /// </summary>
    public readonly struct HoCharacterSpecializationRuntimeDiagnosticSnapshot
    {
        public readonly bool IsValid;
        public readonly int FrameCount;
        public readonly string CameraName;
        public readonly string Stage;
        public readonly bool BackBufferActive;
        public readonly bool CameraColorAvailable;
        /// <summary>OB 身份池（经 AC 引用）（Id0 / Id1 / 覆盖率）在。</summary>
        public readonly bool ObjectBufferIdentityAvailable;
        /// <summary>语义位平面这帧能产出（OB 身份 + 打包材质都在）。</summary>
        public readonly bool ObjectSemanticAvailable;
        public readonly bool GeometryNormalDepthAvailable;
        public readonly bool GeometryDepthAvailable;
        public readonly bool GeometryDepthRequired;
        public readonly bool ObjectBufferAvailable;
        public readonly bool GeometryBufferAvailable;
        public readonly bool Ready;
        public readonly string Reason;

        internal HoCharacterSpecializationRuntimeDiagnosticSnapshot(
            bool isValid,
            int frameCount,
            string cameraName,
            string stage,
            bool backBufferActive,
            bool cameraColorAvailable,
            bool objectBufferIdentityAvailable,
            bool objectSemanticAvailable,
            bool geometryNormalDepthAvailable,
            bool geometryDepthAvailable,
            bool geometryDepthRequired,
            bool ready,
            string reason)
        {
            IsValid = isValid;
            FrameCount = frameCount;
            CameraName = cameraName ?? string.Empty;
            Stage = stage ?? string.Empty;
            BackBufferActive = backBufferActive;
            CameraColorAvailable = cameraColorAvailable;
            ObjectBufferIdentityAvailable = objectBufferIdentityAvailable;
            ObjectSemanticAvailable = objectSemanticAvailable;
            GeometryNormalDepthAvailable = geometryNormalDepthAvailable;
            GeometryDepthAvailable = geometryDepthAvailable;
            GeometryDepthRequired = geometryDepthRequired;
            ObjectBufferAvailable = objectBufferIdentityAvailable && objectSemanticAvailable;
            GeometryBufferAvailable = geometryNormalDepthAvailable && (!geometryDepthRequired || geometryDepthAvailable);
            Ready = ready;
            Reason = reason ?? string.Empty;
        }
    }

    public static class HoCharacterSpecializationRuntimeDiagnostics
    {
        private static readonly HoCharacterSpecializationRuntimeDiagnosticSnapshot EmptySnapshot =
            new HoCharacterSpecializationRuntimeDiagnosticSnapshot(
                false, 0, string.Empty, string.Empty, false, false, false, false, false, false, false, false, string.Empty);

        private static HoCharacterSpecializationRuntimeDiagnosticSnapshot currentSnapshot = EmptySnapshot;
        private static readonly WeakReference<HoCharacterSpecializationRendererFeature> CurrentRenderer = new(null);

        public static HoCharacterSpecializationRuntimeDiagnosticSnapshot CurrentSnapshot => currentSnapshot;

        internal static HoCharacterSpecializationRendererFeature CurrentFeature =>
            CurrentRenderer.TryGetTarget(out var feature) && feature != null ? feature : null;

        internal static void RecordFeature(HoCharacterSpecializationRendererFeature feature) => CurrentRenderer.SetTarget(feature);

        internal static void ForgetFeature(HoCharacterSpecializationRendererFeature feature)
        {
            if (CurrentFeature != feature) return;
            CurrentRenderer.SetTarget(null);
            currentSnapshot = EmptySnapshot;
        }

        internal static void PublishSkipped(Camera camera, string stage, string reason)
        {
            currentSnapshot = new HoCharacterSpecializationRuntimeDiagnosticSnapshot(
                true,
                Time.frameCount,
                camera != null ? camera.name : "<no camera>",
                stage,
                false, false, false, false, false, false, false,
                false,
                reason);
        }

        internal static void PublishRenderGraphInputs(
            Camera camera,
            string stage,
            bool backBufferActive,
            bool cameraColorAvailable,
            bool objectBufferIdentityAvailable,
            bool objectSemanticAvailable,
            bool geometryNormalDepthAvailable,
            bool geometryDepthAvailable,
            bool geometryDepthRequired)
        {
            bool ready = !backBufferActive
                && cameraColorAvailable
                && objectBufferIdentityAvailable
                && objectSemanticAvailable
                && geometryNormalDepthAvailable
                && (!geometryDepthRequired || geometryDepthAvailable);

            currentSnapshot = new HoCharacterSpecializationRuntimeDiagnosticSnapshot(
                true,
                Time.frameCount,
                camera != null ? camera.name : "<no camera>",
                stage,
                backBufferActive,
                cameraColorAvailable,
                objectBufferIdentityAvailable,
                objectSemanticAvailable,
                geometryNormalDepthAvailable,
                geometryDepthAvailable,
                geometryDepthRequired,
                ready,
                ready ? "角色合成输入有效。" : BuildMissingInputReason(
                    backBufferActive,
                    cameraColorAvailable,
                    objectBufferIdentityAvailable,
                    objectSemanticAvailable,
                    geometryNormalDepthAvailable,
                    geometryDepthAvailable,
                    geometryDepthRequired));
        }

        private static string BuildMissingInputReason(
            bool backBufferActive,
            bool cameraColorAvailable,
            bool objectBufferIdentityAvailable,
            bool objectSemanticAvailable,
            bool geometryNormalDepthAvailable,
            bool geometryDepthAvailable,
            bool geometryDepthRequired)
        {
            if (backBufferActive)
            {
                return "当前颜色目标是后备缓冲。";
            }

            if (!cameraColorAvailable)
            {
                return "相机颜色不可用。";
            }

            bool objectBufferAvailable = objectBufferIdentityAvailable && objectSemanticAvailable;
            bool geometryAvailable = geometryNormalDepthAvailable && (!geometryDepthRequired || geometryDepthAvailable);
            if (!objectBufferAvailable && !geometryAvailable)
            {
                return "Region Mask 和 Geometry Buffer 不可用。";
            }

            if (!objectBufferIdentityAvailable)
            {
                return "Region Mask 身份数据不可用。";
            }

            if (!objectSemanticAvailable)
            {
                return "当前帧没有 Region Mask 语义输出。";
            }

            if (!geometryNormalDepthAvailable)
            {
                return "Geometry Buffer 法线与视深不可用。";
            }

            return "Geometry Buffer 深度不可用。";
        }
    }
}
