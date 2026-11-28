using System;
using System.IO;
using System.Linq;
using lilToon.URP.Extensions.PlanarReflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class HoMmdPlrValidation
{
    static string stage;
    static string mode, root;
    static string[] modes;
    static int modeIndex;
    static int frames;
    static Camera captureCamera;
    public static void Run()
    {
        var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-plrMode");
        modes=(i>=0?args[i+1]:"on").Split(',');modeIndex=0;
        foreach(var value in modes)if(!new[]{"on","off","debug","strong","scene","scene-off"}.Contains(value))throw new ArgumentException("Unknown PLR mode "+value);
        i=Array.IndexOf(args,"-hoStage");stage=i>=0?args[i+1]:"孔雀月令";
        root=Path.GetFullPath("Library/HoMmdStages/PLR-validation/"+stage);Directory.CreateDirectory(root);
        RenderPipelineManager.endCameraRendering+=Inspect;
        EditorApplication.delayCall+=CaptureNext;
    }
    static void CaptureNext()
    {
        if(modeIndex>=modes.Length){RenderPipelineManager.endCameraRendering-=Inspect;EditorApplication.Exit(0);return;}
        mode=modes[modeIndex++];frames=0;
            try{HoMmdStageCapture.Begin(HoMmdStageBuilder.Root+stage+"/"+stage+".unity",Path.Combine(root,mode+".png"),1280,720,
                p=>{Debug.Log("PLR_VALIDATED_CAPTURE="+p);EditorApplication.delayCall+=CaptureNext;},
                e=>{Debug.LogException(e);EditorApplication.Exit(1);},Configure,8);}
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static string[] reviewStages;
    static int reviewStage,reviewView;
    // Capture only: do not rerun the lighting authoring pass or overwrite artist edits.
    public static void RunReview()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-hoStages");
        reviewStages=i>=0?args[i+1].Split(','):new[]{"孔雀月令","花吐电気"};
        reviewStage=0;reviewView=0;EditorApplication.delayCall+=ReviewNext;
    }
    static void ReviewNext()
    {
        if(reviewStage>=reviewStages.Length){EditorApplication.Exit(0);return;}
        try{HoMmdStageBuilder.BeginRender(new HoMmdStageWork.Request{stage=reviewStages[reviewStage],view=reviewView,width=1280,height=720},
            p=>{Debug.Log("PLR_REVIEW_CAPTURE="+p);if(++reviewView==3){reviewView=0;reviewStage++;}EditorApplication.delayCall+=ReviewNext;},
            e=>{Debug.LogException(e);EditorApplication.Exit(1);});}
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    static void Configure(Camera camera)
    {
        captureCamera=camera;
        bool off=mode=="off"||mode=="scene-off";
        foreach(var probe in HoMmdPlanarProbeBindings.Probes(camera.gameObject.scene).Where(x=>x.isActiveAndEnabled))
        {
            if(off){probe.enabled=false;continue;}
            if(mode!="strong")continue;
            var serialized=new SerializedObject(probe);
            var receivers=serialized.FindProperty("receivers");
            for(int i=0;i<receivers.arraySize;i++)
            {
                var receiver=receivers.GetArrayElementAtIndex(i);
                var surface=receiver.FindPropertyRelative("surface");
                var reflection=receiver.FindPropertyRelative("reflection");
                surface.FindPropertyRelative("smoothness").floatValue=1;
                surface.FindPropertyRelative("reflectance").floatValue=1;
                reflection.FindPropertyRelative("strength").floatValue=1;
                reflection.FindPropertyRelative("minimumSmoothness").floatValue=0;
                reflection.FindPropertyRelative("edgeFade").floatValue=0;
                reflection.FindPropertyRelative("fadeEnd").floatValue=0;
                reflection.FindPropertyRelative("tint").colorValue=new Color(0,4,0,1);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        HoMmdStageAdvanced.ConfigureCapture(camera);
        if(mode.StartsWith("scene"))camera.cameraType=CameraType.SceneView;
    }
    static void Inspect(ScriptableRenderContext context,Camera camera)
    {
        if(camera!=captureCamera||++frames!=8)return;
        var lines=new System.Text.StringBuilder();
        var scene=camera.gameObject.scene;
        if(HoPlanarReflectionRuntimeDiagnostics.TryGetProbeSnapshot(camera,out var snapshot))
            lines.AppendLine($"probes candidates={snapshot.Candidates} selected={snapshot.Selected} captures={snapshot.CapturesThisFrame} cacheHits={snapshot.CacheHits} receiverDraws={snapshot.ReceiverDraws} transparentBindings={snapshot.TransparentBindings}");
        int probeIndex=0;
        foreach(var probe in HoMmdPlanarProbeBindings.Probes(scene))
        {
            probeIndex++;
            var receivers=HoMmdPlanarProbeBindings.Receivers(probe)
                .Select(x=>$"{x.Renderer.name}[slot={x.MaterialSlot},submesh={x.Submesh}]");
            bool hasTexture=HoPlanarReflectionRuntimeDiagnostics.TryGetProbeTexture(camera,probe,out var texture);
            lines.AppendLine($"probe[{probeIndex}] {probe.name} enabled={probe.isActiveAndEnabled} receivers={string.Join(",",receivers)} texture={texture}");
            if(hasTexture&&probe.isActiveAndEnabled)SaveCapture(texture,mode+"-probe"+probeIndex);
        }
        File.WriteAllText(Path.Combine(root,mode+"-bindings.txt"),lines.ToString());
        if(mode=="debug")File.WriteAllText(Path.Combine(root,"gpu-prefilter.txt"),HoMmdPlrGpuCheck.CheckPrefilter(camera));
    }
    static void SaveCapture(RenderTexture texture,string prefix)
    {
        Save(texture,Path.Combine(root,prefix+"-source.png"));
        for(int mip=1;mip<=3&&mip<texture.mipmapCount;mip++)
        {
            var descriptor=texture.descriptor;
            descriptor.width=Mathf.Max(1,texture.width>>mip);
            descriptor.height=Mathf.Max(1,texture.height>>mip);
            descriptor.useMipMap=false;
            descriptor.autoGenerateMips=false;
            descriptor.mipCount=1;
            var small=RenderTexture.GetTemporary(descriptor);
            try
            {
                Graphics.CopyTexture(texture,0,mip,small,0,0);
                Save(small,Path.Combine(root,prefix+"-mip"+mip+".png"));
            }
            finally{RenderTexture.ReleaseTemporary(small);}
        }
    }
    static void Save(RenderTexture source,string path)
    {
        var prev=RenderTexture.active;RenderTexture.active=source;
        var t=new Texture2D(source.width,source.height,TextureFormat.RGBAFloat,false,true);
        t.ReadPixels(new Rect(0,0,source.width,source.height),0,0);t.Apply();RenderTexture.active=prev;
        var pixels=t.GetPixels();var bytes=new Color32[pixels.Length];for(int i=0;i<pixels.Length;i++)bytes[i]=pixels[i].gamma;
        var png=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false);png.SetPixels32(bytes);png.Apply();File.WriteAllBytes(path,png.EncodeToPNG());Object.DestroyImmediate(t);Object.DestroyImmediate(png);
    }
}
