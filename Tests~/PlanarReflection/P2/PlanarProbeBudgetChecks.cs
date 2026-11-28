using System;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PlanarProbeBudgetChecks
{
    public static void Run()
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Use an isolated batch project.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
        var pipeline = UniversalRenderPipelineAsset.Create(rendererData);
        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.renderPipeline = pipeline;

        var baseMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        var target = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGBHalf);
        target.Create();
        var viewerA = CreateCamera("First viewer");
        var viewerB = CreateCamera("Second viewer");
        var probes = new HoPlanarReflectionProbe[4];
        var surfaces = new MeshRenderer[4];
        for (int i = 0; i < probes.Length; i++)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Receiver " + i;
            floor.transform.SetPositionAndRotation(new Vector3(2f * i - 3f, 0f, 0f), Quaternion.identity);
            floor.transform.localScale = Vector3.one * 0.16f;
            surfaces[i] = floor.GetComponent<MeshRenderer>();
            surfaces[i].sharedMaterial = baseMaterial;
            probes[i] = CreateProbe(floor.transform.position, surfaces[i], probes.Length - i);
        }

        var first = Render(viewerA);
        Debug.Log($"HO_PLR_BUDGET_FIRST candidates={first.Candidates} selected={first.Selected} captures={first.CapturesThisFrame} draws={first.ReceiverDraws}");
        Require(first.Candidates == 4 && first.Selected == 3 && first.CapturesThisFrame == 3
            && first.ReceiverDraws == 3, "Four authored coplanar probes must produce exactly three separate selected sources.");
        Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(viewerA, probes[0], out var aTexture)
            && aTexture.IsCreated(), "The selected first source must carry a created capture.");
        Require(!HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(viewerA, probes[3], out _),
            "The fourth probe must have no product.");

        var repeated = Render(viewerA);
        Require(repeated.CacheHits == 3 && repeated.ReceiverDraws == 3, "An unchanged viewer must reuse all cached captures.");
        var second = Render(viewerB);
        Require(second.Selected == 3 && second.CapturesThisFrame == 3 && second.CacheHits == 0
            && HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(viewerB, probes[0], out var bTexture)
            && bTexture != aTexture, "Other cameras must have their own capture products.");

        probes[0].gameObject.SetActive(false);
        Require(!HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(viewerA, probes[0], out _),
            "Disabling a probe must remove its registered products.");
        viewerB.cullingMask = 0;
        var invisible = Render(viewerB);
        Require(invisible.Candidates == 0 && invisible.Selected == 0 && invisible.ReceiverDraws == 0
            && !HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(viewerB, probes[1], out _),
            "Probes with no visible receivers must not leave a bound product or draw.");

        Require(rendererData.rendererFeatures.Count == 0, "The fixture must run without a Renderer Feature.");
        Debug.Log($"HO_PLR_BUDGET_PASSED api={SystemInfo.graphicsDeviceType} candidates=4 selected=3 cacheHits=3");
        foreach (HoPlanarReflectionProbe probe in probes)
            probe.gameObject.SetActive(false);
        foreach (MeshRenderer surface in surfaces)
            surface.enabled = false;
        CheckReceiverInfluence(baseMaterial, target);
        CheckMovingView(baseMaterial);

        HoPlanarReflectionProbeSnapshot Render(Camera camera)
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(camera, request);
            Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera, out var snapshot),
                "Missing camera diagnostics.");
            return snapshot;
        }
    }

    private static void CheckReceiverInfluence(Material baseMaterial, RenderTexture target)
    {
        var camera = CreateCamera("Influence viewer");
        camera.transform.position = new Vector3(0f, 10f, 0f);
        camera.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        camera.backgroundColor = Color.white;
        baseMaterial.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f, 1f));

        var surfaces = new MeshRenderer[4];
        float[] heights = { 0f, 0.09f, 0.12f, 0f };
        for (int i = 0; i < surfaces.Length; ++i)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position = new Vector3(2f * i - 3f, heights[i], 0f);
            floor.transform.localScale = Vector3.one * 0.16f;
            if (i == 3)
                floor.transform.rotation = Quaternion.Euler(75f, 0f, 0f);
            surfaces[i] = floor.GetComponent<MeshRenderer>();
            surfaces[i].sharedMaterial = baseMaterial;
        }
        var probe = CreateProbe(Vector3.zero, 1, surfaces);
        var serialized = new SerializedObject(probe);
        serialized.FindProperty("captureSettings").FindPropertyRelative("layerMask").intValue = 0;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var readback = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
        float[] Read()
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            RenderTexture.active = previous;
            var values = new float[surfaces.Length];
            for (int i = 0; i < surfaces.Length; ++i)
            {
                Vector3 point = camera.WorldToViewportPoint(surfaces[i].transform.position);
                values[i] = readback.GetPixel((int)(point.x * target.width), (int)(point.y * target.height)).r;
            }
            return values;
        }

        float[] active = Read();
        Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera, out var snapshot)
            && snapshot.Selected == 1 && snapshot.CapturesThisFrame == 1, "Thickness uses one shared capture.");
        probe.gameObject.SetActive(false);
        float[] inactive = Read();
        for (int i = 0; i < active.Length; ++i)
            active[i] -= inactive[i];
        Debug.Log($"HO_PLR_INFLUENCE_SAMPLES onPlane={active[0]:R} edge={active[1]:R} outside={active[2]:R} slope={active[3]:R}");
        Require(active[0] > 0.05f, "The aligned in-plane receiver must show an additive reflection.");
        Require(active[1] > active[0] * 0.3f && active[1] < active[0] * 0.7f,
            "The receiver close to the outer thickness must fade.");
        Require(Mathf.Abs(active[2]) < 0.003f && Mathf.Abs(active[3]) < 0.003f,
            "Out-of-thickness and steep surfaces must use their base color.");
        Debug.Log($"HO_PLR_INFLUENCE_PASSED api={SystemInfo.graphicsDeviceType}");
    }

    private static void CheckMovingView(Material baseMaterial)
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.position = new Vector3(25f, 0f, 0f);
        floor.transform.localScale = Vector3.one * 2f;
        var renderer = floor.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = baseMaterial;
        var probe = CreateProbe(floor.transform.position, renderer, 1);
        using (var serialized = new SerializedObject(probe))
        {
            serialized.FindProperty("influenceExtents").vector3Value = new Vector3(11f, 0.1f, 11f);
            serialized.FindProperty("captureSettings").FindPropertyRelative("layerMask").intValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        var camera = CreateCamera("Moving viewer");
        camera.transform.position = floor.transform.position + Vector3.up * 5f;
        camera.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        camera.orthographicSize = 2.5f;
        camera.backgroundColor = Color.white;

        var square = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGBHalf);
        var wide = new RenderTexture(192, 108, 24, RenderTextureFormat.ARGBHalf);
        square.Create();
        wide.Create();
        try
        {
            camera.targetTexture = square;
            camera.aspect = 1f;
            var initial = Render(square);
            var stationary = Render(square);
            camera.transform.position += Vector3.right * 0.4f;
            var moved = Render(square);
            camera.transform.Rotate(0f, 0f, 8f);
            var rolled = Render(square);

            probe.gameObject.SetActive(false);
            probe.gameObject.SetActive(true);
            camera.targetTexture = wide;
            camera.aspect = wide.width / (float)wide.height;
            var wideView = Render(wide);
            Debug.Log($"HO_PLR_VIEW_MOTION initial={initial.edge:F5} stationary={stationary.edge:F5} " +
                $"moved={moved.edge:F5} movedCache={moved.snapshot.CacheHits} rolled={rolled.edge:F5} " +
                $"rollCache={rolled.snapshot.CacheHits} wide={wideView.edge:F5} center={wideView.center:F5}");

            Require(initial.edge > 0.9f && stationary.snapshot.CacheHits == 1,
                "A stationary camera should keep the existing fully covered cache.");
            Require(moved.snapshot.CacheHits == 0 && moved.snapshot.ReceiverDraws == 1 && moved.edge > 0.9f,
                "Translation must refresh the capture and cover the newly visible reflection edge.");
            Require(rolled.snapshot.CacheHits == 0 && rolled.snapshot.ReceiverDraws == 1 && rolled.edge > 0.9f,
                "Camera roll must refresh the mirror even when its forward direction stays fixed.");
            Require(wideView.edge > 0.9f && wideView.center > 0.9f,
                "The reflection field of view must match the source even when its 64px target is square.");
            Debug.Log($"HO_PLR_VIEW_MOTION_PASSED api={SystemInfo.graphicsDeviceType}");
        }
        finally
        {
            probe.gameObject.SetActive(false);
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(square);
            UnityEngine.Object.DestroyImmediate(wide);
        }

        (HoPlanarReflectionProbeSnapshot snapshot, float edge, float center) Render(RenderTexture texture)
        {
            RenderPipeline.SubmitRenderRequest(camera,
                new UniversalRenderPipeline.SingleCameraRequest { destination = texture });
            Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera, out var snapshot),
                "Missing moving camera diagnostics.");
            RenderTexture previous = RenderTexture.active;
            var readback = new Texture2D(texture.width, 1, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderTexture.active = texture;
                readback.ReadPixels(new Rect(0, texture.height / 2, texture.width, 1), 0, 0, false);
                readback.Apply();
                return (snapshot, Mathf.Min(readback.GetPixel(2, 0).r, readback.GetPixel(texture.width - 3, 0).r),
                    readback.GetPixel(texture.width / 2, 0).r);
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(readback);
            }
        }
    }

    private static Camera CreateCamera(string name)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.aspect = 1f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.transform.position = new Vector3(0f, 5f, -5f);
        camera.transform.LookAt(Vector3.zero);
        return camera;
    }

    private static HoPlanarReflectionProbe CreateProbe(Vector3 position, MeshRenderer renderer, int priority) =>
        CreateProbe(position, priority, renderer);

    private static HoPlanarReflectionProbe CreateProbe(Vector3 position, int priority, params MeshRenderer[] renderers)
    {
        var gameObject = new GameObject("Probe " + priority);
        gameObject.SetActive(false);
        gameObject.transform.position = position;
        var probe = gameObject.AddComponent<HoPlanarReflectionProbe>();
        var serialized = new SerializedObject(probe);
        serialized.FindProperty("priority").intValue = priority;
        serialized.FindProperty("frameInterval").intValue = 100;
        serialized.FindProperty("captureSettings").FindPropertyRelative("resolution").intValue = 64;
        var receivers = serialized.FindProperty("receivers");
        receivers.arraySize = renderers.Length;
        for (int i = 0; i < renderers.Length; ++i)
        {
            var receiver = receivers.GetArrayElementAtIndex(i);
            receiver.FindPropertyRelative("targetRenderer").objectReferenceValue = renderers[i];
            var surface = receiver.FindPropertyRelative("surface");
            surface.FindPropertyRelative("environmentWeight").floatValue = 1f;
            surface.FindPropertyRelative("reflectance").floatValue = 1f;
            surface.FindPropertyRelative("smoothness").floatValue = 1f;
            surface.FindPropertyRelative("baseColor").colorValue = Color.white;
            var reflection = receiver.FindPropertyRelative("reflection");
            reflection.FindPropertyRelative("strength").floatValue = 1f;
            reflection.FindPropertyRelative("tint").colorValue = Color.white;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        gameObject.SetActive(true);
        return probe;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
