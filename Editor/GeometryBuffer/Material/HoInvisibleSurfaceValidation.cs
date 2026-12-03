#pragma warning disable CS0618,CS0672
using System;
using System.Collections.Generic;
using System.IO;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace lilToon.URP.Extensions.Editor.SurfaceBuffer
{
    public static class HoInvisibleSurfaceValidation
    {
        [Serializable]private sealed class Case {public string name;public Color[] outputs;}
        [Serializable]private sealed class Report {public bool pass;public int checks,actualObjectSamples;public List<Case> cases=new();}
        private static readonly List<Object> owned=new();
        public static void Run()
        {
            var project = Directory.GetParent(Application.dataPath).FullName;
            var explicitProject = Environment.GetEnvironmentVariable("HO_INVISIBLE_SURFACE_TEST_PROJECT");
            var pathComparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            bool exactProject = !string.IsNullOrWhiteSpace(explicitProject) &&
                string.Equals(project, Path.GetFullPath(explicitProject).TrimEnd('/', '\\'), pathComparison);
            if (!exactProject && !Application.dataPath.Replace('\\', '/').Contains("/.codex-research/"))
                throw new InvalidOperationException("Use an isolated project or set HO_INVISIBLE_SURFACE_TEST_PROJECT to its absolute path");
            int exit=0;HoInvisibleSurfaceProbe probe=null;var oldDefault=GraphicsSettings.defaultRenderPipeline;var oldQuality=QualitySettings.renderPipeline;bool oldAsync=ShaderUtil.allowAsyncCompilation;
            #if URP_COMPATIBILITY_MODE
            var graphSettings=GraphicsSettings.GetRenderPipelineSettings<RenderGraphSettings>();bool oldCompatibility=graphSettings.enableRenderCompatibilityMode;
            #endif
            try
            {
                ShaderUtil.allowAsyncCompilation=false;
                #if URP_COMPATIBILITY_MODE
                graphSettings.enableRenderCompatibilityMode=false;
                #endif
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var renderer=Keep(ScriptableObject.CreateInstance<UniversalRendererData>());probe=Keep(ScriptableObject.CreateInstance<HoInvisibleSurfaceProbe>());
                probe.material=Mat("Hidden/lilToon/URP/Validation/InvisibleSurface");
                for(int i=0;i<6;i++)probe.outputs[i]=RTHandles.Alloc(64,64,colorFormat:GraphicsFormat.R32G32B32A32_SFloat,name:"Invisible surface probe "+i);
                var gb=Keep(ScriptableObject.CreateInstance<HoGeometryBufferRendererFeature>());var ob=Keep(ScriptableObject.CreateInstance<HoObjectBufferRendererFeature>());
                ob.Settings.sampleCount=HoObjectBufferSampleCount.Four;
                gb.SurfaceSettings.enableCorrelatedSemantics = false;
                renderer.rendererFeatures.Add(probe);renderer.rendererFeatures.Add(ob);renderer.rendererFeatures.Add(gb);
                var pipeline=Keep(UniversalRenderPipelineAsset.Create(renderer));pipeline.msaaSampleCount=1;GraphicsSettings.defaultRenderPipeline=QualitySettings.renderPipeline=pipeline;
                var volume = Keep(new GameObject("Infrastructure alpha Volume")).AddComponent<Volume>();
                volume.isGlobal = true;
                volume.sharedProfile = Keep(ScriptableObject.CreateInstance<VolumeProfile>());
                var geometry = volume.sharedProfile.Add<HoSurfaceBufferVolume>();
                geometry.enable.Override(true);
                geometry.materialSurface.Override(true);
                volume.sharedProfile.Add<HoObjectBufferVolume>().enable.Override(true);
                var camera=Keep(new GameObject("Infrastructure alpha camera")).AddComponent<Camera>();camera.enabled=false;camera.orthographic=false;camera.fieldOfView=40;camera.aspect=1;
                camera.nearClipPlane=.1f;camera.farClipPlane=10;camera.transform.position=new Vector3(0,0,-3);camera.GetUniversalAdditionalCameraData().volumeLayerMask=-1;
                var target=Keep(new RenderTexture(64,64,24,RenderTextureFormat.ARGBHalf));target.Create();
                var back=Keep(GameObject.CreatePrimitive(PrimitiveType.Quad));back.transform.localScale=Vector3.one*3;
                var background=Cloth(Color.red,0);back.GetComponent<Renderer>().sharedMaterial=background;
                var front=Keep(GameObject.CreatePrimitive(PrimitiveType.Quad));front.transform.localScale=Vector3.one*2;front.transform.position=new Vector3(0,0,-1);
                var frontRenderer=front.GetComponent<Renderer>();
                var transparent=Cloth(Color.green,2);transparent.SetFloat("_Cutoff",.001f);frontRenderer.sharedMaterial=transparent;
                var group=Keep(new GameObject("Alpha test identity group")).AddComponent<HoObjectBufferGroup>();
                RegionFixture.Add(group, new RegionFixture{name="back",renderers=new Object[]{back.GetComponent<Renderer>()}});
                RegionFixture.Add(group, new RegionFixture{name="front",renderers=new Object[]{front.GetComponent<Renderer>()}});group.Apply();
                var pixels=Keep(new Texture2D(64,64,TextureFormat.RGBAFloat,false,true));var report=new Report();
                Color[] Capture(string name)
                {
                    for(int frame=0;frame<3;frame++){VolumeManager.instance.Update(camera.transform,-1);RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=target});}
                    var values=new Color[6];var previous=RenderTexture.active;
                    try{for(int i=0;i<6;i++){RenderTexture.active=probe.outputs[i].rt;pixels.ReadPixels(new Rect(0,0,64,64),0,0);pixels.Apply();values[i]=pixels.GetPixel(32,32);}}
                    finally{RenderTexture.active=previous;}
                    report.cases.Add(new Case{name=name,outputs=values});File.WriteAllText("invisible-surface-partial-rg.json",JsonUtility.ToJson(report,true));Debug.Log("[HoInvisibleSurface] "+name+" "+string.Join(" | ",Array.ConvertAll(values,x=>x.ToString("F6"))));return values;
                }
                void Check(bool value,string label){if(!value)throw new Exception(label);report.checks++;}
                float Delta(Color actual,Color expected)
                {float error=0;for(int k=0;k<4;k++)error=Mathf.Max(error,Mathf.Abs(actual[k]-expected[k]));return error;}
                void Same(Color[] actual,Color[] expected,string label)
                {for(int i=0;i<6;i++)Check(Delta(actual[i],expected[i])<.002f,label+" output="+i);}
                front.SetActive(false);var baseline=Capture("back-only");Check(Mathf.Abs(baseline[0].r-3)<.01f&&Mathf.Abs(baseline[0].g-3)<.01f,"GB/Region Mask background depth missing");Check(baseline[1].r>.9f&&baseline[1].g<.01f,"Background material colour missing");
                report.actualObjectSamples=HoObjectBufferPass.LastActualSamples;
                Check(report.actualObjectSamples>1,"Native transparent OB path requires actual MSAA, not opaque-only 1x fallback");
                Check(baseline[0].b>.5f&&baseline[0].a>.5f,"Material surface or Region Mask publication inactive");Check(baseline[3].r+baseline[3].g>0&&baseline[3].b+baseline[3].a>0,"Numeric/semantic owners not produced");
                front.SetActive(true);transparent.SetColor("_BaseColor",new Color(0,1,0,0));Same(Capture("transparent-zero"),baseline,"Zero alpha writes infrastructure");
                transparent.SetFloat("_Cutoff",0);Same(Capture("transparent-zero-cutoff-zero"),baseline,"Zero alpha with zero cutoff writes infrastructure");
                transparent.SetColor("_BaseColor",Color.green);var visible=Capture("transparent-visible");
                Check(Mathf.Abs(visible[0].r-2)<.01f&&Mathf.Abs(visible[0].g-2)<.01f,"Visible declared coverage lacks GB/Region Mask depth");
                Check(Delta(visible[2],baseline[2])>.001f,"OB identity control does not distinguish front/back");
                Check(Delta(visible[1],baseline[1])<.002f&&Delta(visible[3],baseline[3])<.002f&&Delta(visible[4],baseline[4])<.002f,
                    "Transparent coverage replaced opaque material or semantic data");
                var clear=Keep(new Texture2D(1,1,TextureFormat.RGBA32,false,true));clear.SetPixel(0,0,Color.clear);clear.Apply();transparent.SetTexture("_BaseMap",clear);
                Same(Capture("texture-alpha-zero"),baseline,"Texture opacity0 writes infrastructure");
                var cutout=Cloth(new Color(0,1,0,0),1);frontRenderer.sharedMaterial=cutout;
                Same(Capture("cutout-alpha-zero"),baseline,"Cutout opacity0 writes infrastructure");
                cutout.SetColor("_BaseColor",Color.green);var solid=Capture("cutout-visible");
                Check(Mathf.Abs(solid[0].r-2)<.01f&&solid[1].g>.9f&&solid[1].r<.01f,"Visible cutout lacks front depth and material colour");
                Check(Delta(solid[3],baseline[3])>.001f,"Visible cutout did not publish front owners");
                frontRenderer.sharedMaterial=Cloth(new Color(0,1,0,0),0);
                var opaqueZero=Capture("opaque-colour-alpha-zero");Check(Mathf.Abs(opaqueZero[0].r-2)<.01f&&opaqueZero[1].g>.9f,"Opaque colour alpha was incorrectly treated as transparency");
                report.pass=true;File.WriteAllText("invisible-surface-rg.json",JsonUtility.ToJson(report,true));Debug.Log("[HoInvisibleSurface] PASS "+report.checks+" checks");
            }
            catch(Exception error){Debug.LogException(error);exit=1;}
            finally
            {
                if(probe!=null)foreach(var output in probe.outputs)output?.Release();GraphicsSettings.defaultRenderPipeline=oldDefault;QualitySettings.renderPipeline=oldQuality;
                #if URP_COMPATIBILITY_MODE
                graphSettings.enableRenderCompatibilityMode=oldCompatibility;
                #endif
                ShaderUtil.allowAsyncCompilation=oldAsync;for(int i=owned.Count-1;i>=0;i--)if(owned[i]!=null)Object.DestroyImmediate(owned[i]);owned.Clear();
            }
            EditorApplication.Exit(exit);
        }
        private static T Keep<T>(T value)where T:Object{owned.Add(value);return value;}
        private static Material Mat(string name){var shader=Shader.Find(name);if(shader==null)throw new Exception("Missing shader "+name);return Keep(new Material(shader));}
        private static Material Cloth(Color color, int mode)
        {
            var material=Mat("Ho/Cloth/URP/Cloth");
            material.SetColor("_BaseColor",color);
            material.SetFloat("_SurfaceMode",mode);
            material.SetFloat("_Cull",0);
            if(mode==1)
            {
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue=(int)RenderQueue.AlphaTest;
            }
            if(mode==2)
            {
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetFloat("_TransparentHoCoverage",1);
                material.SetFloat("_ZWrite",0);
                material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                material.renderQueue=2460;
            }
            HoGeometryMaterialPasses.Synchronize(material);
            return material;
        }
    }
    [SupportedOnRenderer()]
    internal sealed class HoInvisibleSurfaceProbe:ScriptableRendererFeature
    {
        internal Material material;internal readonly RTHandle[] outputs=new RTHandle[6];private ProbePass pass;
        public override void Create(){pass=new ProbePass{owner=this};}
        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData data)
        {HoAttributeCompositeConsumerRegistry.DeclareForCamera(data.cameraData.camera,this,"Invisible surface validation",Array.Empty<HoACQueryDescriptor>(),null,HoACDemandResources.Geometry|HoACDemandResources.Identity|HoACDemandResources.Outline|HoACDemandResources.SurfaceAttributes|HoACDemandResources.SurfaceSemantic);renderer.EnqueuePass(pass);}
        protected override void Dispose(bool disposing){HoAttributeCompositeConsumerRegistry.Remove(this);}
        private sealed class ProbePass:ScriptableRenderPass
        {
            internal HoInvisibleSurfaceProbe owner;private readonly MaterialPropertyBlock properties=new();
            internal ProbePass(){renderPassEvent=RenderPassEvent.AfterRenderingOpaques;properties.SetVector("_BlitScaleBias",new Vector4(1,1,0,0));}
            private sealed class Data{internal Material material;internal MaterialPropertyBlock properties;}
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var gb=frame.GetOrCreate<HoGeometryBufferRenderGraphResources>();var sb=frame.GetOrCreate<HoGeometryMaterialRenderGraphResources>();var ob=frame.GetOrCreate<HoObjectBufferRenderGraphResources>();var ac=frame.GetOrCreate<HoAttributeCompositeRenderGraphResources>();var semantics=frame.GetOrCreate<HoRegionMaskSemanticResources>();
                using(var builder=graph.AddRasterRenderPass<Data>("Invisible surface validation",out var data))
                {
                    data.material=owner.material;data.properties=properties;
                    foreach(var input in new[]{gb.normalDepthTexture,gb.outlineNormalDepthTexture,sb.colorTexture,sb.ownerTexture,semantics.semanticOwnerTexture,semantics.semanticLaneTextures[0],ob.id0Texture,ac.geometryNormalDepthTexture,ac.outlineNormalDepthTexture,ac.identityId0Texture})if(input.IsValid())builder.UseTexture(input,AccessFlags.Read);
                    for(int i=0;i<6;i++)builder.SetRenderAttachment(graph.ImportTexture(owner.outputs[i]),i,AccessFlags.WriteAll);
                    builder.AllowGlobalStateModification(true);builder.AllowPassCulling(false);builder.SetRenderFunc(static(Data d,RasterGraphContext context)=>{context.cmd.SetViewport(new Rect(0,0,64,64));context.cmd.DrawProcedural(Matrix4x4.identity,d.material,0,MeshTopology.Triangles,3,1,d.properties);});
                }
            }
        }
    }
}
