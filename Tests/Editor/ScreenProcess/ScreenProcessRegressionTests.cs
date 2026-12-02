using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.PostProcessing;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.SurfaceBuffer;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.Tests
{
    // These tests draw the shipping shaders and real features. Analytic colors/coverage are the
    // oracle: no duplicated DoF implementation and no 5% tolerance that can hide a thin outline halo.
    public sealed class ScreenProcessRegressionTests
    {
        const int Width = 192, Height = 128, TestLayer = 31;
        const float LeakTolerance = 0.0005f;
        readonly List<Object> owned = new List<Object>();
        RenderPipelineAsset oldGraphics, oldQuality;
        bool oldCompatibility, oldAsync;
        Scene testScene, oldScene;
        RenderTexture output;
        Camera camera;

        T Keep<T>(T obj) where T : Object { owned.Add(obj); return obj; }
        GameObject GameObject(string name)
        {
            var go = Keep(new GameObject(name)); go.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(go, testScene); return go;
        }

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a GPU; do not run with -nographics.");
            oldGraphics = GraphicsSettings.defaultRenderPipeline; oldQuality = QualitySettings.renderPipeline;
            oldCompatibility = GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>()?.enableRenderCompatibilityMode ?? false;
            oldAsync = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            oldScene = SceneManager.GetActiveScene();
            // A preview scene does not require saving or modifying an existing untitled scene.
            testScene = EditorSceneManager.NewPreviewScene();
            var renderer = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            SetPipeline(renderer);
            camera = GameObject("SP regression camera").AddComponent<Camera>(); camera.enabled = false;
            camera.scene = testScene;
            camera.transform.position = new Vector3(0,0,-5); camera.transform.LookAt(Vector3.zero);
            camera.orthographic = true; camera.orthographicSize = 1; camera.cullingMask = 1 << TestLayer;
            camera.GetUniversalAdditionalCameraData().volumeLayerMask = 1 << TestLayer;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            output = Keep(new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear));
            output.Create(); Render(); // Initialize URP's shared samplers, blitter and camera state.
        }

        void SetPipeline(UniversalRendererData renderer, int samples = 1)
        {
            var pipeline = Keep(UniversalRenderPipelineAsset.Create(renderer)); pipeline.msaaSampleCount = samples;
            GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = pipeline;
        }

        void AddGeometryBufferWithSurface(UniversalRendererData renderer)
        {
            var geometry = Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>());
            geometry.SurfaceSettings.enabled = true;
            renderer.rendererFeatures.Add(geometry);
        }

        static void SetCompatibilityMode(bool compatibility)
        {
            #if URP_COMPATIBILITY_MODE
            var graphSettings = GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>();
            if (graphSettings != null) graphSettings.enableRenderCompatibilityMode = compatibility;
            #else
            if (compatibility) Assert.Ignore("Compatibility mode requires the URP_COMPATIBILITY_MODE define.");
            #endif
        }

        [TearDown]
        public void TearDown()
        {
            var graphSettings = GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>();
            SetCompatibilityMode(oldCompatibility);
            GraphicsSettings.defaultRenderPipeline = oldGraphics; QualitySettings.renderPipeline = oldQuality;
            ShaderUtil.allowAsyncCompilation = oldAsync;
            for (int i = owned.Count - 1; i >= 0; --i) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            owned.Clear();
            if (oldScene.IsValid() && oldScene.isLoaded) SceneManager.SetActiveScene(oldScene);
            if (testScene.IsValid()) EditorSceneManager.ClosePreviewScene(testScene);
        }

        Texture2D Texture(Color[] pixels)
        {
            var texture = Keep(new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true));
            texture.SetPixels(pixels); texture.Apply(); return texture;
        }
        Texture2D Solid(Color color)
        {
            var pixels = new Color[Width * Height]; Array.Fill(pixels, color); return Texture(pixels);
        }

        Material SpecializedOutline(string family, float width, Color color)
        {
            var shader = Shader.Find("Ho/" + family + "/URP/" + family);
            Assert.That(shader, Is.Not.Null, "Install Cloth/Hair URP in the material integration host.");
            var material = Keep(new Material(shader)); material.enableInstancing = true;
            void Set(string name, float value) { if (material.HasProperty(name)) material.SetFloat(name, value); }
            Set("_SurfaceMode", 0); Set("_OutlineEnabled", 1); Set("_OutlineWidthMode", 0);
            Set("_OutlineWidth", width); Set("_OutlineBaseColorWeight", 0); Set("_OutlineMaskStrength", 0);
            Set("_HoSemanticWeight", 1); Set("_MainLightStrength", 1);
            Set("_UseEnvironmentLighting", 0); Set("_EnvironmentStrength", 0);
            Set("_ReceiveShadows", 0); Set("_ReceiveShadowStrength", 0); Set("_AOSource", 0); Set("_AOInput", 0);
            Set("_UseAODarkening", 0); Set("_UseSpecular", 0); Set("_UseBacklight", 0); Set("_UseRim", 0);
            Set("_RimStrength", 0); Set("_UseMatCap", 0); Set("_MatCapStrength", 0); Set("_UseEmission", 0);
            Set("_PrimaryHighlightStrength", 0); Set("_SecondaryHighlightStrength", 0);
            material.SetColor("_BaseColor", Color.white); material.SetColor("_OutlineColor", color);
            SyncSpecialized(material);
            return material;
        }

        static void SyncSpecialized(Material material)
        {
            string family = material.shader.name == "Ho/Hair/URP/Hair" ? "Hair" : "Cloth";
            string ns = "HoShader." + family + "URP.Editor";
            var gui = Type.GetType(ns + "." + family + "MaterialUtility, " + ns, true);
            var method = gui.GetMethod(family == "Hair" ? "SyncSurfaceMode" : "SyncMaterial", BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "Material integration uses the package's public synchronizer.");
            method.Invoke(null, new object[] { material });
        }
        Color[] Read()
        {
            var prior = RenderTexture.active; RenderTexture.active = output;
            try
            {
                var texture = Keep(new Texture2D(Width, Height, TextureFormat.RGBAFloat, false, true));
                texture.ReadPixels(new Rect(0,0,Width,Height),0,0); texture.Apply(); return texture.GetPixels();
            }
            finally { RenderTexture.active = prior; }
        }
        Color[] Render()
        {
            VolumeManager.instance.Update(camera.transform, 1 << TestLayer);
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.StandardRequest { destination = output });
            return Read();
        }
        Material Material(string effect)
        {
            var shader = Shader.Find("Hidden/lilToon/URP/ScreenProcess/" + effect);
            Assert.That(shader, Is.Not.Null, effect + " shader missing");
            var material = Keep(new Material(shader)); material.SetFloat("_Intensity",1);
            material.SetVector("_LayerParams0",new Vector4(1,3,50,5.6f));
            material.SetVector("_LayerParams1",new Vector4(4,18,18,1));
            material.SetVector("_LayerParams2",new Vector4(7,1,0,0)); material.SetVector("_LayerParams3",Vector4.one);
            return material;
        }
        Color[] Draw(Material material, Texture source, Texture depth, Texture outline, Texture coverage,
            bool geometry = true, bool outlineValid = true, bool coverageValid = false, bool cameraDepthValid = false)
        {
            using (var cmd = new CommandBuffer())
            {
                cmd.SetRenderTarget(output); cmd.SetViewport(new Rect(0,0,Width,Height));
                cmd.SetGlobalTexture("_BlitTexture",source);
                cmd.SetGlobalVector("_BlitTexture_TexelSize",new Vector4(1f/Width,1f/Height,Width,Height));
                cmd.SetGlobalVector("_BlitScaleBias",new Vector4(1,1,0,0));
                cmd.SetGlobalVector("_ProjectionParams",new Vector4(1,.1f,100,.01f));
                cmd.SetGlobalFloat("_HoGeometryBufferValid",geometry ? 1 : 0);
                cmd.SetGlobalFloat("_lilHoSPOutlineDepthValid",outlineValid ? 1 : 0);
                cmd.SetGlobalFloat("_HoGeometryBufferOutlineCoverageTextureValid",coverageValid ? 1 : 0);
                cmd.SetGlobalFloat("_lilHoSPCameraDepthValid",cameraDepthValid ? 1 : 0);
                cmd.SetGlobalFloat("_lilHoSPCameraNormalsValid",0);
                cmd.SetGlobalTexture("_HoGeometryBufferNormalDepthTexture",depth);
                cmd.SetGlobalTexture("_HoGeometryBufferOutlineNormalDepthTexture",outline);
                cmd.SetGlobalTexture("_HoGeometryBufferOutlineCoverageTexture",coverage);
                cmd.SetGlobalVector("unity_OrthoParams",new Vector4(2,2,0,1));
                cmd.SetGlobalMatrix("unity_MatrixInvVP",Matrix4x4.identity); cmd.SetGlobalMatrix("unity_MatrixV",Matrix4x4.identity);
                cmd.DrawProcedural(Matrix4x4.identity,material,0,MeshTopology.Triangles,3); Graphics.ExecuteCommandBuffer(cmd);
            }
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False, material.shader.name + " failed to compile");
            return Read();
        }
        void Inputs(float slope, out Color[] colors, out Texture depth, out Texture outline)
        {
            colors = new Color[Width * Height]; var depths = new Color[colors.Length]; var shells = new Color[colors.Length];
            for (int y = 0; y < Height; ++y) for (int x = 0; x < Width; ++x)
            {
                int i = x + Width * y; float d = x + .5f - (76 + slope * (y - Height * .5f));
                bool shell = d >= 0 && d < 3;
                colors[i] = d < 0 ? Color.green : shell ? Color.red : Color.blue;
                depths[i] = new Color(.5f,.5f,1,d < 0 ? 3 : 40);
                shells[i] = shell ? new Color(.5f,.5f,1,3) : Color.clear;
            }
            depth = Texture(depths); outline = Texture(shells);
        }
        static void AssertNoLeak(Color[] original, Color[] actual)
        {
            float leak = 0, shellError = 0;
            for (int i = 0; i < actual.Length; ++i)
            {
                if (original[i].b == 1) leak = Mathf.Max(leak,actual[i].r);
                if (original[i].r == 1) shellError = Mathf.Max(shellError,Mathf.Abs(actual[i].r - 1));
            }
            Assert.That(leak, Is.LessThanOrEqualTo(LeakTolerance), "Focused outline leaked into background");
            Assert.That(shellError, Is.LessThanOrEqualTo(LeakTolerance), "Focused outline itself was blurred");
        }

        [TestCase(0f,0,false), TestCase(.6f,0,true), TestCase(1.3f,0,true)]
        [TestCase(0f,1,false), TestCase(.6f,1,true), TestCase(1.3f,1,true)]
        [TestCase(0f,2,false), TestCase(.6f,2,true), TestCase(1.3f,2,true)]
        public void FocusedOutlineDoesNotLeak(float slope, int mode, bool highQuality)
        {
            Inputs(slope,out var colors,out var depth,out var outline);
            var material = Material("DepthOfField"); material.SetVector("_LayerParams0",new Vector4(mode,3,50,5.6f));
            material.SetVector("_LayerParams1",new Vector4(4,18,18,highQuality ? 1 : 0));
            foreach (float coverage in new[] { .25f,.5f,1f })
                AssertNoLeak(colors,Draw(material,Texture(colors),depth,outline,Solid(new Color(coverage,coverage,0,1)),coverageValid:true));
            AssertNoLeak(colors,Draw(material,Texture(colors),depth,outline,Texture2D.blackTexture)); // 1x depth-validity fallback.
        }

        [Test]
        public void ZeroCoverageAndMissingOutlineDoNotReuseShellDepth()
        {
            Inputs(.6f,out var colors,out var depth,out var outline); var material = Material("DepthOfField");
            var zero = Draw(material,Texture(colors),depth,outline,Texture2D.blackTexture,coverageValid:true);
            var missing = Draw(material,Texture(colors),depth,outline,Texture2D.whiteTexture,outlineValid:false,coverageValid:true);
            float delta = 0, blurredShell = 0;
            for (int i = 0; i < zero.Length; ++i)
            {
                delta = Mathf.Max(delta,Mathf.Abs(zero[i].r - missing[i].r));
                if (colors[i].r == 1) blurredShell = Mathf.Max(blurredShell,1-zero[i].r);
            }
            Assert.That(delta,Is.LessThan(LeakTolerance));
            Assert.That(blurredShell,Is.GreaterThan(.1f),"Explicit zero coverage must override a stale nonzero depth");
        }

        [Test]
        public void DefocusedOutlineStillBlurs()
        {
            Inputs(.6f,out var colors,out var depth,out var outline); var material = Material("DepthOfField");
            material.SetVector("_LayerParams0",new Vector4(1,10,50,5.6f)); material.SetVector("_LayerParams3",new Vector4(6,1,1,1));
            var actual = Draw(material,Texture(colors),depth,outline,Texture2D.blackTexture);
            float change = 0; for (int i = 0; i < actual.Length; ++i) if (colors[i].r == 1) change = Mathf.Max(change,1-actual[i].r);
            Assert.That(change,Is.GreaterThan(.1f),"Do not reintroduce the old force-sharp outline workaround");
        }

        [Test]
        public void OutlineDepthOffsetCanDefocusAnOtherwiseFocusedOwner()
        {
            Inputs(.6f,out var colors,out var depth,out var originalOutline);
            var material = Material("DepthOfField");
            AssertNoLeak(colors,Draw(material,Texture(colors),depth,originalOutline,Texture2D.blackTexture));
            var shifted = new Color[colors.Length];
            for (int i = 0; i < shifted.Length; ++i) if (colors[i].r == 1) shifted[i] = new Color(.5f,.5f,1,6);
            var actual = Draw(material,Texture(colors),depth,Texture(shifted),Texture2D.blackTexture);
            float change = 0;
            for (int i = 0; i < actual.Length; ++i) if (colors[i].r == 1) change = Mathf.Max(change,1-actual[i].r);
            Assert.That(change,Is.GreaterThan(.05f),"A shell displaced from the focus plane must retain its own visual depth");
        }

        [Test]
        public void WeightedGatherPreservesUniformColor()
        {
            Inputs(.6f,out _,out var depth,out var outline);
            var color = new Color(.2f,.5f,.8f,1);
            var actual = Draw(Material("DepthOfField"),Solid(color),depth,outline,Texture2D.blackTexture);
            foreach (var pixel in actual)
            {
                Assert.That(pixel.r,Is.EqualTo(color.r).Within(.001f));
                Assert.That(pixel.g,Is.EqualTo(color.g).Within(.001f));
                Assert.That(pixel.b,Is.EqualTo(color.b).Within(.001f));
            }
        }

        [Test]
        public void MissingDepthInputsPreserveColor()
        {
            Inputs(.6f,out var colors,out var depth,out var outline);
            var actual = Draw(Material("DepthOfField"),Texture(colors),depth,outline,Texture2D.whiteTexture,geometry:false);
            for (int i = 0; i < colors.Length; ++i) Assert.That(actual[i].r,Is.EqualTo(colors[i].r).Within(LeakTolerance));
        }

        [Test]
        public void OrthographicDepthFallbackKeepsFocusedColor()
        {
            Inputs(.6f,out var colors,out var depth,out var outline);
            float raw = (3-.1f)/(100-.1f); if (SystemInfo.usesReversedZBuffer) raw = 1-raw;
            Shader.SetGlobalTexture("_CameraDepthTexture",Solid(new Color(raw,0,0,1)));
            var actual = Draw(Material("DepthOfField"),Texture(colors),depth,outline,Texture2D.blackTexture,geometry:false,cameraDepthValid:true);
            for (int i = 0; i < colors.Length; ++i) Assert.That(actual[i].r,Is.EqualTo(colors[i].r).Within(LeakTolerance));
        }

        Material BokehZoom()
        {
            var material = Material("BokehZoomBlur");
            material.SetFloat("_LayerBlendMode", (float)ScreenProcessBlendMode.Add);
            material.SetColor("_LayerColor", Color.white);
            material.SetVector("_LayerParams0", new Vector4(0,3,50,5.6f));
            material.SetVector("_LayerParams1", new Vector4(.6f,.1f,0,1));
            material.SetVector("_LayerParams2", new Vector4(-1,0,1,1));
            material.SetVector("_LayerParams3", new Vector4(3,1,1,1));
            material.SetVector("_LayerParams4", new Vector4(6,1,0,0));
            material.SetVector("_LayerParams5", new Vector4(1,0,0,0));
            return material;
        }

        [TestCase(0f), TestCase(.6f)]
        public void BokehZoomProtectsFocusedOutlineAtEveryColorContributor(float dispersion)
        {
            Inputs(.6f,out var colors,out var depth,out var outline);
            var material = BokehZoom(); material.SetVector("_LayerParams4",new Vector4(6,1,0,dispersion));
            foreach (float coverage in new[] { .25f,.5f,1f })
                AssertNoLeak(colors,Draw(material,Texture(colors),depth,outline,
                    Solid(new Color(coverage,coverage,0,1)),coverageValid:true));
        }

        [TestCase(1f,1f,true), TestCase(0f,1f,true), TestCase(1f,0f,false)]
        public void BokehZoomBackgroundResponseCanBeDisabled(float foreground, float background, bool expectEffect)
        {
            var material = BokehZoom();
            material.SetVector("_LayerParams3",new Vector4(3,foreground,background,1));
            Color source = new Color(4,2,1,.7f);
            var actual = Draw(material,Solid(source),Solid(new Color(.5f,.5f,1,40)),
                Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
            foreach (var pixel in actual)
            {
                Assert.That(pixel.r, expectEffect ? Is.GreaterThan(4.5f) : Is.EqualTo(4).Within(.001f));
                Assert.That(pixel.a,Is.EqualTo(.7f).Within(.001f));
            }
        }

        [Test]
        public void BokehZoomFocusAndMissingDepthKeepTheOriginal()
        {
            var material = BokehZoom();
            Color source = new Color(4,2,1,1);
            foreach (bool geometry in new[] { true,false })
            {
                var actual = Draw(material,Solid(source),Solid(new Color(.5f,.5f,1,3)),
                    Texture2D.blackTexture,Texture2D.blackTexture,geometry:geometry,outlineValid:false);
                foreach (var pixel in actual) Assert.That(pixel.r,Is.EqualTo(4).Within(.001f));
            }
        }

        [Test]
        public void BokehZoomFocusTargetDoesNotReadDepthOfFieldConfiguration()
        {
            var target = GameObject("Zoom focus target").transform;
            target.position = camera.transform.position + camera.transform.forward * 7;
            var other = GameObject("Unrelated DoF target").transform; other.position = Vector3.one * 100;
            var layer = new ScreenProcessLayer { effect=ScreenProcessEffect.BokehZoomBlur,
                parameters0=new Vector4(1,12,50,5.6f),bokehZoomFocusTarget=target,bokehZoomFocusOffset=2,
                depthOfFieldFocusTarget=other,depthOfFieldFocusOffset=1000 };
            var pass = typeof(ScreenProcessRendererFeature).Assembly.GetType("lilToon.URP.Extensions.PostProcessing.ScreenProcessPass");
            var resolve = pass.GetMethod("ResolveLayerFocusDistance",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            Assert.That((float)resolve.Invoke(null,new object[]{layer,camera}),Is.EqualTo(9).Within(.001f));
            layer.bokehZoomFocusTarget = null;
            Assert.That((float)resolve.Invoke(null,new object[]{layer,camera}),Is.EqualTo(-1),"Missing target must keep the layer's fallback distance.");
            layer.bokehZoomFocusTarget = target; layer.parameters0 = new Vector4(0,12,50,5.6f);
            Assert.That((float)resolve.Invoke(null,new object[]{layer,camera}),Is.EqualTo(-1),"Fixed focus must not read a target.");
        }

        [Test]
        public void BokehZoomStreaksOnlyDefocusedHighlights()
        {
            var colors = new Color[Width * Height]; Array.Fill(colors,Color.black);
            for (int y=58;y<69;y++) for (int x=60;x<66;x++) colors[x+y*Width]=Color.white*4;
            var material = BokehZoom();
            var far = Draw(material,Texture(colors),Solid(new Color(.5f,.5f,1,40)),
                Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
            var focused = Draw(material,Texture(colors),Solid(new Color(.5f,.5f,1,3)),
                Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
            int streak = 0;
            for (int i=0;i<colors.Length;i++)
            {
                if (colors[i].r == 0 && far[i].r > .01f) streak++;
                Assert.That(focused[i].r,Is.EqualTo(colors[i].r).Within(.001f));
            }
            Assert.That(streak,Is.GreaterThan(8),"A defocused highlight must generate an actual radial streak.");
            WriteLensPreview("zoom-source.png",colors);
            WriteLensPreview("zoom-defocused.png",far);
            WriteLensPreview("zoom-focused.png",focused);
        }

        void WriteLensPreview(string name, Color[] pixels)
        {
            string directory=System.Environment.GetEnvironmentVariable("HO_SP_LENS_PREVIEW_DIR");
            if(string.IsNullOrEmpty(directory)) return;
            var display=new Color[pixels.Length];
            for(int i=0;i<pixels.Length;i++)
            {
                Color c=pixels[i];
                display[i]=new Color(c.r/(1+c.r),c.g/(1+c.g),c.b/(1+c.b),1).gamma;
            }
            System.IO.Directory.CreateDirectory(directory);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,name),Texture(display).EncodeToPNG());
        }

        [Test]
        public void DofApertureBokehSpreadsDefocusedHighlightsWithTheLensShape()
        {
            var colors=new Color[Width*Height]; Array.Fill(colors,Color.black);
            for(int y=60;y<67;y++) for(int x=92;x<99;x++) colors[x+y*Width]=Color.white*8;
            var material=Material("DepthOfField");
            material.SetColor("_LayerColor",Color.white);
            material.SetVector("_LayerParams1",new Vector4(4,18,30,1));
            material.SetVector("_LayerParams2",new Vector4(6,.25f,15,(float)ScreenProcessBlendMode.Add));
            material.SetVector("_LayerParams4",new Vector4(1,1,0,4));
            material.SetVector("_LayerParams5",new Vector4(1,1,0,1));
            var actual=Draw(material,Texture(colors),Solid(new Color(.5f,.5f,1,40)),
                Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
            int spread=0; for(int i=0;i<colors.Length;i++) if(colors[i].r==0 && actual[i].r>.01f) spread++;
            Assert.That(spread,Is.GreaterThan(50));
            WriteLensPreview("aperture-source.png",colors);
            WriteLensPreview("aperture-bokeh.png",actual);
        }

        [TestCase(1f,0f,2f,12f), TestCase(1f,10f,2f,4f)]
        [TestCase(1f,0f,0f,4f), TestCase(0f,0f,2f,4f)]
        public void DofApertureBokehThresholdGainAndDisable(float enabled, float threshold, float gain, float expected)
        {
            var material = Material("DepthOfField");
            material.SetColor("_LayerColor",Color.white);
            material.SetVector("_LayerParams2",new Vector4(6,1,0,(float)ScreenProcessBlendMode.Add));
            material.SetVector("_LayerParams4",new Vector4(enabled,threshold,0,gain));
            material.SetVector("_LayerParams5",new Vector4(1,.75f,0,0));
            var actual = Draw(material,Solid(new Color(4,4,4,.7f)),Solid(new Color(.5f,.5f,1,40)),
                Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
            foreach(var pixel in actual)
            {
                Assert.That(pixel.r,Is.EqualTo(expected).Within(.01f));
                Assert.That(pixel.a,Is.EqualTo(.7f).Within(.001f));
            }
        }

        [TestCase(0f), TestCase(.7f)]
        public void DofApertureBokehKeepsFocusedOutlineOutOfHighlights(float dispersion)
        {
            Inputs(.6f,out var colors,out var depth,out var outline);
            var material = Material("DepthOfField");
            material.SetColor("_LayerColor",Color.white);
            material.SetVector("_LayerParams2",new Vector4(6,1,0,(float)ScreenProcessBlendMode.Add));
            material.SetVector("_LayerParams4",new Vector4(1,.1f,0,4));
            material.SetVector("_LayerParams5",new Vector4(1,.75f,dispersion,0));
            foreach(float coverage in new[]{.25f,.5f,1f})
                AssertNoLeak(colors,Draw(material,Texture(colors),depth,outline,
                    Solid(new Color(coverage,coverage,0,1)),coverageValid:true));
        }

        [Test]
        public void DofApertureBokehDoesNotEnhanceFocusedOrDarkColors()
        {
            var material = Material("DepthOfField");
            material.SetColor("_LayerColor",Color.white);
            material.SetVector("_LayerParams2",new Vector4(6,1,0,(float)ScreenProcessBlendMode.Add));
            material.SetVector("_LayerParams4",new Vector4(1,1,0,4));
            material.SetVector("_LayerParams5",new Vector4(1,.75f,0,0));
            foreach(bool focused in new[]{true,false})
            {
                var source = focused ? new Color(4,4,4,1) : new Color(.1f,.1f,.1f,1);
                var actual = Draw(material,Solid(source),Solid(new Color(.5f,.5f,1,focused ? 3 : 40)),
                    Texture2D.blackTexture,Texture2D.blackTexture,outlineValid:false);
                foreach(var pixel in actual) Assert.That(pixel.r,Is.EqualTo(source.r).Within(.002f));
            }
        }

        [TestCase(false,false,false), TestCase(true,false,false)]
        [TestCase(false,true,false), TestCase(true,true,false)]
        [TestCase(false,false,true), TestCase(true,false,true)]
        [TestCase(false,true,true), TestCase(true,true,true)]
        public void LensEffectsDeclareDepthAndCompositeInBothRenderPaths(bool compatibility, bool geometry, bool aperture)
        {
            var rd=Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            if(geometry) rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>()));
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd);
            SetCompatibilityMode(compatibility);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(2,2,2,1);
            var baseline=Render();
            var volume=GameObject("Independent lens volume").AddComponent<Volume>(); volume.isGlobal=true;
            var profile=Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile=profile;
            var stack=profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer=new ScreenProcessLayer { effect=aperture ? ScreenProcessEffect.DepthOfField : ScreenProcessEffect.BokehZoomBlur,
                blendMode=ScreenProcessBlendMode.Add,parameters0=new Vector4(aperture ? 1 : 0,3,50,5.6f),
                parameters1=aperture ? new Vector4(4,18,18,1) : new Vector4(.3f,0,0,1),
                parameters2=aperture ? new Vector4(6,1,0,(float)ScreenProcessBlendMode.Add) : new Vector4(0,0,1,1),
                parameters3=new Vector4(3,1,1,1),
                parameters4=aperture ? new Vector4(1,0,0,1) : new Vector4(6,1,0,0),
                parameters5=aperture ? new Vector4(1,.75f,0,0) : new Vector4(1,0,0,0) };
            stack.layers.value.Add(layer);
            var actual=Render();
            int center=Width/2+Height/2*Width;
            Assert.That(actual[center].r,Is.GreaterThan(baseline[center].r+.1f),
                "Lens effect did not receive its declared depth or failed to composite.");
            layer.enabled=false; var disabled=Render();
            Assert.That(disabled[center].r,Is.EqualTo(baseline[center].r).Within(.01f));
        }

        [Test]
        public void HeightFogUsesScreenUvExactlyOnce()
        {
            var material = Material("DepthFog"); material.SetVector("_LayerParams0",Vector4.zero);
            material.SetVector("_LayerParams2",new Vector4(0,0,0,1)); material.SetVector("_LayerParams3",new Vector4(0,0,-1,1));
            material.SetVector("_LayerParams4",new Vector4(1,1,1,0)); material.SetVector("_LayerParams5",new Vector4(0,1,1,0));
            Shader.SetGlobalTexture("_CameraDepthTexture",Texture2D.whiteTexture);
            var actual = Draw(material,Solid(Color.black),Solid(new Color(.5f,.5f,1,5)),Texture2D.blackTexture,Texture2D.blackTexture,cameraDepthValid:true);
            for (int y = 0; y < Height; ++y)
            {
                float height = ((y+.5f)/Height)*2-1; if (SystemInfo.graphicsUVStartsAtTop) height = -height;
                float t = Mathf.Clamp01((height+1)*.5f); float expected = 1-t*t*(3-2*t);
                Assert.That(actual[Width/2+Width*y].r,Is.EqualTo(expected).Within(.001f),"Height fog row " + y);
            }
        }

        [TestCase(1), TestCase(2), TestCase(4)]
        public void PrivateOutlineDepthCopyPreservesStencil(int samples)
        {
            var desc = new RenderTextureDescriptor(Width,Height,UnityEngine.Experimental.Rendering.GraphicsFormat.None,
                UnityEngine.Experimental.Rendering.GraphicsFormat.D24_UNorm_S8_UInt) { msaaSamples=samples,bindMS=samples>1 };
            var source = Keep(new RenderTexture(desc)); source.Create(); var destination = Keep(new RenderTexture(desc)); destination.Create();
            output.Release(); output.antiAliasing = samples; output.Create();
            var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineStencilCopyProbe")));
            foreach (bool copy in new[]{false,true})
            {
                using (var cmd = new CommandBuffer())
                {
                    cmd.SetRenderTarget(output,destination); cmd.ClearRenderTarget(RTClearFlags.All,Color.clear,1,0);
                    cmd.SetRenderTarget(output,source); cmd.ClearRenderTarget(RTClearFlags.All,Color.clear,1,0);
                    cmd.DrawProcedural(Matrix4x4.identity,material,0,MeshTopology.Triangles,3);
                    cmd.SetRenderTarget(output);
                    if (copy) cmd.CopyTexture(source,destination);
                    cmd.SetRenderTarget(output,destination); cmd.ClearRenderTarget(RTClearFlags.Color,Color.clear,1,0);
                    cmd.DrawProcedural(Matrix4x4.identity,material,1,MeshTopology.Triangles,3); Graphics.ExecuteCommandBuffer(cmd);
                }
                Assert.That(Read()[Width/2 + Width*Height/2].r,Is.EqualTo(copy ? 1 : 0).Within(.001f),"Depth-only copy preserves stencil at " + samples + "x");
            }
        }

        [TestCase(false,1), TestCase(true,1), TestCase(false,2), TestCase(true,2), TestCase(false,4), TestCase(true,4)]
        public void AcOwnsOutlineIdentityAndSemanticsWithoutChangingPhysicalDomain(bool compatibility, int cameraSamples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var ob = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>());
            ob.Settings.useFallbackMaterial = false; ob.Settings.sampleCount = HoObjectBufferSampleCount.Four;
            rd.rendererFeatures.Add(ob);
            AddGeometryBufferWithSurface(rd);
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd,cameraSamples); SetCompatibilityMode(compatibility);
            output.Release(); output.antiAliasing = cameraSamples; output.Create();
            var actor = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Quad)); actor.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(actor,testScene); actor.transform.localScale = Vector3.one * 4;
            var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineHandoffSubject"))); material.enableInstancing = true;
            actor.GetComponent<Renderer>().sharedMaterial = material;
            var group = actor.AddComponent<HoObjectBufferGroup>();
            RegionFixture.Add(group, new RegionFixture { name="Face",roles=RegionFixtureRole.Subject | RegionFixtureRole.Face,
                renderers=new Object[]{actor.GetComponent<Renderer>()} });
            group.selections.Add(new HoObjectBufferSelectionEntry { name="Face",sharedName="Face", renderers=new Object[]{actor} }); group.Apply();
            var volume = GameObject("AC outline owner volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { name="AC outline inheritance",effect=ScreenProcessEffect.DepthOfField,intensity=0 };
            stack.layers.Override(new List<ScreenProcessLayer>{layer}); var original = Render();
            layer.intensity = 1; layer.debugMask = true;
            Color[] Query(HoACQueryKind kind, HoACMaskDomain domain = HoACMaskDomain.Screen)
            {
                layer.maskSource = kind; layer.maskDomain = domain; layer.maskSemanticName = "Face";
                layer.maskId = kind == HoACQueryKind.Identity ? (int)HoACSurfaceCatalog.GetSurfaceIdentity(actor.GetComponent<Renderer>()) : group.groupId;
                return Render();
            }
            foreach (var kind in new[]{HoACQueryKind.TotalCoverage,HoACQueryKind.Group,HoACQueryKind.Identity,HoACQueryKind.Semantic,HoACQueryKind.SelectionGroup})
            {
                var visual = Query(kind); var physical = Query(kind,HoACMaskDomain.Geometry);
                for (int i = 0; i < original.Length; ++i)
                {
                    float visible = original[i].r + original[i].g;
                    Assert.That(visual[i].r,Is.EqualTo(visible).Within(.006f),kind + " visible subject + shell pixel " + i);
                    Assert.That(physical[i].r,Is.EqualTo(original[i].g).Within(.006f),kind + " physical pool excludes shell pixel " + i);
                }
            }
            var shellOnly = Query(HoACQueryKind.Semantic,HoACMaskDomain.Outline);
            for (int i = 0; i < original.Length; ++i) Assert.That(shellOnly[i].r,Is.EqualTo(original[i].r).Within(.006f));
            foreach (float weight in new[]{.25f,0f})
            {
                material.SetFloat("_HoSemanticWeight",weight); var semantic = Query(HoACQueryKind.Semantic);
                for (int i = 0; i < original.Length; ++i)
                    Assert.That(semantic[i].r,Is.EqualTo((original[i].r+original[i].g)*weight).Within(.006f),"Surface semantic weight=" + weight + " pixel=" + i);
                var identity = Query(HoACQueryKind.Identity);
                for (int i = 0; i < original.Length; ++i) Assert.That(identity[i].r,Is.EqualTo(original[i].r+original[i].g).Within(.006f));
            }
            actor.SetActive(false); var cleared = Query(HoACQueryKind.Semantic);
            foreach (var pixel in cleared) Assert.That(pixel.r,Is.LessThan(.001f),"Removed outline cannot retain old ownership");
        }

        [Test]
        public void AcColorOverviewCompositesEveryRankWithoutRenormalizingCoverage()
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()));
            SetPipeline(rd); Render(); // Bind the shared lane SRV as well as the OB placeholder SRVs.
            var identities = new List<float>();
            foreach (var color in new[] { Color.red, Color.green, Color.blue, new Color(1, 1, 0) })
            {
                var surface = GameObject("Rank " + identities.Count);
                surface.AddComponent<MeshRenderer>();
                var mask = surface.AddComponent<HoObjectBufferGroup>();
                mask.surfaceDebugColor = color;
                mask.Apply();
                identities.Add(mask.groupId / 255f);
            }
            var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/AttributeComposite/DebugView")));
            var id0 = Solid(new Color(identities[0], 0, identities[1], 0));
            var id1 = Solid(new Color(identities[2], 0, identities[3], 0));
            void AssertBlend(Color coverage, Color expected)
            {
                using (var cmd = new CommandBuffer())
                {
                    cmd.SetRenderTarget(output); cmd.SetViewport(new Rect(0,0,Width,Height));
                    cmd.SetGlobalVector("_BlitScaleBias",new Vector4(1,1,0,0));
                    cmd.SetGlobalFloat("_HoACDebugMode",19); cmd.SetGlobalFloat("_HoACDebugCategory",0); cmd.SetGlobalFloat("_HoACDebugFocus",0);
                    cmd.SetGlobalFloat("_HoACInputsPublished",1); cmd.SetGlobalVector("_HoACInputFlags",new Vector4(1,0,0,0));
                    cmd.SetGlobalFloat("_HoACActive",0); // Identity overview works without the semantic RTs.
                    cmd.SetGlobalTexture("_HoObjectBufferId0Texture",id0); cmd.SetGlobalTexture("_HoObjectBufferId1Texture",id1);
                    cmd.SetGlobalTexture("_HoObjectBufferCoverageTexture",Solid(coverage));
                    cmd.DrawProcedural(Matrix4x4.identity,material,0,MeshTopology.Triangles,3); Graphics.ExecuteCommandBuffer(cmd);
                }
                foreach (var pixel in Read())
                {
                    Assert.That(pixel.r,Is.EqualTo(expected.r).Within(.002f)); Assert.That(pixel.g,Is.EqualTo(expected.g).Within(.002f));
                    Assert.That(pixel.b,Is.EqualTo(expected.b).Within(.002f));
                }
            }
            AssertBlend(new Color(.1f,.2f,.3f,.4f),new Color(.5f,.6f,.3f));
            AssertBlend(new Color(.25f,.25f,0,0),new Color(.2625f,.2625f,.0125f));
            Assert.That(ShaderUtil.ShaderHasError(material.shader),Is.False);
        }

        [TestCase(false,1), TestCase(true,1), TestCase(false,4), TestCase(true,4)]
        public void AcColorOverviewAndNamedMaskUseVisualOwnership(bool compatibility, int samples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var ob = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()); ob.Settings.useFallbackMaterial = false;
            rd.rendererFeatures.Add(ob);
            AddGeometryBufferWithSurface(rd);
            SetPipeline(rd,samples); SetCompatibilityMode(compatibility);
            output.Release(); output.antiAliasing = samples; output.Create();
            var group = GameObject("AC color group").AddComponent<HoObjectBufferGroup>();
            var actors = new Renderer[2];
            for (int j = 0; j < 2; j++)
            {
                var go = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Quad)); go.layer = TestLayer;
                SceneManager.MoveGameObjectToScene(go,testScene); go.transform.localScale = Vector3.one * 4;
                actors[j] = go.GetComponent<Renderer>();
                var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineHandoffSubject"))); material.enableInstancing = true;
                material.SetVector("_TestBand", new Vector4(j * 64, (j+1)*64,0,0)); actors[j].sharedMaterial = material;
                go.name = j == 0 ? "Lower" : "Upper";
                RegionFixture.Add(group, new RegionFixture { name=j==0 ? "Lower" : "Upper",displayColor=j==0 ? Color.red : Color.green,
                    roles=RegionFixtureRole.Subject | (j==0 ? RegionFixtureRole.Face : RegionFixtureRole.Eye),renderers=new Object[]{actors[j]} });
            }
            group.selections.Add(new HoObjectBufferSelectionEntry { name="Lower selection",sharedName="Lower selection",displayColor=Color.red,renderers=new Object[]{actors[0]} });
            group.selections.Add(new HoObjectBufferSelectionEntry { name="Both selection",sharedName="Both selection",displayColor=Color.blue,renderers=new Object[]{actors[0],actors[1]} });
            group.Apply();
            var volume = GameObject("Color overview volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var regionMask = profile.Add<HoObjectBufferVolume>(true);
            var original = Render();
            regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.ColorOverview);
            void AssertColors(Color[] pixels, Color lower, Color upper, string context)
            {
                for (int i = 0; i < pixels.Length; i++)
                {
                    float coverage = original[i].r + original[i].g;
                    Color expected = (i / Width < 64 ? lower : upper) * coverage + new Color(.025f,.025f,.025f) * (1-coverage);
                    Assert.That(pixels[i].r,Is.EqualTo(expected.r).Within(.007f),context + " red " + i);
                    Assert.That(pixels[i].g,Is.EqualTo(expected.g).Within(.007f),context + " green " + i);
                    Assert.That(pixels[i].b,Is.EqualTo(expected.b).Within(.007f),context + " blue " + i);
                }
            }
            regionMask.maskDebugCategory.Override(HoACDebugCategory.Parts); AssertColors(Render(),Color.green,Color.green,"Registered surfaces, ranked coverage and outlines");
            var entries = HoACDebugCatalog.GetEntries(HoACDebugCategory.Parts);
            Assert.That(entries.Count,Is.EqualTo(2),"Selection aliases must not duplicate the name legend");
            foreach (var entry in entries) if (entry.Label.EndsWith(" · Lower",StringComparison.Ordinal)) regionMask.maskDebugTarget.Override(entry.Key);
            var focus = Render();
            Assert.That(focus[30+Width*32].g,Is.GreaterThan(.9f));
            Assert.That(focus[30+Width*96].g,Is.LessThan(.2f),"Nonselected parts dim in the overview");
            regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.MaskPreview); var mask = Render();
            for (int i = 0; i < mask.Length; i++) Assert.That(mask[i].r,Is.EqualTo(i / Width < 64 ? original[i].r+original[i].g : 0).Within(.007f));
            regionMask.maskDebugTarget.Override(string.Empty); regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.ColorOverview);
            regionMask.maskDebugCategory.Override(HoACDebugCategory.IdentityGroups); var groupColor = HoACDebugCatalog.GroupColor((uint)group.groupId);
            AssertColors(Render(),groupColor,groupColor,"Identity group");
            var roleTint = new Color(.2f, .6f, 1);
            var lowerTint = (Color.red * 2 + roleTint * 2 + Color.blue) / 5;
            var upperTint = (Color.green + roleTint * 2 + Color.blue) / 4;
            regionMask.maskDebugCategory.Override(HoACDebugCategory.SelectionGroups);
            AssertColors(Render(), lowerTint, upperTint, "Overlapping named selections, one contribution per declaration");
            regionMask.maskDebugTarget.Override("Lower selection"); regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.MaskPreview); mask = Render();
            for (int i = 0; i < mask.Length; i++) Assert.That(mask[i].r,Is.EqualTo(i / Width < 64 ? original[i].r+original[i].g : 0).Within(.007f));
            regionMask.maskDebugTarget.Override(string.Empty); regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.ColorOverview); regionMask.maskDebugCategory.Override(HoACDebugCategory.Semantics);
            AssertColors(Render(),new Color(1,.86f,.725f),new Color(.675f,.975f,.975f),"Composed semantics, no doubled AA edge");
            regionMask.maskDebugTarget.Override("Face"); regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.MaskPreview); mask = Render();
            for (int i = 0; i < mask.Length; i++) Assert.That(mask[i].r,Is.EqualTo(i / Width < 64 ? original[i].r+original[i].g : 0).Within(.007f));
            regionMask.maskDebugCategory.Override(HoACDebugCategory.SelectionGroups); regionMask.maskDebugTarget.Override("Deleted selection");
            foreach (var pixel in Render()) Assert.That(pixel.r,Is.EqualTo(.35f).Within(.002f),"Missing target stays visibly invalid");
            regionMask.maskDebugTarget.Override(string.Empty); regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.ColorOverview);
            group.selections.Clear(); group.Apply();
            AssertColors(Render(),new Color(.025f,.025f,.025f),new Color(.025f,.025f,.025f),"Removed selections clear their colors");
        }

        [TestCase(false,1), TestCase(true,1), TestCase(false,4), TestCase(true,4)]
        public void SelectionGroupDebugShowsOnlyMembersAndRefreshesAfterRemoval(bool compatibility, int samples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>()));
            var ob = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()); ob.Settings.useFallbackMaterial = false;
            rd.rendererFeatures.Add(ob);
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd,samples); SetCompatibilityMode(compatibility);
            var group = GameObject("Selection GPU group").AddComponent<HoObjectBufferGroup>();
            var actors = new Renderer[2];
            for (int j = 0; j < 2; j++)
            {
                var go = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Quad)); go.layer = TestLayer;
                SceneManager.MoveGameObjectToScene(go,testScene); go.transform.localScale = Vector3.one * 4;
                actors[j] = go.GetComponent<Renderer>();
                var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineHandoffSubject"))); material.enableInstancing = true;
                material.SetVector("_TestBand", new Vector4(j * 64, (j+1)*64,0,0)); actors[j].sharedMaterial = material;
            }

            group.useExplicitSurfaceScope = true;
            group.surfaceScope = actors;
            var selection = new HoObjectBufferSelectionEntry
            {
                name = "GPU selection", localId = "gpu-selection", sharedName = "GPU selection",
                renderers = new Object[] { actors[0] }
            };
            group.selections.Add(selection); group.Apply();
            var volume = GameObject("Selection debug volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { effect=ScreenProcessEffect.DepthOfField,intensity=0,debugMask=true,
                maskSource=HoACQueryKind.SelectionGroup,maskSemanticName=selection.name };
            stack.layers.Override(new List<ScreenProcessLayer>{layer});
            var original = Render(); layer.intensity = 1; var mask = Render();
            for (int i = 0; i < mask.Length; i++)
                Assert.That(mask[i].r,Is.EqualTo(i / Width < 64 ? original[i].r + original[i].g : 0).Within(.006f),"Only lower-band member (including outline) pixel " + i);
            var regionMask = profile.Add<HoObjectBufferVolume>(true);
            regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.SelectionGroupCoverage); regionMask.maskDebugSelectionName.Override(selection.name);
            var debug = Render();
            for (int i = 0; i < debug.Length; i++) Assert.That(debug[i].r,Is.EqualTo(mask[i].r).Within(.006f),"Explicit selection debug pixel " + i);
            selection.renderers = new Object[]{actors[1]}; group.Apply();
            var changed = Render();
            for (int i = 0; i < changed.Length; i++)
                Assert.That(changed[i].r,Is.EqualTo(i / Width >= 64 ? original[i].r + original[i].g : 0).Within(.006f),"Selection edited pixel " + i);
            regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.IdentityGroupCoverage); regionMask.maskDebugGroupId.Override(group.groupId);
            var identity = Render();
            for (int i = 0; i < identity.Length; i++) Assert.That(identity[i].r,Is.EqualTo(original[i].r+original[i].g).Within(.006f),"Identity debug still includes both members pixel " + i);
            regionMask.maskDebugMode.Override(HoAttributeCompositeDebugMode.Off); layer.maskSemanticName = "Deleted selection"; layer.invertMask = true;
            foreach (var pixel in Render()) Assert.That(pixel.r,Is.LessThan(.001f),"Unresolved inverted group must fail closed");
            layer.maskSemanticName = selection.sharedName;
            regionMask.enable.Override(false);
            foreach (var pixel in Render()) Assert.That(pixel.r, Is.LessThan(.001f), "Queries must fail closed when Region Mask is disabled");
            regionMask.enable.Override(true);
            layer.invertMask = false;
            var republished = Render();
            for (int i = 0; i < republished.Length; i++)
                Assert.That(republished[i].r, Is.EqualTo(changed[i].r).Within(.006f), "Re-enabling Region Mask rebuilds the camera's publication");
        }

        [TestCase(250, 250, 0.25f)]
        [TestCase(254, 250, 1f)]
        [TestCase(254, 255, 0.25f)]
        [TestCase(-1, 250, 1f)]
        public void RegionMaskPublishesScreenQueriesAfterAvailableSurfaceInputs(int surfaceEvent, int maskEvent, float expectedQualified)
        {
            SetCompatibilityMode(false);
            var renderer = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var geometry = Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>());
            var regionMask = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>());
            regionMask.Settings.useFallbackMaterial = false;
            regionMask.MaskSettings.passEvent = (RenderPassEvent)maskEvent;
            int effectiveMaskEvent = Mathf.Max(maskEvent, (int)RenderPassEvent.BeforeRenderingOpaques + 1);
            var beforeMask = Keep(ScriptableObject.CreateInstance<RegionMaskScheduleProbe>());
            beforeMask.Event = (RenderPassEvent)(effectiveMaskEvent - 1);
            var afterMask = Keep(ScriptableObject.CreateInstance<RegionMaskScheduleProbe>());
            afterMask.Event = (RenderPassEvent)effectiveMaskEvent;
            renderer.rendererFeatures.Add(regionMask);
            if (surfaceEvent >= 0)
            {
                geometry.SurfaceSettings.enabled = true;
                geometry.SurfaceSettings.passEvent = (RenderPassEvent)surfaceEvent;
                geometry.SurfaceSettings.enableCorrelatedSemantics = false;
            }
            renderer.rendererFeatures.Add(geometry);
            renderer.rendererFeatures.Add(beforeMask);
            renderer.rendererFeatures.Add(afterMask);
            renderer.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(renderer);

            var subject = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Quad));
            subject.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(subject, testScene);
            subject.transform.localScale = Vector3.one * 4f;
            var surfaceRenderer = subject.GetComponent<Renderer>();
            var material = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineHandoffSubject")));
            material.enableInstancing = true;
            material.SetFloat("_HoSemanticWeight", 0.25f);
            surfaceRenderer.sharedMaterial = material;
            var group = subject.AddComponent<HoObjectBufferGroup>();
            RegionFixture.Add(group, new RegionFixture
            {
                name = "Face", roles = RegionFixtureRole.Face, renderers = new Object[] { surfaceRenderer }
            });
            const string sharedSelection = "Region mask schedule witness";
            group.selections.Add(new HoObjectBufferSelectionEntry
            {
                name = sharedSelection, sharedName = sharedSelection, renderers = new Object[] { surfaceRenderer }
            });
            group.Apply();

            var volume = GameObject("Region mask schedule volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Keep(ScriptableObject.CreateInstance<VolumeProfile>());
            var stack = volume.sharedProfile.Add<ScreenProcessStackVolume>(true);
            stack.Enable.Override(true);
            var layer = new ScreenProcessLayer
            {
                effect = ScreenProcessEffect.DepthOfField, intensity = 1f, debugMask = true,
                maskSource = HoACQueryKind.SelectionGroup, maskSemanticName = sharedSelection, maskMaterialSemanticName = "Face"
            };
            stack.layers.Override(new List<ScreenProcessLayer> { layer });

            int sample = 48 + Width * (Height / 2);
            Assert.That(Render()[sample].r, Is.EqualTo(1f).Within(.006f), "The named region must read rendered identity coverage.");
            layer.maskSource = HoACQueryKind.SelectionWithMaterial;
            Assert.That(Render()[sample].r, Is.EqualTo(expectedQualified).Within(.006f), "The qualifier uses a matching surface when available and otherwise keeps object coverage.");
            Assert.That(HoAttributeCompositeProductionDiagnostics.LastSnapshot.NumericSurfaceTextures, Is.Zero,
                "A named mask with a material qualifier uses the semantic draws without the numeric surface pass.");
            Assert.That(beforeMask.Ran && afterMask.Ran, Is.True, "Both checkpoints must record for this camera.");
            Assert.That(beforeMask.Published, Is.False, "The late screen publication must follow the earlier render event.");
            Assert.That(afterMask.Published, Is.True, "A later feature at the same event must see the Region Mask publication.");

            if (expectedQualified < 1f)
            {
                var surfaces = volume.sharedProfile.Add<HoSurfaceBufferVolume>(false);
                surfaces.enable.Override(false);
                Assert.That(Render()[sample].r, Is.EqualTo(expectedQualified).Within(.006f),
                    "Disabling the surface debug override must preserve the material qualifier.");
                Assert.That(geometry.Settings.enabled && geometry.SurfaceSettings.enabled, Is.True,
                    "A Volume override must preserve authored GBuffer settings.");
                geometry.SurfaceSettings.enabled = false;
                Assert.That(Render()[sample].r, Is.EqualTo(1f).Within(.006f),
                    "Disabling the surface producer must preserve the Region Mask object fallback.");
                geometry.SurfaceSettings.enabled = true;
                Assert.That(Render()[sample].r, Is.EqualTo(expectedQualified).Within(.006f),
                    "Re-enabling the producer must restore the material qualifier.");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MaterialSurfaceProductionFollowsEachCameraDemand(bool compatibility)
        {
            SetCompatibilityMode(compatibility);
            var renderer = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var mask = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>());
            var geometry = Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>());
            var consumer = Keep(ScriptableObject.CreateInstance<MaterialSurfaceDemandProbe>());
            var atlas = Keep(ScriptableObject.CreateInstance<MaterialSurfaceDemandProbe>());
            geometry.SurfaceSettings.enabled = true;
            renderer.rendererFeatures.Add(mask);
            renderer.rendererFeatures.Add(geometry);
            renderer.rendererFeatures.Add(consumer);
            renderer.rendererFeatures.Add(atlas);
            renderer.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(renderer);

            var idleCamera = GameObject("Camera without material surface demand").AddComponent<Camera>();
            idleCamera.enabled = false;
            idleCamera.scene = testScene;
            idleCamera.cullingMask = camera.cullingMask;
            idleCamera.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
            consumer.RequestCamera = camera;

            void Check(Camera view, bool expected)
            {
                VolumeManager.instance.Update(view.transform, 1 << TestLayer);
                RenderPipeline.SubmitRenderRequest(view, new UniversalRenderPipeline.StandardRequest { destination = output });
                var production = HoAttributeCompositeProductionDiagnostics.LastSnapshot;
                Assert.That(production?.Demand.CameraId, Is.EqualTo(view.GetInstanceID()));
                Assert.That(production.NumericSurfaceTextures, Is.EqualTo(expected ? 6 : 0));
                if (compatibility && !expected)
                    Assert.That(Shader.GetGlobalTexture("_HoSurfaceBufferColorTexture"), Is.SameAs(Texture2D.blackTexture));
            }

            Check(idleCamera, false);
            // The consumer is after the producer in the renderer's AddRenderPasses order.
            consumer.Resources = HoACDemandResources.MaterialSurface;
            Check(camera, true);
            Check(idleCamera, false);
            consumer.Resources = HoACDemandResources.None;
            Check(camera, false);
            var volume = GameObject("RT lighting without a product").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Keep(ScriptableObject.CreateInstance<VolumeProfile>());
            var screenProcess = volume.sharedProfile.Add<ScreenProcessStackVolume>(true);
            screenProcess.Enable.Override(true);
            screenProcess.layers.Override(new List<ScreenProcessLayer>
            {
                new ScreenProcessLayer { effect = ScreenProcessEffect.RTDI, intensity = 1f }
            });
            Check(camera, false);
            geometry.SurfaceSettings.alwaysProduce = true;
            Check(idleCamera, true);
            geometry.SurfaceSettings.alwaysProduce = false;

            consumer.Resources = HoACDemandResources.CharacterScreenShadow;
            Check(camera, false);
            atlas.Resources = HoACDemandResources.CharacterShadowAtlas;
            atlas.RequestCamera = idleCamera;
            Check(idleCamera, false);
            atlas.RequestCamera = camera;
            Check(camera, true);
        }

        [Category("MaterialPackageIntegration")]
        [TestCase("Cloth",false,1), TestCase("Cloth",true,1), TestCase("Cloth",false,4), TestCase("Cloth",true,4)]
        [TestCase("Hair",false,1), TestCase("Hair",true,1), TestCase("Hair",false,4), TestCase("Hair",true,4)]
        public void SpecializedOutlineRetainsItsRendererOwnerDuringCameraMotion(string family, bool compatibility, int samples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()));
            AddGeometryBufferWithSurface(rd);
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd,samples); SetCompatibilityMode(compatibility);
            output.Release(); output.antiAliasing = samples; output.Create();
            var actor = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Sphere)); actor.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(actor,testScene); actor.transform.localScale = Vector3.one * 1.25f;
            var material = SpecializedOutline(family, 2, Color.black);
            actor.GetComponent<Renderer>().sharedMaterial = material;
            var group = actor.AddComponent<HoObjectBufferGroup>(); RegionFixture.Add(group, new RegionFixture {
                name="Face",roles=RegionFixtureRole.Subject | RegionFixtureRole.Face,
                renderers=new Object[]{actor.GetComponent<Renderer>()} });
            group.selections.Add(new HoObjectBufferSelectionEntry { name="Native selection",sharedName="Native selection",renderers=new Object[]{actor} }); group.Apply();
            var volume = GameObject("Native owner volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { name="Native outline owner",effect=ScreenProcessEffect.DepthOfField,intensity=1,
                debugMask=true,maskSource=HoACQueryKind.Group,maskId=group.groupId };
            stack.layers.Override(new List<ScreenProcessLayer>{layer});
            for (int frame = 0; frame < 4; ++frame)
            {
                camera.transform.position = new Vector3((frame-1.5f)*.13f,0,-5);
                layer.maskSource = HoACQueryKind.Outline; layer.maskDomain = HoACMaskDomain.Screen; var shell = Render();
                layer.maskSource = HoACQueryKind.Group; layer.maskDomain = HoACMaskDomain.Outline; var owner = Render();
                layer.maskSource = HoACQueryKind.Semantic; layer.maskSemanticName = "Face"; var semantic = Render();
                layer.maskSource = HoACQueryKind.SelectionGroup; layer.maskSemanticName = "Native selection"; var selected = Render();
                int shellPixels = 0;
                for (int i = 0; i < shell.Length; ++i)
                {
                    if (shell[i].r < .99f) continue; // Full shell pixels have an unambiguous forward owner.
                    shellPixels++;
                    Assert.That(owner[i].r,Is.GreaterThan(.99f),"Native outline loses owner frame=" + frame + " pixel=" + i);
                    Assert.That(semantic[i].r,Is.GreaterThan(.99f),"Native outline loses Face semantics frame=" + frame + " pixel=" + i);
                    Assert.That(selected[i].r,Is.GreaterThan(.99f),"Native outline loses custom selection frame=" + frame + " pixel=" + i);
                }
                Assert.That(shellPixels,Is.GreaterThan(8),"Native writer fixture must have a visible expanded outline");
                Assert.That(ShaderUtil.ShaderHasError(material.shader),Is.False,"Dedicated outline writer failed to compile");
            }
            material.SetTexture("_HoSemanticMask",Solid(new Color(.75f,0,0,1))); SyncSpecialized(material);
            layer.maskSource = HoACQueryKind.Outline; var weightedShell = Render();
            layer.maskSource = HoACQueryKind.Semantic; layer.maskSemanticName = "Face"; var weightedSemantic = Render();
            layer.maskSource = HoACQueryKind.SelectionWithMaterial;
            layer.maskSemanticName = "Native selection";
            layer.maskMaterialSemanticName = "Face";
            var weightedSelection = Render();
            for (int i = 0; i < weightedShell.Length; ++i)
                if (weightedShell[i].r > .99f)
                {
                    Assert.That(weightedSemantic[i].r, Is.EqualTo(.75f).Within(.006f), "Native shell inherits the material mask");
                    Assert.That(weightedSelection[i].r, Is.EqualTo(weightedSemantic[i].r).Within(.006f), "Named selection preserves the material restriction");
                }
        }

        [TestCase(false), TestCase(true)]
        [Category("MaterialPackageIntegration")]
        public void OverlappingNativeOutlinesInheritTheForwardVisibleCharacter(bool compatibility)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()));
            AddGeometryBufferWithSurface(rd);
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd); SetCompatibilityMode(compatibility);
            HoObjectBufferGroup Actor(string name, string family, Vector3 position, Color color, RegionFixtureRole tags)
            {
                var actor = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Sphere)); actor.layer = TestLayer;
                SceneManager.MoveGameObjectToScene(actor,testScene); actor.transform.position = position; actor.transform.localScale = Vector3.one * 1.2f;
                var material = SpecializedOutline(family, 3, color);
                actor.GetComponent<Renderer>().sharedMaterial = material;
                var group = actor.AddComponent<HoObjectBufferGroup>(); RegionFixture.Add(group, new RegionFixture {
                    name=name,roles=tags | RegionFixtureRole.Subject,renderers=new Object[]{actor.GetComponent<Renderer>()} }); group.Apply(); return group;
            }
            var face = Actor("Face","Cloth",new Vector3(-.2f,0,.15f),Color.red,RegionFixtureRole.Face);
            var hair = Actor("Hair","Hair",new Vector3(.2f,.13f,0),Color.blue,RegionFixtureRole.FrontHair);
            var volume = GameObject("Cross-owner volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { name="Cross-owner",effect=ScreenProcessEffect.DepthOfField,intensity=0 };
            stack.layers.Override(new List<ScreenProcessLayer>{layer}); var forward = Render();
            layer.intensity = 1; layer.debugMask = true; layer.maskSource = HoACQueryKind.Outline; var shell = Render();
            layer.maskSource = HoACQueryKind.Group; layer.maskId = face.groupId; var faceMask = Render();
            layer.maskId = hair.groupId; var hairMask = Render();
            int facePixels = 0, hairPixels = 0;
            for (int i = 0; i < forward.Length; ++i)
            {
                if (shell[i].r < .99f) continue;
                bool red = forward[i].r > .98f && forward[i].g < .01f && forward[i].b < .01f;
                bool blue = forward[i].b > .98f && forward[i].g < .01f && forward[i].r < .01f;
                if (!red && !blue) continue;
                if (red) facePixels++; else hairPixels++;
                Assert.That(faceMask[i].r,Is.EqualTo(red ? 1 : 0).Within(.006f),"Forward-visible Face outline owner pixel " + i);
                Assert.That(hairMask[i].r,Is.EqualTo(blue ? 1 : 0).Within(.006f),"Forward-visible Hair outline owner pixel " + i);
            }
            Assert.That(facePixels,Is.GreaterThan(8)); Assert.That(hairPixels,Is.GreaterThan(8));
        }

        [Category("MaterialPackageIntegration")]
        [TestCase("Cloth",false,1), TestCase("Cloth",true,1), TestCase("Cloth",false,4), TestCase("Cloth",true,4)]
        [TestCase("Hair",false,1), TestCase("Hair",true,1), TestCase("Hair",false,4), TestCase("Hair",true,4)]
        public void MovingStencilCharacterCannotLeaveAnyAcMaskOutsideCurrentForwardSilhouette(string family, bool compatibility, int samples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>()));
            AddGeometryBufferWithSurface(rd);
            rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd,samples); SetCompatibilityMode(compatibility);
            output.Release(); output.antiAliasing = samples; output.Create();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.blue;
            var actor = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Sphere)); actor.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(actor,testScene); actor.transform.localScale = Vector3.one;
            var material = SpecializedOutline(family, 3, Color.red);
            material.SetColor("_BaseColor",Color.green);
            Assert.That(material.HasProperty("_StencilRef"),Is.True,"Dedicated material must expose its reviewed stencil contract.");
            material.SetFloat("_StencilRef",42); material.SetFloat("_StencilComp",(float)CompareFunction.GreaterEqual);
            material.SetFloat("_StencilPass",(float)StencilOp.Zero);
            SyncSpecialized(material);
            var keyLight = GameObject("Stencil oracle light").AddComponent<Light>();
            keyLight.type = LightType.Directional; keyLight.color = Color.white; keyLight.intensity = 1;
            keyLight.shadows = LightShadows.None; keyLight.cullingMask = 1 << TestLayer;
            actor.GetComponent<Renderer>().sharedMaterial = material;
            var group = actor.AddComponent<HoObjectBufferGroup>(); RegionFixture.Add(group, new RegionFixture {
                name="Face",roles=RegionFixtureRole.Subject | RegionFixtureRole.Face,renderers=new Object[]{actor.GetComponent<Renderer>()} }); group.Apply();
            var volume = GameObject("Stencil motion volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { name="Stencil motion",effect=ScreenProcessEffect.DepthOfField,intensity=0,maskSemanticName="Face",maskId=group.groupId };
            stack.layers.Override(new List<ScreenProcessLayer>{layer});
            for (int frame = 0; frame < 10; ++frame)
            {
                actor.transform.position = new Vector3(frame%2 == 0 ? -.6f : .6f,(frame%3-1)*.15f,0);
                camera.transform.position = new Vector3((frame%4-1.5f)*.15f,0,-5);
                layer.debugMask = false; layer.intensity = 0; var color = Render();
                int visible = 0; foreach (var p in color) if (p.r+p.g > .1f) visible++;
                Assert.That(visible,Is.GreaterThan(500),"Forward silhouette oracle must contain the actor");
                foreach (var kind in new[]{HoACQueryKind.TotalCoverage,HoACQueryKind.Group,HoACQueryKind.Semantic})
                {
                    layer.intensity = 1; layer.debugMask = true; layer.maskSource = kind; var mask = Render();
                    int ghosts = 0;
                    // OB has independent 4x AA while the camera may be 1x, and its visible shell
                    // adds a narrow border. Reject history outside that CURRENT border, rather than
                    // mislabelling a legitimate shell/AA edge as a temporal trail.
                    for (int y = 0; y < Height; ++y) for (int x = 0; x < Width; ++x)
                    {
                        int i = x + Width*y; if (mask[i].r <= .01f) continue;
                        bool current = false;
                        for (int dy = -5; dy <= 5 && !current; ++dy) for (int dx = -5; dx <= 5; ++dx)
                        {
                            int sx = Mathf.Clamp(x+dx,0,Width-1), sy = Mathf.Clamp(y+dy,0,Height-1);
                            if (color[sx+Width*sy].r+color[sx+Width*sy].g > .1f) { current = true; break; }
                        }
                        if (!current) ghosts++;
                    }
                    Assert.That(ghosts,Is.Zero,"Outside current forward silhouette: frame=" + frame + " query=" + kind);
                }
            }
        }

        [TestCase(false,1), TestCase(true,1), TestCase(false,2), TestCase(true,2), TestCase(false,4), TestCase(true,4)]
        public void RealPipelineTransfersOutlineAndProtectsItsColor(bool compatibility, int samples)
        {
            var rd = Keep(ScriptableObject.CreateInstance<UniversalRendererData>());
            var gb = Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>());
            var regionMask = Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>());
            rd.rendererFeatures.Add(gb); rd.rendererFeatures.Add(regionMask); rd.rendererFeatures.Add(Keep(ScriptableObject.CreateInstance<ScreenProcessRendererFeature>()));
            SetPipeline(rd,samples); SetCompatibilityMode(compatibility);
            output.Release(); output.antiAliasing = samples; output.Create();
            var actor = Keep(UnityEngine.GameObject.CreatePrimitive(PrimitiveType.Quad)); actor.layer = TestLayer;
            SceneManager.MoveGameObjectToScene(actor,testScene); actor.transform.localScale = Vector3.one * 4;
            actor.GetComponent<Renderer>().sharedMaterial = Keep(new Material(Shader.Find("Hidden/lilToon/URP/Tests/OutlineHandoffSubject")));
            var volume = GameObject("SP regression volume").AddComponent<Volume>(); volume.isGlobal = true;
            var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); volume.sharedProfile = profile;
            var stack = profile.Add<ScreenProcessStackVolume>(true); stack.Enable.Override(true);
            var layer = new ScreenProcessLayer { name="Outline regression",effect=ScreenProcessEffect.DepthOfField,intensity=0,
                parameters0=new Vector4(1,3,50,5.6f),parameters1=new Vector4(4,18,18,1),parameters2=new Vector4(7,1,0,0),parameters3=Vector4.one };
            stack.layers.Override(new List<ScreenProcessLayer>{layer});
            var baseline = Render(); layer.intensity = 1; var dof = Render(); AssertNoLeak(baseline,dof);
            Assert.That(ScreenProcessRuntimeDiagnostics.CurrentSnapshot.RequiresOutlineDepth,Is.True);
            Assert.That(ScreenProcessRuntimeDiagnostics.CurrentSnapshot.OutlineDepthAvailable,Is.True);
            layer.debugMask = true; layer.maskSource = HoACQueryKind.Outline; var mask = Render();
            int shellCount = 0;
            for (int i = 0; i < mask.Length; ++i)
            {
                Assert.That(mask[i].r,Is.EqualTo(baseline[i].r).Within(LeakTolerance),"AC outline handoff pixel " + i);
                if (mask[i].r > .5f) shellCount++;
            }
            Assert.That(shellCount,Is.GreaterThan(200),"Fixture must contain a visible outline");
            layer.debugMask = false; regionMask.SetActive(false); var noRegionMask = Render();
            for (int i = 0; i < dof.Length; ++i) Assert.That(noRegionMask[i].r,Is.EqualTo(dof[i].r).Within(LeakTolerance));
            gb.SetActive(false); layer.parameters0 = new Vector4(1,5,50,5.6f);
            var fallback = Render(); // The real quad is at eye depth 5, even though the fixture's GB encoded 3/40.
            for (int i = 0; i < fallback.Length; ++i)
                Assert.That(fallback[i].r,Is.EqualTo(baseline[i].r).Within(.001f),"Focused orthographic camera-depth fallback pixel " + i);
            layer.effect = ScreenProcessEffect.DepthFog;
            layer.parameters0 = new Vector4(1,0,0,10); layer.parameters1 = new Vector4(1,1,0,0);
            layer.parameters2 = Vector4.zero; layer.color = Color.red; var fog = Render();
            Assert.That(fog[Width/2 + Width*10].r,Is.EqualTo(.5f).Within(.005f),"Actual orthographic depth-fog fallback uses the camera's eye depth 5");
            Assert.That(ScreenProcessRuntimeDiagnostics.CurrentSnapshot.RequiresNormalDepth,Is.True,"DepthFog must declare its desired GB input in diagnostics");
        }
    }

    internal sealed class MaterialSurfaceDemandProbe : ScriptableRendererFeature
    {
        public Camera RequestCamera;
        public HoACDemandResources Resources;

        public override void Create() { }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera view = renderingData.cameraData.camera;
            if (view == RequestCamera && Resources != HoACDemandResources.None)
                HoAttributeCompositeConsumerRegistry.DeclareForCamera(view, this, "Material surface test", queries: null, resources: Resources);
        }
    }

    internal sealed class RegionMaskScheduleProbe : ScriptableRendererFeature
    {
        public RenderPassEvent Event;
        public bool Ran { get; private set; }
        public bool Published { get; private set; }
        private WitnessPass pass;

        public override void Create() => pass = new WitnessPass(this);

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Ran = Published = false;
            pass.renderPassEvent = Event;
            renderer.EnqueuePass(pass);
        }

        private sealed class WitnessPass : ScriptableRenderPass
        {
            private readonly RegionMaskScheduleProbe owner;
            public WitnessPass(RegionMaskScheduleProbe owner) => this.owner = owner;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var demand = HoAttributeCompositeConsumerRegistry.Freeze(frameData.Get<UniversalCameraData>().camera);
                var publication = HoAttributeCompositeProductionDiagnostics.LastSnapshot;
                owner.Ran = true;
                owner.Published = demand != null && publication?.Demand?.RenderSequence == demand.RenderSequence;
            }
        }
    }
}
