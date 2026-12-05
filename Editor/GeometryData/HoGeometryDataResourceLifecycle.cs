using lilToon.URP.Extensions.GeometryData;
using UnityEditor;

namespace lilToon.URP.Extensions.Editor.GeometryData
{
    [InitializeOnLoad]
    internal static class HoGeometryDataResourceLifecycle
    {
        static HoGeometryDataResourceLifecycle()
        {
            HoGeometryDataShaderState.Initialize();
            AssemblyReloadEvents.beforeAssemblyReload += HoGeometryDataShaderState.Shutdown;
            EditorApplication.quitting += HoGeometryDataShaderState.Shutdown;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
                HoGeometryDataShaderState.ReleasePublishedData();
            else
                HoGeometryDataShaderState.Initialize();
        }
    }
}
