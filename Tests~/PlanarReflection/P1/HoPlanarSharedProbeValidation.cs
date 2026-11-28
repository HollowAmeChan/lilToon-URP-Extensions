using System;
using System.Collections.Generic;
using System.IO;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static class HoPlanarSharedProbeValidation
{
    private const int Size = 256;
    private static readonly Color floorColor = new Color(0.04f, 0.06f, 0.08f, 1f);

    [Serializable]
    private sealed class Report
    {
        public string graphics;
        public Vector2Int leftPixel, rightPixel;
        public Vector2Int raisedSurfacePixel;
        public Color leftOff, rightOff, leftOn, rightOn, leftAgain, rightAgain;
        public Color rightWithCaptureHidden, leftFogOff, leftFogOn, leftOccludedOff, leftOccludedOn, rightMsaaOff, rightMsaaOn;
        public float baseProjectionAtPlanePixel, baseProjectionAtRaisedPixel, planeProjectionAtPlanePixel, planeProjectionAtRaisedPixel;
        public int candidates, selected, captures, opaqueBindings, mipLevels;
        public int msaaSamples;
        public bool passed;
    }

    public static void Run()
    {
        if (!Application.isBatchMode || !Application.dataPath.Contains("Temp~"))
            throw new InvalidOperationException("Run in an isolated batch fixture under a Temp~ directory.");

        string output = Path.GetFullPath(Path.Combine(Application.dataPath,
            "../TestResults/HoPlanarReflectionP1", SystemInfo.graphicsDeviceType.ToString()));
        if (Directory.Exists(output))
            throw new InvalidOperationException("Use a fresh results directory for this API.");
        Directory.CreateDirectory(output);

        var owned = new List<Object>();
        T Keep<T>(T target) where T : Object { owned.Add(target); return target; }
        var oldDefault = GraphicsSettings.defaultRenderPipeline;
        var oldQuality = QualitySettings.renderPipeline;
        bool oldFog = RenderSettings.fog;
        FogMode oldFogMode = RenderSettings.fogMode;
        Color oldFogColor = RenderSettings.fogColor;
        float oldFogStart = RenderSettings.fogStartDistance;
        float oldFogEnd = RenderSettings.fogEndDistance;
        bool oldAsync = ShaderUtil.allowAsyncCompilation;
        var report = new Report { graphics = SystemInfo.graphicsDeviceType.ToString() };
        int exitCode = 1;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            ShaderUtil.allowAsyncCompilation = false;

            var rendererData = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rendererData.renderingMode = RenderingMode.Forward;
            var pipeline = Keep(UniversalRenderPipelineAsset.Create(rendererData));
            pipeline.msaaSampleCount = 1;
            pipeline.supportsHDR = true;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            var camera = Keep(new GameObject("P1 source camera")).AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.aspect = 1f;
            camera.allowHDR = true;
            camera.allowMSAA = false;
            camera.fieldOfView = 48f;
            camera.transform.position = new Vector3(0f, 2.8f, -7f);
            camera.transform.LookAt(new Vector3(0f, 0.2f, 0.1f));
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Require(unlit != null, "Missing default URP unlit shader.");
            var environment = Shader.Find("Ho/Environment/URP/Lit");
            Require(environment != null && environment.isSupported, "Missing planar-enabled Environment Lit shader.");
            var floorMaterial = Keep(new Material(environment));
            floorMaterial.SetFloat("_EnvironmentDiffuseStrength", 0f);
            floorMaterial.SetFloat("_ProbeReflections", 0f);
            floorMaterial.SetFloat("_AOSource", 0f);
            floorMaterial.SetFloat("_Metallic", 1f);
            floorMaterial.SetFloat("_Smoothness", 1f);
            floorMaterial.SetColor("_BaseColor", Color.white);
            floorMaterial.SetColor("_EmissionColor", floorColor);
            var left = Keep(new GameObject("Left opaque receiver"));
            left.AddComponent<MeshFilter>().sharedMesh = Keep(CreateQuad(-3.2f, 0f));
            var leftReceiver = left.AddComponent<MeshRenderer>();
            leftReceiver.sharedMaterial = floorMaterial;
            var right = Keep(new GameObject("Right opaque receiver"));
            right.AddComponent<MeshFilter>().sharedMesh = Keep(CreateQuad(0f, 3.2f));
            var rightReceiver = right.AddComponent<MeshRenderer>();
            var rightFloorMaterial = Keep(new Material(floorMaterial));
            rightFloorMaterial.SetFloat("_Metallic", 0.65f);
            rightReceiver.sharedMaterial = rightFloorMaterial;

            var redMaterial = Keep(new Material(unlit));
            redMaterial.SetColor("_BaseColor", new Color(1f, 0.02f, 0.01f, 1f));
            var red = Keep(GameObject.CreatePrimitive(PrimitiveType.Cube));
            red.name = "Wide red reflected object";
            red.transform.position = new Vector3(-1.65f, 1.05f, 2f);
            red.transform.localScale = new Vector3(1.2f, 0.8f, 0.65f);
            red.GetComponent<Renderer>().sharedMaterial = redMaterial;
            var greenMaterial = Keep(new Material(unlit));
            greenMaterial.SetColor("_BaseColor", new Color(0.015f, 0.95f, 0.06f, 1f));
            var green = Keep(GameObject.CreatePrimitive(PrimitiveType.Cube));
            green.name = "Tall green reflected object";
            green.transform.position = new Vector3(1.75f, 0.85f, 3.3f);
            green.transform.localScale = new Vector3(0.8f, 1.15f, 0.65f);
            green.GetComponent<Renderer>().sharedMaterial = greenMaterial;

            var probeObject = Keep(new GameObject("Shared planar probe"));
            probeObject.SetActive(false);
            var probe = probeObject.AddComponent<HoPlanarReflectionProbe>();
            using (var settings = new SerializedObject(probe))
            {
                settings.FindProperty("influenceExtents").vector3Value = new Vector3(3.2f, 0.15f, 4.5f);
                var captureSettings = settings.FindProperty("captureSettings");
                captureSettings.FindPropertyRelative("resolution").intValue = Size;
                captureSettings.FindPropertyRelative("layerMask").intValue = ~(1 << 31);
                var receivers = settings.FindProperty("receivers");
                receivers.arraySize = 3;
                Bind(receivers.GetArrayElementAtIndex(0), leftReceiver);
                Bind(receivers.GetArrayElementAtIndex(1), rightReceiver);
                Bind(receivers.GetArrayElementAtIndex(2), green.GetComponent<MeshRenderer>());
                receivers.GetArrayElementAtIndex(2).FindPropertyRelative("includeInCapture").boolValue = true;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            var target = Keep(new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBHalf));
            Require(target.Create(), "Unable to create the readback target.");
            report.leftPixel = ExpectedReflectionPixel(camera, red.transform.position);
            report.rightPixel = ExpectedReflectionPixel(camera, green.transform.position);

            var off = Render(camera, target, "off", output, report);
            report.leftOff = off.left;
            report.rightOff = off.right;

            probeObject.SetActive(true);
            var on = Render(camera, target, "on", output, report);
            report.leftOn = on.left;
            report.rightOn = on.right;

            Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera, out var snapshot),
                "No shared probe diagnostics for the source camera.");
            report.candidates = snapshot.Candidates;
            report.selected = snapshot.Selected;
            report.captures = snapshot.CapturesThisFrame;
            report.opaqueBindings = snapshot.OpaqueBindings;
            Require(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(camera, probe, out var capture),
                "No shared probe capture attached to the source camera.");
            report.mipLevels = capture.mipmapCount;
            SaveCapture(capture, Path.Combine(output, "capture.png"));

            probeObject.SetActive(false);
            var again = Render(camera, target, "off-again", output, report);
            report.leftAgain = again.left;
            report.rightAgain = again.right;
            Debug.Log($"PLR_P1_SAMPLES api={report.graphics} captures={report.captures} opaque={report.opaqueBindings} " +
                $"left={report.leftPixel}: {report.leftOff} -> {report.leftOn} -> {report.leftAgain} " +
                $"right={report.rightPixel}: {report.rightOff} -> {report.rightOn} -> {report.rightAgain}");

            Require(rendererData.rendererFeatures.Count == 0, "A Renderer Feature was added to the test renderer.");
            Require(report.candidates == 1 && report.selected == 1 && report.captures == 1 && report.opaqueBindings == 2,
                "The shared probe must capture once and bind two receivers.");
            Require(report.mipLevels > 1, "The shared probe produced no reflection mip chain.");
            Require(Near(report.leftOff, report.leftAgain) && Near(report.rightOff, report.rightAgain),
                "Disabling the probe left a stale reflection on the receiver.");
            Require(Near(report.leftOff, report.rightOff), "The no-probe samples do not share the same floor color.");
            Require(report.leftOn.r - report.leftOff.r > 0.25f && report.leftOn.g - report.leftOff.g < 0.15f,
                "The left receiver did not show the red reflected object.");
            Require(report.rightOn.g - report.rightOff.g > 0.25f && report.rightOn.r - report.rightOff.r < 0.15f,
                "The right receiver did not show the green reflected object.");
            Require(leftReceiver.sharedMaterials.Length == 1 && rightReceiver.sharedMaterials.Length == 1 &&
                leftReceiver.sharedMaterial == floorMaterial && rightReceiver.sharedMaterial == rightFloorMaterial,
                "The shared probe changed the renderer material slots.");
            Require(!leftReceiver.forceRenderingOff && !rightReceiver.forceRenderingOff,
                "The capture did not restore a receiver's visibility.");

            SetReceiverFlag(probe, 2, "includeInCapture", false);
            probeObject.SetActive(true);
            report.rightWithCaptureHidden = Render(camera, target, "reflected-mesh-hidden", output, report).right;
            Require(Near(report.rightWithCaptureHidden, report.rightOff),
                "The probe still reflected a bound mesh after hiding it from the mirror camera.");
            Require(!green.GetComponent<MeshRenderer>().forceRenderingOff,
                "The hidden mesh was not restored to the main view.");
            probeObject.SetActive(false);
            SetReceiverFlag(probe, 2, "includeInCapture", true);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.black;
            RenderSettings.fogStartDistance = 1f;
            RenderSettings.fogEndDistance = 16f;
            report.leftFogOff = Render(camera, target, "fog-off", output, report).left;
            probeObject.SetActive(true);
            report.leftFogOn = Render(camera, target, "fog-on", output, report).left;
            float clearReflection = report.leftOn.r - report.leftOff.r;
            float foggedReflection = report.leftFogOn.r - report.leftFogOff.r;
            Require(foggedReflection > 0.02f && foggedReflection < clearReflection * 0.75f,
                $"Linear fog must attenuate the reflection increment: clear={clearReflection}, fog={foggedReflection}.");
            RenderSettings.fog = false;

            var occluder = Keep(GameObject.CreatePrimitive(PrimitiveType.Cube));
            occluder.name = "Opaque foreground occluder";
            occluder.layer = 31;
            occluder.transform.position = camera.ViewportToWorldPoint(
                new Vector3((report.leftPixel.x + 0.5f) / Size, (report.leftPixel.y + 0.5f) / Size, 2f));
            occluder.transform.localScale = Vector3.one * 0.25f;
            var blueMaterial = Keep(new Material(unlit));
            blueMaterial.SetColor("_BaseColor", Color.blue);
            occluder.GetComponent<Renderer>().sharedMaterial = blueMaterial;
            probeObject.SetActive(false);
            report.leftOccludedOff = Render(camera, target, "occluded-off", output, report).left;
            probeObject.SetActive(true);
            report.leftOccludedOn = Render(camera, target, "occluded-on", output, report).left;
            Require(report.leftOccludedOff.b > 0.9f && Near(report.leftOccludedOff, report.leftOccludedOn),
                "The probe drew through the opaque foreground.");

            pipeline.msaaSampleCount = 4;
            camera.allowMSAA = true;
            var msaa = Keep(new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 4 });
            Require(msaa.Create(), "Unable to create a four-sample render target.");
            report.msaaSamples = msaa.antiAliasing;
            Require(report.msaaSamples == 4, "The backend did not create a four-sample render target.");
            probeObject.SetActive(false);
            report.rightMsaaOff = Render(camera, msaa, "msaa-off", output, report).right;
            probeObject.SetActive(true);
            report.rightMsaaOn = Render(camera, msaa, "msaa-on", output, report).right;
            Require(Near(report.rightMsaaOff, report.rightOff) && Near(report.rightMsaaOn, report.rightOn),
                $"The probe changed the interior reflection with four samples: {report.rightMsaaOff} -> {report.rightMsaaOn}.");

            camera.allowMSAA = false;
            pipeline.msaaSampleCount = 1;
            const float receiverHeight = 0.115f;
            right.transform.position = Vector3.up * receiverHeight;
            green.transform.localScale = new Vector3(0.16f, 0.11f, 0.15f);
            report.raisedSurfacePixel = ExpectedReflectionPixel(camera, green.transform.position, receiverHeight);
            probeObject.SetActive(false);
            probeObject.SetActive(true);
            Render(camera, target, "raised-surface-projection", output, report);
            report.baseProjectionAtPlanePixel = MaxGreen(target, report.rightPixel);
            report.baseProjectionAtRaisedPixel = MaxGreen(target, report.raisedSurfacePixel);
            probeObject.SetActive(false);
            SetReceiverFlag(probe, 1, "projectOnProbePlane", true);
            probeObject.SetActive(true);
            Render(camera, target, "raised-plane-projection", output, report);
            report.planeProjectionAtPlanePixel = MaxGreen(target, report.rightPixel);
            report.planeProjectionAtRaisedPixel = MaxGreen(target, report.raisedSurfacePixel);
            Require(report.baseProjectionAtRaisedPixel > 0.3f && report.baseProjectionAtPlanePixel < 0.15f &&
                report.planeProjectionAtPlanePixel > 0.3f && report.planeProjectionAtRaisedPixel < 0.15f,
                $"Raised receiver at {report.raisedSurfacePixel}, plane pixel {report.rightPixel}: " +
                $"surface={report.baseProjectionAtPlanePixel}/{report.baseProjectionAtRaisedPixel}, " +
                $"plane={report.planeProjectionAtPlanePixel}/{report.planeProjectionAtRaisedPixel}.");
            report.passed = true;
            exitCode = 0;
            Debug.Log($"PLR_P1_SHARED_PROBE_PASSED api={report.graphics}");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }
        finally
        {
            File.WriteAllText(Path.Combine(output, "report.json"), JsonUtility.ToJson(report, true));
            GraphicsSettings.defaultRenderPipeline = oldDefault;
            QualitySettings.renderPipeline = oldQuality;
            RenderSettings.fog = oldFog;
            RenderSettings.fogMode = oldFogMode;
            RenderSettings.fogColor = oldFogColor;
            RenderSettings.fogStartDistance = oldFogStart;
            RenderSettings.fogEndDistance = oldFogEnd;
            ShaderUtil.allowAsyncCompilation = oldAsync;
            for (int i = owned.Count - 1; i >= 0; --i)
            {
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            }
        }
        EditorApplication.Exit(exitCode);
    }

    private static void Bind(SerializedProperty binding, MeshRenderer renderer)
    {
        binding.FindPropertyRelative("targetRenderer").objectReferenceValue = renderer;
        binding.FindPropertyRelative("sourceMaterialIndex").intValue = 0;
        binding.FindPropertyRelative("submeshIndex").intValue = 0;
        var reflection = binding.FindPropertyRelative("reflection");
        reflection.FindPropertyRelative("strength").floatValue = 1f;
        reflection.FindPropertyRelative("tint").colorValue = Color.white;
    }

    private static void SetReceiverFlag(HoPlanarReflectionProbe probe, int index, string flag, bool value)
    {
        using var settings = new SerializedObject(probe);
        settings.FindProperty("receivers").GetArrayElementAtIndex(index)
            .FindPropertyRelative(flag).boolValue = value;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Mesh CreateQuad(float minX, float maxX)
    {
        var mesh = new Mesh();
        mesh.vertices = new[] { new Vector3(minX, 0f, -4f), new Vector3(minX, 0f, 4.5f),
            new Vector3(maxX, 0f, 4.5f), new Vector3(maxX, 0f, -4f) };
        mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector2Int ExpectedReflectionPixel(Camera camera, Vector3 position, float receiverHeight = 0f)
    {
        Vector3 reflectedEye = camera.transform.position;
        reflectedEye.y = -reflectedEye.y;
        Vector3 planeHit = Vector3.Lerp(reflectedEye, position, (receiverHeight - reflectedEye.y) / (position.y - reflectedEye.y));
        Vector3 uv = camera.WorldToViewportPoint(planeHit);
        Require(uv.z > 0f && uv.x > 0f && uv.x < 1f && uv.y > 0f && uv.y < 1f,
            $"The expected reflected object is outside the viewport at {uv}.");
        return new Vector2Int(Mathf.FloorToInt(uv.x * Size), Mathf.FloorToInt(uv.y * Size));
    }

    private static float MaxGreen(RenderTexture source, Vector2Int center)
    {
        var image = Read(source);
        try
        {
            float maximum = 0f;
            for (int x = center.x - 1; x <= center.x + 1; x++)
            for (int y = center.y - 1; y <= center.y + 1; y++)
                maximum = Mathf.Max(maximum, image.GetPixel(x, y).g);
            return maximum;
        }
        finally { Object.DestroyImmediate(image); }
    }

    private static (Color left, Color right) Render(Camera camera, RenderTexture renderTarget, string label,
        string output, Report report)
    {
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = renderTarget };
        RenderPipeline.SubmitRenderRequest(camera, request);
        var image = Read(renderTarget);
        try
        {
            File.WriteAllBytes(Path.Combine(output, label + ".png"), image.EncodeToPNG());
            return (image.GetPixel(report.leftPixel.x, report.leftPixel.y),
                image.GetPixel(report.rightPixel.x, report.rightPixel.y));
        }
        finally { Object.DestroyImmediate(image); }
    }

    private static void SaveCapture(RenderTexture capture, string path)
    {
        var image = Read(capture);
        try { File.WriteAllBytes(path, image.EncodeToPNG()); }
        finally { Object.DestroyImmediate(image); }
    }

    private static Texture2D Read(RenderTexture source)
    {
        var previous = RenderTexture.active;
        var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
        try
        {
            RenderTexture.active = source;
            image.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0, false);
            image.Apply(false);
            return image;
        }
        catch
        {
            Object.DestroyImmediate(image);
            throw;
        }
        finally { RenderTexture.active = previous; }
    }

    private static bool Near(Color first, Color second) => Mathf.Abs(first.r - second.r) < 0.02f &&
        Mathf.Abs(first.g - second.g) < 0.02f && Mathf.Abs(first.b - second.b) < 0.02f;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
