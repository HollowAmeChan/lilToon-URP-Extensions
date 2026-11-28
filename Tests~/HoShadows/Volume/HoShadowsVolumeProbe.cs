using System;
using System.Collections.Generic;
using System.IO;
using lilToon.URP.Extensions.Shadows;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static class HoShadowsVolumeProbe
{
    const int Width = 144;
    const int Height = 96;
    const int VolumeLayer = 27;

    [Serializable]
    sealed class Case
    {
        public string name;
        public bool singleRequest;
        public int cameraId;
        public int mainCameraId;
        public int additionalCameraId;
        public int additionalCount;
        public int grayscalePixels;
        public int violetPixels;
        public float maximumDifference;
    }

    [Serializable]
    sealed class Report
    {
        public string unity;
        public string graphics;
        public bool passed;
        public string error;
        public List<Case> cases = new();
    }

    public static void Run()
    {
        string output = Environment.GetEnvironmentVariable("HO_SHADOWS_VOLUME_OUTPUT");
        Require(Directory.Exists(output), "Set HO_SHADOWS_VOLUME_OUTPUT to a fresh isolated output directory.");
        string reportPath = Path.Combine(output, "shadows-volume-report.json");
        Require(!File.Exists(reportPath), "The report already exists.");
        var report = new Report { unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceType.ToString() };
        try
        {
            Require(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11, "This fixture requires D3D11.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Verify(report);
            report.passed = true;
            Debug.Log("HO_SHADOWS_VOLUME_OK");
        }
        catch (Exception error)
        {
            report.error = error.ToString();
            throw;
        }
        finally
        {
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
        }
    }

    static void Verify(Report report)
    {
        var owned = new List<Object>();
        T Keep<T>(T value) where T : Object { owned.Add(value); return value; }
        RenderPipelineAsset oldGraphics = GraphicsSettings.defaultRenderPipeline;
        RenderPipelineAsset oldQuality = QualitySettings.renderPipeline;
        Light oldSun = RenderSettings.sun;
        bool oldAsync = ShaderUtil.allowAsyncCompilation;
        RenderTexture oldTarget = RenderTexture.active;
        try
        {
            var data = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var feature = Keep(ScriptableObject.CreateInstance<HoShadowsRendererFeature>());
            var witness = Keep(ScriptableObject.CreateInstance<WitnessFeature>());
            data.renderingMode = RenderingMode.Forward;
            data.rendererFeatures.Add(feature);
            data.rendererFeatures.Add(witness);
            var pipeline = Keep(UniversalRenderPipelineAsset.Create(data));
            pipeline.msaaSampleCount = 1;
            pipeline.renderScale = 1;
            pipeline.shadowDistance = 20;
            using (var settings = new SerializedObject(pipeline))
            {
                settings.FindProperty("m_MainLightShadowsSupported").boolValue = true;
                settings.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
                settings.FindProperty("m_AdditionalLightShadowsSupported").boolValue = true;
                settings.FindProperty("m_AdditionalLightsShadowmapResolution").intValue = 1024;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            ShaderUtil.allowAsyncCompilation = false;

            var root = Keep(new GameObject("Ho Shadows Volume Witness"));
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Require(lit != null, "URP Lit is unavailable.");
            var material = Keep(new Material(lit));
            material.SetColor("_BaseColor", new Color(.55f, .12f, .06f));
            MakePrimitive(root.transform, PrimitiveType.Quad, Vector3.zero, new Vector3(12, 12, 1),
                material, ShadowCastingMode.Off);
            MakePrimitive(root.transform, PrimitiveType.Cube, new Vector3(-.9f, 0, -1.3f), new Vector3(.48f, 1.25f, .22f),
                material, ShadowCastingMode.ShadowsOnly);
            MakePrimitive(root.transform, PrimitiveType.Cube, new Vector3(.9f, 0, -1.3f), new Vector3(.48f, 1.25f, .22f),
                material, ShadowCastingMode.ShadowsOnly);
            var sun = MakeLight(root.transform, LightType.Directional, Vector3.zero);
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(.19f, .21f, 1));
            sun.intensity = .8f;
            RenderSettings.sun = sun;
            MakeLight(root.transform, LightType.Point, new Vector3(-1.5f, 0, -3.7f));
            var spot = MakeLight(root.transform, LightType.Spot, new Vector3(1.5f, 0, -3.7f));
            spot.spotAngle = 113;

            Camera cameraA = MakeCamera(root.transform, "Unmatched camera", 1);
            Camera cameraB = MakeCamera(root.transform, "Volume camera", 1 << VolumeLayer);
            var volumeObject = new GameObject("Ho Shadows Override") { layer = VolumeLayer };
            volumeObject.transform.SetParent(root.transform);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Keep(ScriptableObject.CreateInstance<VolumeProfile>());
            var overrides = volume.sharedProfile.Add<HoShadowsVolume>();
            overrides.additionalLightBudget.Override(1);
            overrides.debugMode.Override(HoShadowsDebugMode.MainVisibility);
            overrides.debugInGameView.Override(true);

            var target = Keep(new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear));
            var pixels = Keep(new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true));
            target.Create();

            Color[] baseline = Sample(cameraA, "A standard, default Volume", false, true, 2);
            Color[] debug = Sample(cameraB, "B standard, matched Volume", false, true, 1);
            RequireGrayscale(report.cases[^1]);
            RequireSame(Sample(cameraA, "A single after B standard, default Volume", true, true, 2), baseline);
            RequireSame(Sample(cameraA, "A standard restores renderer defaults", false, true, 2), baseline);
            RequireSame(Sample(cameraB, "B single after A standard, matched Volume", true, true, 1), debug);

            overrides.additionalLightBudget.overrideState = false;
            Sample(cameraB, "B unoverridden budget inherits Feature", false, true, 2);
            overrides.additionalLightBudget.Override(0);
            overrides.debugMode.Override(HoShadowsDebugMode.AdditionalVisibility);
            overrides.debugLightSlot.Override(0);
            Sample(cameraB, "B zero budget, missing additional product", false, true, 0);
            RequireMissing(report.cases[^1]);

            overrides.additionalLightBudget.Override(1);
            Sample(cameraB, "B current additional slot zero", false, true, 1);
            RequireGrayscale(report.cases[^1]);
            overrides.debugLightSlot.Override(1);
            Sample(cameraB, "B nonexistent additional slot one", true, true, 1);
            RequireMissing(report.cases[^1]);

            overrides.debugMode.Override(HoShadowsDebugMode.MainVisibility);
            sun.shadows = LightShadows.None;
            Sample(cameraB, "B main source removed", true, false, 1);
            RequireMissing(report.cases[^1]);
            sun.shadows = LightShadows.Hard;
            RequireSame(Sample(cameraB, "B main source restored", false, true, 1), debug);

            overrides.debugMode.Override(HoShadowsDebugMode.Off);
            RequireSame(Sample(cameraB, "B debug off restores camera color", true, true, 1), baseline);
            overrides.enable.Override(false);
            RequireSame(Sample(cameraB, "B runtime disabled by Volume", false, false, 0), baseline);
            RequireSame(Sample(cameraA, "A single after disabled B", true, true, 2), baseline);

            Color[] Sample(Camera camera, string name, bool single, bool expectedMain, int expectedAdditional)
            {
                var sample = new Case { name = name, singleRequest = single, cameraId = camera.GetInstanceID() };
                report.cases.Add(sample);
                witness.Sample = sample;
                if (single)
                    RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                else
                    RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                witness.Sample = null;
                Require(sample.mainCameraId == (expectedMain ? sample.cameraId : 0), name + " main product camera.");
                Require(sample.additionalCount == expectedAdditional, name + " additional product count.");
                Require(sample.additionalCameraId == (expectedAdditional > 0 ? sample.cameraId : 0), name + " additional product camera.");
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false);
                Color[] values = pixels.GetPixels();
                foreach (Color pixel in values)
                {
                    if (Mathf.Abs(pixel.r - pixel.g) < .02f && Mathf.Abs(pixel.b - pixel.g) < .02f) sample.grayscalePixels++;
                    if (pixel.r > pixel.g * 2 && pixel.b > pixel.g * 2 && pixel.b > .09f) sample.violetPixels++;
                }
                return values;
            }

            void RequireSame(Color[] actual, Color[] expected)
            {
                Case sample = report.cases[^1];
                for (int i = 0; i < actual.Length; i++)
                {
                    Color difference = actual[i] - expected[i];
                    sample.maximumDifference = Mathf.Max(sample.maximumDifference,
                        Mathf.Max(Mathf.Abs(difference.r), Mathf.Max(Mathf.Abs(difference.g), Mathf.Abs(difference.b))));
                }
                Require(sample.maximumDifference < .016f, sample.name + " unexpected camera-color difference.");
            }
        }
        finally
        {
            RenderTexture.active = oldTarget;
            ShaderUtil.allowAsyncCompilation = oldAsync;
            GraphicsSettings.defaultRenderPipeline = oldGraphics;
            QualitySettings.renderPipeline = oldQuality;
            RenderSettings.sun = oldSun;
            for (int i = owned.Count - 1; i >= 0; i--) Object.DestroyImmediate(owned[i]);
        }
    }

    static Camera MakeCamera(Transform root, string name, int mask)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.transform.SetParent(root);
        camera.transform.position = new Vector3(0, 0, -7);
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 1.8f;
        camera.nearClipPlane = .25f;
        camera.farClipPlane = 25;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.allowMSAA = false;
        camera.GetUniversalAdditionalCameraData().volumeLayerMask = mask;
        return camera;
    }

    static Light MakeLight(Transform root, LightType type, Vector3 position)
    {
        var light = new GameObject(type.ToString()).AddComponent<Light>();
        light.transform.SetParent(root);
        light.transform.position = position;
        light.type = type;
        light.range = 10;
        light.intensity = 4;
        light.renderMode = LightRenderMode.ForcePixel;
        light.shadows = LightShadows.Hard;
        light.shadowBias = .015f;
        light.shadowNormalBias = 0;
        return light;
    }

    static void MakePrimitive(Transform root, PrimitiveType type, Vector3 position, Vector3 scale,
        Material material, ShadowCastingMode casting)
    {
        var primitive = GameObject.CreatePrimitive(type);
        primitive.transform.SetParent(root);
        primitive.transform.position = position;
        primitive.transform.localScale = scale;
        var renderer = primitive.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = casting;
    }

    static void RequireGrayscale(Case sample) => Require(sample.grayscalePixels > Width * Height * .9f && sample.violetPixels == 0,
        sample.name + " expected current grayscale shadow data.");

    static void RequireMissing(Case sample) => Require(sample.violetPixels > Width * Height * .9f,
        sample.name + " expected missing-product debug color.");

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    sealed class WitnessFeature : ScriptableRendererFeature
    {
        public Case Sample;
        private WitnessPass pass;

        public override void Create() => pass = new WitnessPass(this);

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (Sample != null) renderer.EnqueuePass(pass);
        }
    }

    sealed class WitnessPass : ScriptableRenderPass
    {
        private readonly WitnessFeature owner;

        public WitnessPass(WitnessFeature owner)
        {
            this.owner = owner;
            renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            Case sample = owner.Sample;
            if (frameData.Contains<HoNativeMainShadowFrameData>())
            {
                var main = frameData.Get<HoNativeMainShadowFrameData>();
                if (main.IsValid) sample.mainCameraId = main.CameraInstanceId;
            }
            if (frameData.Contains<HoAdditionalShadowFrameData>())
            {
                var additional = frameData.Get<HoAdditionalShadowFrameData>();
                if (!additional.Visibility.IsValid()) return;
                sample.additionalCameraId = additional.CameraInstanceId;
                sample.additionalCount = additional.Count;
            }
        }
    }
}
