using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Hollow.HoMmdStages;
using lilToon.URP.Extensions.Atmosphere;
using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.GeometryData;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.OIT;
using lilToon.URP.Extensions.PostProcessing;
using lilToon.URP.Extensions.RT;
using lilToon.URP.Extensions.RTGI;
using lilToon.URP.Extensions.RTDI;
using lilToon.URP.Extensions.SSGI;
using lilToon.URP.Extensions.Debugging;
using lilToon.URP.Extensions.SurfaceBuffer;
using lilToon.URP.Extensions.RTShadow;
using lilToon.URP.Extensions.CharacterShadow;
using lilToon.URP.Extensions.Shadows;

public static class HoMmdStageAudit
{
    [Serializable]sealed class Audit
    {public string stage,scene,pipeline,renderer,profile,giMode;public int meshes,triangles,materials,lights,enabledLights,regions,modelShadowCasters,modelRenderers,lowFillPoints,exteriorLights,advancedImageLayers,advancedScreenLayers,reflectionResolution,ssgiFeatures,ssgiFeatureAssets,ssgiVolumes,aoArtMaterials,aoEligibleMaterials,plrProbes,plrProbeReceivers,reviewCameras;public string[] features,externalStageReferences,missingShaders;public bool hasCamera,postProcessing,skySphere,depthOfField,cinematicBars,centeredLogo,logoContrast,exteriorLayerIsolation,centerPostLighting,hasRegionMask,plrSceneView,sharedRenderAssets,canonicalFeatureOrder,disabledFeaturesPresent;}
    [Serializable]sealed class Report{public string date;public Audit[] stages;public string[] errors;}
    public static void RunBatch()
    {
        var results=new List<Audit>();var errors=new List<string>();
        try
        {
            foreach(var recipe in HoMmdStageBuilder.Recipes())
            {
                string folder=HoMmdStageBuilder.Root+recipe.name;
                string path=folder+"/"+recipe.name+".unity";
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
                var roots=scene.GetRootGameObjects();
                var meshes=roots.SelectMany(x=>x.GetComponentsInChildren<MeshFilter>()).ToArray();
                var renderers=roots.SelectMany(x=>x.GetComponentsInChildren<MeshRenderer>()).ToArray();
                var mats=renderers.SelectMany(x=>x.sharedMaterials).Distinct().ToArray();
                var env=roots.SelectMany(x=>x.GetComponentsInChildren<HoMmdStageEnvironment>()).Single();
                var camera=roots.SelectMany(x=>x.GetComponentsInChildren<Camera>()).FirstOrDefault();
                var profile=roots.SelectMany(x=>x.GetComponentsInChildren<Volume>()).Single().sharedProfile;
                var renderer=HoMmdSharedRenderAssets.RendererForCamera(env.pipeline,camera);
                string rendererPath=renderer!=null?AssetDatabase.GetAssetPath(renderer):string.Empty;
                bool sharedRenderAssets=renderer!=null&&AssetDatabase.GetAssetPath(env.pipeline)==HoMmdSharedRenderAssets.PipelinePath&&
                    rendererPath.StartsWith(HoMmdSharedRenderAssets.Root,StringComparison.Ordinal);
                var invalid=AssetDatabase.GetDependencies(path,true).Where(x=>
                    (x.StartsWith("Assets/00动画/MMD场景/")&&!x.StartsWith(folder+"/")&&!x.StartsWith("Assets/00动画/MMD场景/_制作工具/"))||
                    (x=="Assets/Settings/PC_Renderer.asset"||x=="Assets/Settings/PC_RPAsset.asset")&&!sharedRenderAssets).ToArray();
                var modelRenderers=renderers.Where(x=>x.transform.parent.name!="04 环境与后处理").ToArray();
                bool skySphere=renderers.Any(x=>x.name=="天空球"&&x.sharedMaterial!=null&&x.sharedMaterial.shader!=null&&x.sharedMaterial.shader.name=="Ho/MMD/Stage/Sky Sphere");
                var missing=mats.Where(x=>x==null||x.shader==null||(!HoMmdEnvironmentSurface.IsEnvironment(x)&&
                    !x.shader.name.Contains("lilToon")&&x.shader.name!="Ho/MMD/Stage/Sky Sphere"&&
                    x.shader.name!="Ho/Environment/URP/Sky/Sphere")).Select(x=>x==null?"null":x.name).ToArray();
                bool dof=profile.TryGet<ScreenProcessStackVolume>(out var screen)&&screen.layers.value.Any(x=>x.enabled&&x.effect==ScreenProcessEffect.DepthOfField);
                profile.TryGet<ImageProcessStackVolume>(out var image);
                var bars=image!=null?image.layers.value.FirstOrDefault(x=>x.enabled&&x.effect==ImageProcessEffect.CinematicBars):null;
                var logo=image!=null?image.layers.value.FirstOrDefault(x=>x.enabled&&x.effect==ImageProcessEffect.LogoOverlay):null;
                bool centeredLogo=logo!=null&&logo.logoTexture0!=null&&Mathf.Abs(logo.parameters0.x-.5f)<.001f&&logo.parameters0.y<.15f&&
                    AssetDatabase.GetAssetPath(logo.logoTexture0)==folder+"/Rendering/Hollow Logo.png";
                bool contrast=bars!=null&&logo!=null&&Mathf.Abs(bars.color.r+logo.color.r-1)<.001f&&Mathf.Abs(bars.color.r-logo.color.r)>.9f;
                var sceneLights=roots.SelectMany(x=>x.GetComponentsInChildren<Light>()).ToArray();
                var exterior=sceneLights.Where(x=>x.name.StartsWith("窗外晴日")).ToArray();
                int lowPoints=sceneLights.Count(x=>x.enabled&&x.type==LightType.Point&&x.transform.parent.name=="06 摄影灯光"&&x.transform.position.y<2);
                bool layerIsolation=exterior.Length>0&&exterior.All(x=>(uint)x.GetUniversalAdditionalLightData().renderingLayers==2u)&&
                    modelRenderers.Count(x=>(x.renderingLayerMask&2u)!=0)==6;
                if(renderer==null){errors.Add(recipe.name+": renderer asset missing");continue;}
                var controls = ResolveCameraVolumes(camera);
                var unified=HoMmdSharedRenderAssets.ActiveHoShadows(renderer);
                var rtgi=renderer.rendererFeatures.OfType<HoRTGIRendererFeature>().FirstOrDefault(x=>x.isActive);
                profile.TryGet<HoRTGIVolume>(out var rtgiVolume);
                var rtgiExcluded=rtgi!=null&&rtgi.Settings.excludedRayMaterials!=null&&rtgi.Settings.excludedRayMaterials.Length==1?rtgi.Settings.excludedRayMaterials:
                    rtgiVolume!=null&&rtgiVolume.excludedRayMaterials.overrideState?rtgiVolume.excludedRayMaterials.value:null;
                bool rtgiSkyExcluded=rtgiExcluded!=null&&rtgiExcluded.Length==1&&rtgiExcluded[0]!=null&&rtgiExcluded[0].shader!=null&&rtgiExcluded[0].shader.name=="Ho/MMD/Stage/Sky Sphere";
                var regionMask=renderer.rendererFeatures.OfType<lilToon.URP.Extensions.ObjectBuffer.HoObjectBufferRendererFeature>().FirstOrDefault(x=>x.isActive);
                var ssgiAssets=AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(renderer)).OfType<ScriptableRendererFeature>().Where(x=>x.GetType().Name=="HoSSGIRendererFeature").ToArray();
                int ssgiFeatureAssets=ssgiAssets.Length;int ssgiFeatures=controls.ssgi ? ssgiAssets.Count(x=>x.isActive) : 0;
                int ssgiVolumes=AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile)).Count(x=>x!=null&&x.GetType().Name=="HoSSGIVolume");
                var advanced=File.Exists(folder+"/Rendering/进阶效果.json");
                int reflectionResolution=0;
                var plrProbes=HoMmdPlanarProbeBindings.Probes(scene).Where(x=>x.isActiveAndEnabled).ToArray();
                if(plrProbes.Length>0)
                    reflectionResolution=plrProbes.Max(x=>new SerializedObject(x).FindProperty("captureSettings.resolution").intValue);
                var eligible=roots.SelectMany(x=>x.GetComponentsInChildren<Transform>()).Where(x=>x.name=="01 场景模型")
                    .SelectMany(x=>x.GetComponentsInChildren<MeshRenderer>()).Select(x=>x.sharedMaterial).Where(x=>x!=null).Distinct().ToArray();
                int triangleCount=meshes.Sum(x=>(int)x.sharedMesh.GetIndexCount(0)/3);
                bool disabledFeaturesPresent;bool canonicalFeatureOrder=CheckFeatureOrder(renderer, controls, out disabledFeaturesPresent);
                var audit=new Audit{stage=recipe.name,scene=path,pipeline=AssetDatabase.GetAssetPath(env.pipeline),renderer=rendererPath,sharedRenderAssets=sharedRenderAssets,
                    profile=AssetDatabase.GetAssetPath(profile),meshes=meshes.Length,triangles=triangleCount,materials=mats.Length,
                    canonicalFeatureOrder=canonicalFeatureOrder,disabledFeaturesPresent=disabledFeaturesPresent,
                    lights=roots.SelectMany(x=>x.GetComponentsInChildren<Light>()).Count(),
                    enabledLights=roots.SelectMany(x=>x.GetComponentsInChildren<Light>()).Count(x=>x.enabled),
                    regions=roots.SelectMany(x=>x.GetComponentsInChildren<HoAtmosphereRegion>()).Count(),
                    modelRenderers=modelRenderers.Length,modelShadowCasters=modelRenderers.Count(x=>x.shadowCastingMode!=ShadowCastingMode.Off&&x.receiveShadows),skySphere=skySphere,depthOfField=dof,
                    cinematicBars=bars!=null,centeredLogo=centeredLogo,logoContrast=contrast,
                    reviewCameras=roots.SelectMany(x=>x.GetComponentsInChildren<Camera>()).Count(),
                    centerPostLighting=screen.layers.value.Any(x=>x.enabled&&x.effect==ScreenProcessEffect.PostLighting)||image.layers.value.Any(x=>x.enabled&&x.effect==ImageProcessEffect.CenterColorCorrection),
                    hasRegionMask=regionMask!=null&&controls.regionMask,
                    plrSceneView=plrProbes
                        .Any(x=>new SerializedObject(x).FindProperty("reflectSceneView").boolValue),
                    lowFillPoints=lowPoints,exteriorLights=exterior.Length,exteriorLayerIsolation=layerIsolation,
                    giMode=rtgi!=null&&controls.rtgi?"RTGI":"Off",advancedImageLayers=image.layers.value.Count(x=>x.name.StartsWith("进阶 · ")),
                    ssgiFeatures=ssgiFeatures,ssgiFeatureAssets=ssgiFeatureAssets,ssgiVolumes=ssgiVolumes,
                    aoEligibleMaterials=eligible.Length,aoArtMaterials=eligible.Count(x=>x.HasProperty("_AOSource")&&x.GetFloat("_AOSource")>=2f&&x.GetFloat("_AOContrast")>=1.5f),
                    plrProbes=plrProbes.Length,plrProbeReceivers=plrProbes.Sum(x=>HoMmdPlanarProbeBindings.Receivers(x).Count()),
                    advancedScreenLayers=screen.layers.value.Count(x=>x.name.StartsWith("进阶 · ")),reflectionResolution=reflectionResolution,
                    hasCamera=camera!=null,postProcessing=camera!=null&&camera.GetUniversalAdditionalCameraData().renderPostProcessing,
                    features=renderer.rendererFeatures.Where(x=>x.isActive).Select(x=>x.GetType().Name).ToArray(),
                    externalStageReferences=invalid,missingShaders=missing};
                results.Add(audit);
                if(invalid.Length>0||missing.Length>0||!audit.hasCamera||!audit.postProcessing||audit.regions!=1||
                    !((audit.pipeline.StartsWith(folder+"/")&&audit.renderer.StartsWith(folder+"/"))||audit.sharedRenderAssets)||!audit.profile.StartsWith(folder+"/")||!skySphere||!dof||!audit.cinematicBars||!centeredLogo||!contrast||audit.modelShadowCasters!=audit.modelRenderers||
                    modelRenderers.Any(x=>x.sharedMaterial!=null&&!x.sharedMaterial.GetShaderPassEnabled("ShadowCaster")))
                    errors.Add(recipe.name+": scene dependency/state audit failed");
                if(recipe.name=="花吐电気"&&(!layerIsolation||exterior.Length!=3||!screen.layers.value.Any(x=>x.enabled&&x.effect==ScreenProcessEffect.SkyTyndall)))
                    errors.Add(recipe.name+": exterior lighting / sky scattering audit failed");
                if(recipe.name=="圣诞万花镜"&&lowPoints!=12)
                    errors.Add(recipe.name+": low point fill audit failed");
                if(unified!=null&&(!env.pipeline.supportsMainLightShadows||!env.pipeline.supportsAdditionalLightShadows||
                    env.pipeline.additionalLightsRenderingMode!=LightRenderingMode.PerPixel))
                    errors.Add(recipe.name+": native main and per-pixel additional shadows must be enabled");
                if(audit.aoArtMaterials!=audit.aoEligibleMaterials)
                    errors.Add(recipe.name+": AO art audit failed");
                if(plrProbes.Any(x=>!HoMmdPlanarProbeBindings.Receivers(x).Any()))
                    errors.Add(recipe.name+": an enabled planar probe has no explicit receiver");
                if(File.Exists(folder+"/Rendering/细节灯光.json")&&(audit.reviewCameras!=3||audit.centerPostLighting))
                    errors.Add(recipe.name+": three cameras / world-space lighting audit failed");
                if(!audit.hasRegionMask)
                    errors.Add(recipe.name+": Region Mask dependency audit failed");
                if(!audit.canonicalFeatureOrder)
                    errors.Add(recipe.name+": Ho Shadows Renderer feature order audit failed");
                if(advanced)
                {
                    if(rtgi==null||!controls.rtgi||ssgiFeatures!=0||ssgiVolumes!=0||audit.advancedImageLayers<2)
                        errors.Add(recipe.name+": advanced feature / look audit failed");
                    if(rtgi!=null)
                    {
                        var host=renderer.rendererFeatures.OfType<HoRTRendererFeature>().SingleOrDefault(x=>x.isActive);
                        if(host==null||renderer.rendererFeatures.IndexOf(host)>renderer.rendererFeatures.IndexOf(rtgi)||!rtgiSkyExcluded)
                            errors.Add(recipe.name+": RT host / sky exclusion audit failed");
                    }
                }
            }
            File.WriteAllText(Path.Combine(HoMmdStageWork.Work,"scene-audit.json"),JsonUtility.ToJson(new Report{
                date=DateTime.UtcNow.ToString("O"),stages=results.ToArray(),errors=errors.ToArray()},true));
            EditorSceneManager.OpenScene("Assets/Editor/MMD\u5236\u4F5C\u9A8C\u8BC1/WTD\u5236\u4F5C\u53C2\u8003/WTD\u9884\u89C8.unity",OpenSceneMode.Single);
            EditorApplication.Exit(errors.Count==0?0:1);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    struct CameraVolumes
    {
        internal bool regionMask, materialSurface, managedRt, ssgi, rtgi, rtdi, debug;
    }

    static CameraVolumes ResolveCameraVolumes(Camera camera)
    {
        var manager = VolumeManager.instance;
        if (camera == null || !manager.isInitialized) return default;
        var data = camera.GetComponent<UniversalAdditionalCameraData>();
        var stack = manager.CreateStack();
        try
        {
            manager.Update(stack, data != null && data.volumeTrigger != null ? data.volumeTrigger : camera.transform,
                data != null ? data.volumeLayerMask : (LayerMask)1);
            var regionMask = stack.GetComponent<HoObjectBufferVolume>();
            var geometry = stack.GetComponent<HoSurfaceBufferVolume>();
            var shadows = stack.GetComponent<HoShadowsVolume>();
            var ssgi = stack.GetComponent<HoSSGIVolume>();
            var rtdi = stack.GetComponent<HoRTDIVolume>();
            var rtgi = stack.GetComponent<HoRTGIVolume>();
            var debug = stack.GetComponent<HoDebugTileVolume>();
            return new CameraVolumes
            {
                regionMask = regionMask != null && regionMask.active && regionMask.enable.value && regionMask.publishQueries.value,
                materialSurface = geometry != null && geometry.active && geometry.enable.value && geometry.materialSurface.value,
                managedRt = shadows != null && shadows.active && shadows.enable.value
                    && shadows.managedRayTracedShadows.value && shadows.rayTracedShadows.value,
                ssgi = ssgi != null && ssgi.active && ssgi.enable.value,
                rtdi = rtdi != null && rtdi.active && rtdi.enable.value,
                rtgi = rtgi != null && rtgi.active && rtgi.enable.value,
                debug = debug != null && debug.active && debug.enable.value && debug.performance.value != HoDebugTilePerformanceMode.Off,
            };
        }
        finally { manager.DestroyStack(stack); }
    }

    static bool CheckFeatureOrder(UniversalRendererData renderer, CameraVolumes controls, out bool disabledPresent)
    {
        var actual=renderer.rendererFeatures.Where(x=>x!=null).ToArray();
        var ssgi=actual.FirstOrDefault(x=>x.GetType().Name=="HoSSGIRendererFeature");var rtdi=actual.FirstOrDefault(x=>x.GetType().Name=="HoRTDIRendererFeature");var debug=actual.FirstOrDefault(x=>x.GetType().Name=="HoDebugTileRendererFeature");
        disabledPresent=ssgi!=null&&!controls.ssgi&&rtdi!=null&&!controls.rtdi&&debug!=null&&!controls.debug;
        var unified=HoMmdSharedRenderAssets.ActiveHoShadows(renderer);
        if(unified==null)return false;

        int shadowIndex=Array.IndexOf(actual,unified);
        int IndexOfActive<T>() where T : ScriptableRendererFeature => Array.FindIndex(actual,x=>x is T&&x.isActive);
        bool Before(int index) => index>=0&&index<shadowIndex;
        bool AfterIfPresent(int index) => index<0||index>shadowIndex;
        int regionIndex=IndexOfActive<HoObjectBufferRendererFeature>();
        int geometryIndex=IndexOfActive<HoGeometryBufferRendererFeature>();
        return actual.OfType<HoShadowsRendererFeature>().Count(x=>x.isActive)==1&&
            IndexOfActive<HoCharacterShadowRendererFeature>()<0&&IndexOfActive<HoRTShadowRendererFeature>()<0&&
            Before(IndexOfActive<HoGeometryDataRendererFeature>())&&Before(geometryIndex)&&
            regionIndex>=0&&regionIndex<geometryIndex&&controls.materialSurface&&
            (!controls.managedRt||Before(IndexOfActive<HoRTRendererFeature>()))&&
            AfterIfPresent(IndexOfActive<WeightedOITRendererFeature>())&&AfterIfPresent(IndexOfActive<HoCharacterSpecializationRendererFeature>());
    }
}
