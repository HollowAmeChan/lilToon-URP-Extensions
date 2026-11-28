using System;
using System.Reflection;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class HoPlanarMigrationChecks
{
    private static readonly Type Migration = Type.GetType(
        "lilToon.URP.Extensions.Editor.PlanarReflection.HoPlanarReflectionMigration, jp.lilxyzw.liltoon.urp.extensions.Editor", true);

    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    public static void Run()
    {
        checks = 0;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Shader environment = Shader.Find("Ho/Environment/URP/Lit");
        Require(environment != null, "Environment shader imported.");
        Shader legacyEnvironment = Shader.Find("Hidden/Ho/Environment/URP/Legacy Planar Reflection");
        var material = new Material(legacyEnvironment != null ? legacyEnvironment : environment)
        {
            name = "P3 fixture Environment"
        };
        string materialPath = AssetDatabase.GenerateUniqueAssetPath("Assets/P3FixtureEnvironment.mat");
        AssetDatabase.CreateAsset(material, materialPath);
        material.SetFloat("_UseEnvironmentLighting", 1);
        material.SetFloat("_EnvironmentReflections", 1);
        material.SetFloat("_EnvironmentReflectionStrength", 1);
        material.SetFloat("_PlanarReflectionStrength", 1.67f);
        material.SetFloat("_PlanarReflectionMinSmoothness", 0.32f);
        var legacy = MakeSurface("Legacy A", material, new Vector3(3, 7, -4), out MeshRenderer renderer);
        var anchor = new GameObject("Asymmetric old plane").transform;
        anchor.SetPositionAndRotation(new Vector3(4, 7.2f, -5), Quaternion.Euler(11, 33, 21));
        SetLegacySettings(legacy, renderer, anchor);
        Undo.ClearAll();

        material.SetFloat("_UsePlanarReflection", 1);
        string beforeLegacy = EditorJsonUtility.ToJson(legacy);
        string beforeMaterial = EditorJsonUtility.ToJson(material);
        int undoBefore = Undo.GetCurrentGroup();
        object blocked = Analyze(legacy, null, false);
        Require(!Flag(blocked, "CanApply"), "An authored legacy-on material blocks conversion.");
        Require(Apply(legacy, null, false).success == false, "Apply rechecks the legacy gate.");
        Require(EditorJsonUtility.ToJson(legacy) == beforeLegacy &&
            EditorJsonUtility.ToJson(material) == beforeMaterial, "Blocked preflight and apply leave source data alone.");
        Require(Undo.GetCurrentGroup() == undoBefore && ProbeCount(scene) == 0 && legacy.enabled,
            "Blocked preflight does not create an Undo group, probe, or disable the source.");

        material.SetFloat("_UsePlanarReflection", 0);
        beforeMaterial = EditorJsonUtility.ToJson(material);
        beforeLegacy = EditorJsonUtility.ToJson(legacy);
        object eligible = Analyze(legacy, null, false);
        Require(Flag(eligible, "CanApply"), "Explicitly disabled legacy material is eligible.");
        Require(EditorJsonUtility.ToJson(legacy) == beforeLegacy &&
            EditorJsonUtility.ToJson(material) == beforeMaterial && ProbeCount(scene) == 0,
            "Passing preflight is read-only.");
        Require(Undo.GetCurrentGroup() == undoBefore, "Passing preflight does not open an Undo group.");

        var first = Apply(legacy, null, false);
        Require(first.success && first.probe != null && !legacy.enabled && ProbeCount(scene) == 1,
            "Apply creates one probe and archives the old component.");
        Require(first.probe.gameObject.scene == scene && Near(first.probe.transform.position, anchor.position) &&
            Quaternion.Angle(first.probe.transform.rotation, anchor.rotation) < 0.02f, "New probe uses the exact old world pose.");
        VerifyConfiguration(first.probe, renderer, material);
        Require(EditorJsonUtility.ToJson(material) == beforeMaterial && renderer.sharedMaterials[0] == material,
            "Apply preserves the selected material asset and its slot.");
        int undoAfterApply = Undo.GetCurrentGroup();
        var repeat = Apply(legacy, null, false);
        Require(repeat.success && repeat.probe == first.probe && ProbeCount(scene) == 1,
            "Repeated apply returns the original binding.");
        Require(Undo.GetCurrentGroup() == undoAfterApply, "Repeated apply creates no Undo group.");
        Undo.PerformUndo();
        Require(legacy.enabled && ProbeCount(scene) == 0 && EditorJsonUtility.ToJson(legacy) == beforeLegacy,
            "Undo removes the new probe and restores the exact old component.");
        Undo.PerformRedo();
        Require(!legacy.enabled && ProbeCount(scene) == 1 && Flag(Analyze(legacy, null, false), "AlreadyMigrated"),
            "Redo restores the new probe without reactivating the old component.");

        var legacyB = MakeSurface("Legacy B", material, new Vector3(-7, 1, 6), out MeshRenderer rendererB);
        using (var legacyObject = new SerializedObject(legacyB))
        {
            legacyObject.FindProperty("useTargetRendererBoundsCenter").boolValue = false;
            legacyObject.ApplyModifiedPropertiesWithoutUndo();
        }
        var shared = new GameObject("Author-selected probe").AddComponent<HoPlanarReflectionProbe>();
        shared.transform.SetPositionAndRotation(new Vector3(-4, 2, 8), Quaternion.Euler(0, 7, 0));
        using (var candidate = new SerializedObject(shared))
        {
            candidate.FindProperty("influenceExtents").vector3Value = new Vector3(0.13f, 0.2f, 0.31f);
            candidate.FindProperty("captureSettings").FindPropertyRelative("resolution").intValue = 640;
            candidate.FindProperty("frameInterval").intValue = 7;
            candidate.ApplyModifiedPropertiesWithoutUndo();
        }
        string sharedBefore = EditorJsonUtility.ToJson(shared);
        Vector3 sharedPosition = shared.transform.position;
        Quaternion sharedRotation = shared.transform.rotation;
        Require(!Flag(Analyze(legacyB, shared, false), "CanApply"), "Existing probe extent growth requires opt-in.");
        Require(!Apply(legacyB, shared, false).success && EditorJsonUtility.ToJson(shared) == sharedBefore &&
            legacyB.enabled, "Rejected growth changes neither existing probe nor legacy Surface.");
        object optIn = Analyze(legacyB, shared, true);
        Require(Flag(optIn, "CanApply") && Flag(optIn, "Grow") && EditorJsonUtility.ToJson(shared) == sharedBefore,
            "Growth preview is read-only.");
        Vector3 needed = Field<Vector3>(optIn, "RequiredExtents");
        int beforeShared = ProbeCount(scene);
        var append = Apply(legacyB, shared, true);
        Require(append.success && append.probe == shared && ProbeCount(scene) == beforeShared && !legacyB.enabled,
            "Explicit grouping only appends to the selected probe.");
        using (var configured = new SerializedObject(shared))
        {
            Require(configured.FindProperty("receivers").arraySize == 1 &&
                configured.FindProperty("receivers").GetArrayElementAtIndex(0).FindPropertyRelative("targetRenderer")
                    .objectReferenceValue == rendererB, "Explicit group contains the intended receiver.");
            Require(configured.FindProperty("receivers").GetArrayElementAtIndex(0)
                .FindPropertyRelative("includeInCapture").boolValue,
                "Appending a receiver preserves its base geometry in the established capture.");
            Require(configured.FindProperty("influenceExtents").vector3Value == needed &&
                configured.FindProperty("captureSettings").FindPropertyRelative("resolution").intValue == 640 &&
                configured.FindProperty("frameInterval").intValue == 7 &&
                shared.transform.position == sharedPosition && shared.transform.rotation == sharedRotation,
                "Growth changes extent without replacing existing pose or capture settings.");
        }
        Undo.PerformUndo();
        Require(legacyB.enabled && ProbeCount(scene) == beforeShared && EditorJsonUtility.ToJson(shared) == sharedBefore,
            "Undo removes the appended binding and restores the exact prior extent and legacy state.");

        var transparent = new Material(material) { renderQueue = 3000 };
        transparent.SetFloat("_Surface", 1);
        var legacyC = MakeSurface("Transparent surface", transparent, new Vector3(-2, 0, 1), out _);
        object transparentPlan = Analyze(legacyC, null, false);
        Require(!Flag(transparentPlan, "CanApply") && Field<string>(transparentPlan, "Message").Contains("透明"),
            "Transparent receivers are reported and preserved.");
        var legacyD = MakeSurface("Multi-slot surface", material, new Vector3(2, 0, 1), out MeshRenderer ambiguous);
        ambiguous.sharedMaterials = new[] { material, material };
        object ambiguousPlan = Analyze(legacyD, null, false);
        Require(!Flag(ambiguousPlan, "CanApply") && Field<string>(ambiguousPlan, "Message").Contains("多个"),
            "Ambiguous source slots are rejected.");
        var legacyE = MakeSurface("Static batching surface", material, new Vector3(3, 0, 1), out MeshRenderer batched);
        GameObjectUtility.SetStaticEditorFlags(batched.gameObject, StaticEditorFlags.BatchingStatic);
        object batchedPlan = Analyze(legacyE, null, false);
        Require(!Flag(batchedPlan, "CanApply") && Field<string>(batchedPlan, "Message").Contains("Batching Static"),
            "Migration reports static batching before a Player combines the mesh.");

        if (environment.FindPropertyIndex("_UsePlanarReflection") < 0)
            VerifyOrdinaryEnvironment(environment);

        Debug.Log($"HO_PLR_MIGRATION_PASSED {checks} checks");
    }

    private static void VerifyOrdinaryEnvironment(Shader environment)
    {
        var material = new Material(environment);
        material.SetFloat("_EnvironmentReflectionStrength", 0.42f);
        var source = MakeSurface("Ordinary Environment without legacy properties", material, Vector3.zero, out MeshRenderer renderer);
        try
        {
            Require(Flag(Analyze(source, null, false), "CanApply"), "Ordinary Environment can be bound after removing legacy properties.");
            var converted = Apply(source, null, false);
            Require(converted.success && converted.probe != null && !source.enabled, "Ordinary Environment becomes a probe binding.");
            using var probe = new SerializedObject(converted.probe);
            var receiver = probe.FindProperty("receivers").GetArrayElementAtIndex(0);
            var reflection = receiver.FindPropertyRelative("reflection");
            Require(receiver.FindPropertyRelative("synchronizedMaterial").objectReferenceValue == material &&
                Mathf.Approximately(receiver.FindPropertyRelative("surface").FindPropertyRelative("environmentWeight").floatValue, 0.42f),
                "The ordinary surface snapshot uses its Environment reflection weight.");
            Require(Mathf.Approximately(reflection.FindPropertyRelative("strength").floatValue, 1f) &&
                reflection.FindPropertyRelative("tint").colorValue == Color.white &&
                renderer.sharedMaterial == material, "The probe supplies its own defaults and preserves the original material slot.");
            reflection.FindPropertyRelative("strength").floatValue = 0.32f;
            probe.ApplyModifiedPropertiesWithoutUndo();
            converted.probe.SynchronizeReceivers();
            probe.Update();
            Require(Mathf.Approximately(reflection.FindPropertyRelative("strength").floatValue, 0.32f),
                "Resynchronizing an ordinary material preserves the authored probe strength.");
        }
        finally
        {
            Object.DestroyImmediate(material);
        }
    }

    private static HoPlanarReflectionSurface MakeSurface(string name, Material material, Vector3 position,
        out MeshRenderer renderer)
    {
        GameObject target = GameObject.CreatePrimitive(PrimitiveType.Plane);
        target.name = name;
        target.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 19, 0));
        target.transform.localScale = new Vector3(0.31f, 1f, 0.22f);
        renderer = target.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return target.AddComponent<HoPlanarReflectionSurface>();
    }

    private static void SetLegacySettings(HoPlanarReflectionSurface surface, Renderer renderer, Transform anchor)
    {
        using var old = new SerializedObject(surface);
        old.FindProperty("targetRenderer").objectReferenceValue = renderer;
        old.FindProperty("planeTransform").objectReferenceValue = anchor;
        old.FindProperty("reflectionMask").intValue = 0x210;
        old.FindProperty("resolution").intValue = 384;
        old.FindProperty("clipPlaneOffset").floatValue = 0.033f;
        old.FindProperty("useObliqueClipPlane").boolValue = false;
        old.FindProperty("minClipPlaneDistance").floatValue = 0.041f;
        old.FindProperty("reflectionNearClipPlane").floatValue = 0.06f;
        old.FindProperty("copyCameraClearFlags").boolValue = false;
        old.FindProperty("fallbackClearFlags").intValue = (int)CameraClearFlags.Nothing;
        old.FindProperty("fallbackBackgroundColor").colorValue = new Color(0.21f, 0.34f, 0.58f, 0.76f);
        old.FindProperty("reflectSceneView").boolValue = false;
        old.FindProperty("frameInterval").intValue = 5;
        old.FindProperty("hideSurfaceInReflection").boolValue = false;
        old.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void VerifyConfiguration(HoPlanarReflectionProbe probe, Renderer renderer, Material material)
    {
        using var configured = new SerializedObject(probe);
        SerializedProperty capture = configured.FindProperty("captureSettings");
        Require(capture.FindPropertyRelative("layerMask").intValue == 0x210 &&
            capture.FindPropertyRelative("resolution").intValue == 384 &&
            Mathf.Approximately(capture.FindPropertyRelative("clipPlaneOffset").floatValue, 0.033f) &&
            !capture.FindPropertyRelative("useObliqueClipPlane").boolValue &&
            Mathf.Approximately(capture.FindPropertyRelative("minClipPlaneDistance").floatValue, 0.041f) &&
            Mathf.Approximately(capture.FindPropertyRelative("reflectionNearClipPlane").floatValue, 0.06f),
            "New probe preserves the old layer mask, resolution, and clipping settings.");
        Require(!capture.FindPropertyRelative("copyCameraClearFlags").boolValue &&
            capture.FindPropertyRelative("fallbackClearFlags").intValue == (int)CameraClearFlags.Nothing &&
            capture.FindPropertyRelative("fallbackBackgroundColor").colorValue == new Color(0.21f, 0.34f, 0.58f, 0.76f) &&
            !configured.FindProperty("reflectSceneView").boolValue &&
            configured.FindProperty("frameInterval").intValue == 5 &&
            !configured.FindProperty("hideReceiversInCapture").boolValue &&
            configured.FindProperty("maxViewDistance").floatValue == 0,
            "New probe preserves fallback clearing, cadence, and visibility.");
        SerializedProperty receivers = configured.FindProperty("receivers");
        SerializedProperty receiver = receivers.GetArrayElementAtIndex(0);
        Require(receivers.arraySize == 1 && receiver.FindPropertyRelative("targetRenderer").objectReferenceValue == renderer &&
            receiver.FindPropertyRelative("sourceMaterialIndex").intValue == 0 &&
            receiver.FindPropertyRelative("submeshIndex").intValue == 0 &&
            !receiver.FindPropertyRelative("includeInCapture").boolValue &&
            receiver.FindPropertyRelative("projectOnProbePlane").boolValue &&
            receiver.FindPropertyRelative("synchronizedMaterial").objectReferenceValue == material &&
            Mathf.Approximately(receiver.FindPropertyRelative("reflection").FindPropertyRelative("strength").floatValue, 1.67f),
            "Correct source slot and submesh are synchronized.");
        Vector3 extents = configured.FindProperty("influenceExtents").vector3Value;
        Bounds bounds = renderer.bounds;
        for (int x = 0; x < 2; x++)
        for (int y = 0; y < 2; y++)
        for (int z = 0; z < 2; z++)
        {
            Vector3 corner = new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                y == 0 ? bounds.min.y : bounds.max.y, z == 0 ? bounds.min.z : bounds.max.z);
            Vector3 local = Quaternion.Inverse(probe.transform.rotation) * (corner - probe.transform.position);
            Require(Mathf.Abs(local.x) <= extents.x && Mathf.Abs(local.y) <= extents.y * 0.8f &&
                Mathf.Abs(local.z) <= extents.z, "Influence fully covers a receiver world-bounds corner.");
        }
    }

    private static object Analyze(HoPlanarReflectionSurface source, HoPlanarReflectionProbe destination, bool grow)
        => Migration.GetMethod("Analyze", Static).Invoke(null, new object[] { source, destination, grow });

    private static (bool success, HoPlanarReflectionProbe probe) Apply(HoPlanarReflectionSurface source,
        HoPlanarReflectionProbe destination, bool grow)
    {
        var arguments = new object[] { source, destination, grow, null, null };
        bool success = (bool)Migration.GetMethod("Apply", Static).Invoke(null, arguments);
        return (success, (HoPlanarReflectionProbe)arguments[3]);
    }

    private static T Field<T>(object result, string name) => (T)result.GetType().GetField(name, Instance).GetValue(result);
    private static bool Flag(object result, string name) => Field<bool>(result, name);
    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.00000001f;

    private static int ProbeCount(Scene scene)
    {
        int count = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
            count += root.GetComponentsInChildren<HoPlanarReflectionProbe>(true).Length;
        return count;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        checks++;
    }
}
