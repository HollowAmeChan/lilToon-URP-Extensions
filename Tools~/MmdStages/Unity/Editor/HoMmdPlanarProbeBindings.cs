using System.Collections.Generic;
using System.Linq;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class HoMmdPlanarProbeBindings
{
    internal static IEnumerable<HoPlanarReflectionProbe> Probes(Scene scene) =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HoPlanarReflectionProbe>(true));

    internal static IEnumerable<(MeshRenderer Renderer, int MaterialSlot, int Submesh)> Receivers(HoPlanarReflectionProbe probe)
    {
        using var serialized = new SerializedObject(probe);
        var receivers = serialized.FindProperty("receivers");
        for (int i = 0; i < receivers.arraySize; i++)
        {
            var entry = receivers.GetArrayElementAtIndex(i);
            var renderer = entry.FindPropertyRelative("targetRenderer").objectReferenceValue as MeshRenderer;
            if (renderer != null && renderer.gameObject.scene == probe.gameObject.scene)
                yield return (renderer, entry.FindPropertyRelative("sourceMaterialIndex").intValue,
                    entry.FindPropertyRelative("submeshIndex").intValue);
        }
    }
}
