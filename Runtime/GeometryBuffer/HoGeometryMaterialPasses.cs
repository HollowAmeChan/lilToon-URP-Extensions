using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace lilToon.URP.Extensions.GeometryBuffer
{
    /// <summary>
    /// Derives the merged Geometry Buffer pass state from HoShader material declarations.
    /// At runtime, call <see cref="Synchronize"/> after creating a material or changing its geometry
    /// coverage, surface mode, render queue, or original Geometry/Surface pass states.
    /// </summary>
    public static class HoGeometryMaterialPasses
    {
        internal const string UnifiedLightMode = "HoGeometrySurfaceUnified";
        internal const string CoverageLightMode = "HoGeometryCoverage";

        private const string GeometryLightMode = "HoGeometryBuffer";
        private const string SurfaceLightMode = "HoSurfaceBuffer";
        private static readonly int SurfaceMode = Shader.PropertyToID("_SurfaceMode");
        private static readonly int EnvironmentSurfaceMode = Shader.PropertyToID("_Surface");
        private static readonly int EffectRenderMode = Shader.PropertyToID("_RenderMode");
        private static readonly int TransparentCoverage = Shader.PropertyToID("_TransparentHoCoverage");
        private static readonly int EffectSurfaceEnabled = Shader.PropertyToID("_SurfaceEnabled");
        private static readonly int EffectDepthWrite = Shader.PropertyToID("_ZWrite");
        private static readonly HashSet<int> SynchronizedScenes = new();

        /// <summary>Updates derived pass flags and returns whether the material changed.</summary>
        public static bool Synchronize(Material material)
        {
            if (material == null || material.shader == null)
                return false;

            bool transparent;
            bool writesGeometry;
            switch (material.shader.name)
            {
                case "Ho/Skin/URP/Stylized":
                    transparent = false;
                    writesGeometry = true;
                    break;
                case "Ho/Skin/URP/Eye":
                    transparent = material.GetFloat(SurfaceMode) >= 1.5f;
                    writesGeometry = !transparent;
                    break;
                case "Ho/Cloth/URP/Cloth":
                case "Ho/Hair/URP/Hair":
                    transparent = material.GetFloat(SurfaceMode) >= 1.5f;
                    writesGeometry = !transparent || material.GetFloat(TransparentCoverage) > 0.5f;
                    break;
                case "Ho/Environment/URP/Lit":
                case "Ho/Environment/URP/Planar Probe Transparent":
                    transparent = material.GetFloat(EnvironmentSurfaceMode) > 0.5f;
                    writesGeometry = !transparent || material.GetFloat(TransparentCoverage) > 0.5f;
                    break;
                case "Ho/Effect/URP/Layered Toon":
                    transparent = material.GetFloat(EffectRenderMode) >= 1.5f;
                    writesGeometry = material.GetFloat(EffectSurfaceEnabled) >= 0.5f &&
                        material.GetFloat(EffectDepthWrite) >= 0.5f;
                    break;
                default:
                    return false;
            }

            if (material.FindPass(UnifiedLightMode) < 0 || material.FindPass(CoverageLightMode) < 0)
                return false;

            writesGeometry &= material.GetShaderPassEnabled(GeometryLightMode);
            int queue = material.renderQueue;
            bool unified = writesGeometry && !transparent && queue >= 0 && queue <= (int)RenderQueue.GeometryLast &&
                material.GetShaderPassEnabled(SurfaceLightMode);
            bool coverageOnly = writesGeometry && !unified;

#if UNITY_EDITOR
            bool wasDirty = UnityEditor.EditorUtility.IsDirty(material);
#endif
            bool changed = SetPass(material, UnifiedLightMode, unified);
            changed = SetPass(material, CoverageLightMode, coverageOnly) || changed;
#if UNITY_EDITOR
            // These flags are derived. A passive refresh must not dirty a clean asset.
            if (changed && !wasDirty && UnityEditor.EditorUtility.IsDirty(material))
                UnityEditor.EditorUtility.ClearDirty(material);
#endif
            return changed;
        }

        private static bool SetPass(Material material, string lightMode, bool enabled)
        {
            if (material.GetShaderPassEnabled(lightMode) == enabled)
                return false;
            material.SetShaderPassEnabled(lightMode, enabled);
            return true;
        }

        /// <summary>Synchronizes loaded materials after registration or a batch of material changes.</summary>
        public static void SynchronizeLoadedMaterials()
        {
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                Synchronize(material);
        }

        /// <summary>
        /// Synchronizes renderer materials once per loaded scene before its first camera cull.
        /// Reading shared materials through renderers also finds materials that load on demand.
        /// </summary>
        public static void EnsureSceneSynchronized(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || SynchronizedScenes.Contains(scene.handle))
                return;

            var renderers = new List<Renderer>();
            var sharedMaterials = new List<Material>();
            var visited = new HashSet<Material>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                root.GetComponentsInChildren(true, renderers);
                foreach (var renderer in renderers)
                {
                    renderer.GetSharedMaterials(sharedMaterials);
                    foreach (var material in sharedMaterials)
                    {
                        if (material != null && visited.Add(material))
                            Synchronize(material);
                    }
                }
            }
            SynchronizedScenes.Add(scene.handle);
        }

        /// <summary>Allows a reopened scene to derive fresh pass flags from its saved declarations.</summary>
        public static void ForgetScene(Scene scene) => SynchronizedScenes.Remove(scene.handle);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SynchronizedScenes.Clear();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= ForgetScene;
            SceneManager.sceneUnloaded += ForgetScene;
            SynchronizeLoadedMaterials();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureSceneSynchronized(scene);
    }
}
