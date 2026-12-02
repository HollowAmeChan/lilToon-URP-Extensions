using System;
using System.Linq;
using Hollow.HoMmdStages;
using lilToon.URP.Extensions.Editor.GeometryBuffer;
using lilToon.URP.Extensions.Editor.ObjectBuffer;
using lilToon.URP.Extensions.GeometryData;
using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.RTGI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class HoMmdFeatureRepair
{
    static T Ensure<T>(UniversalRendererData renderer,string name, Action<T> initialize = null) where T:ScriptableRendererFeature
    {
        var feature=renderer.rendererFeatures.OfType<T>().FirstOrDefault();
        if(feature==null)
        {
            feature=ScriptableObject.CreateInstance<T>();
            feature.name=name;
            initialize?.Invoke(feature);
            AssetDatabase.AddObjectToAsset(feature,renderer);
            renderer.rendererFeatures.Add(feature);feature.Create();
            feature.SetActive(true);
        }
        EditorUtility.SetDirty(feature);return feature;
    }
    public static void Run()
    {
        try
        {
            foreach(var recipe in HoMmdStageBuilder.Recipes())Repair(recipe.name);
            AssetDatabase.SaveAssets();EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Repair(string name)
    {
        string folder=HoMmdStageBuilder.Root+name;
        var renderer=HoMmdStageBuilder.ResolveRenderer(folder);
        if(renderer==null)throw new InvalidOperationException("Missing renderer "+name);
        string profilePath = folder + "/Rendering/后处理.asset";
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath) != null)
            HoRegionMaskMigration.Apply(AssetDatabase.GetAssetPath(renderer), profilePath);
        else
            HoRegionMaskMigration.Apply(AssetDatabase.GetAssetPath(renderer));
        HoGeometryBufferMigration.Apply(AssetDatabase.GetAssetPath(renderer));
        var scene=UnityEditor.SceneManagement.EditorSceneManager.OpenScene(folder+"/"+name+".unity",UnityEditor.SceneManagement.OpenSceneMode.Single);
        Ensure<HoGeometryDataRendererFeature>(renderer,"Ho-GeometryData");
        Ensure<HoGeometryBufferRendererFeature>(renderer,"Ho Geometry Buffer",
            geometry => geometry.SurfaceSettings.enabled = true);
        Ensure<HoObjectBufferRendererFeature>(renderer,"Ho Region Mask");
        bool unified = HoMmdSharedRenderAssets.ActiveHoShadows(renderer) != null;
        var ordered = HoMmdSharedRenderAssets.OrderFeatures(renderer.rendererFeatures, unified);
        HoMmdSharedRenderAssets.ApplyFeatureOrder(renderer, ordered);
        var sky=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<MeshRenderer>(true)).FirstOrDefault(x=>x.name=="天空球")?.sharedMaterial;
        RepairVolume(folder,sky);
        renderer=HoMmdStageBuilder.ResolveRenderer(folder);
        EditorUtility.SetDirty(renderer);Debug.Log("MMD_FEATURE_REPAIRED "+name+" order="+string.Join(",",ordered.Select(x=>x.GetType().Name)));
    }

    static void RepairVolume(string folder,Material sky)
    {
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(folder+"/Rendering/后处理.asset");
        if(profile==null)return;
        if(sky!=null&&profile.TryGet<HoRTGIVolume>(out var rtgi))
        {
            rtgi.excludedRayMaterials.Override(new[]{sky});EditorUtility.SetDirty(rtgi);EditorUtility.SetDirty(profile);
        }
    }
}
