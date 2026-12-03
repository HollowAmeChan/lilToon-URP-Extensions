using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class RegionSrvPlayModeChecks
{
    const string Key = "Ho.RegionSrv.PlayModeRegression.";
    const string Output = "D:/Temp/HoRegionSrv-20261204/playmode.json";
    [Serializable] class Report { public bool passed; public int cycles, frames; public bool noDomainReload, domainReload; public string error; }
    static RegionSrvPlayModeChecks()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Tick;
    }
    public static void Run()
    {
        if(!Application.dataPath.Replace('\\','/').StartsWith("D:/Temp/HoRegionMaskP1-20261203/Project/"))throw new Exception("Private project only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        SessionState.SetBool(Key+"oldEnabled",EditorSettings.enterPlayModeOptionsEnabled);
        SessionState.SetInt(Key+"oldOptions",(int)EditorSettings.enterPlayModeOptions);
        SessionState.SetInt(Key+"cycles",0);
        SessionState.SetInt(Key+"ticks",0);
        SessionState.SetInt(Key+"phase",1);
        SessionState.SetFloat(Key+"deadline",(float)EditorApplication.timeSinceStartup+150);
        EditorSettings.enterPlayModeOptionsEnabled=true;
        EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload|EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.delayCall+=EditorApplication.EnterPlaymode;
    }
    static void Tick()
    {
        int phase=SessionState.GetInt(Key+"phase",0);
        if(phase==0)return;
        if(EditorApplication.timeSinceStartup>SessionState.GetFloat(Key+"deadline",0)) {Finish("Play Mode lifecycle timed out at "+phase);return;}
        if((phase==2||phase==4)&&EditorApplication.isPlaying)
        {
            int ticks=SessionState.GetInt(Key+"ticks",0)+1;SessionState.SetInt(Key+"ticks",ticks);
            if(ticks>=5){SessionState.SetInt(Key+"phase",phase+1);EditorApplication.ExitPlaymode();}
        }
    }
    static void Changed(PlayModeStateChange state)
    {
        int phase=SessionState.GetInt(Key+"phase",0);
        if(phase==0)return;
        try
        {
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                RequireBound();
                if(phase!=1&&phase!=4)throw new Exception("Unexpected entry phase "+phase);
                SessionState.SetInt(Key+"ticks",0);
                SessionState.SetInt(Key+"phase",phase==1?2:4);
            }
            else if(state==PlayModeStateChange.EnteredEditMode&&(phase==3||phase==5))
            {
                RequireBound();
                SessionState.SetInt(Key+"cycles",SessionState.GetInt(Key+"cycles",0)+1);
                if(phase==3)
                {
                    EditorSettings.enterPlayModeOptionsEnabled=false;
                    SessionState.SetInt(Key+"phase",4);
                    EditorApplication.delayCall+=EditorApplication.EnterPlaymode;
                }
                else Finish(null);
            }
        }
        catch(Exception error){Finish(error.ToString());}
    }
    static void RequireBound()
    {
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("lilToon.URP.Extensions.AttributeComposite.HoACSurfacePublicationPass")).First(t=>t!=null);
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Static;
        var empty=type.GetField("emptyBuffer",flags).GetValue(null) as GraphicsBuffer;
        if((bool)type.GetField("shuttingDown",flags).GetValue(null)||empty==null||!empty.IsValid())throw new Exception("Missing placeholder after actual "+(EditorApplication.isPlaying?"Play entry":"Play exit"));
        if(Shader.GetGlobalFloat("_HoCharacterRegionMasksEnabled")!=0)throw new Exception("Stale semantic availability after Play transition");
    }
    static void Finish(string error)
    {
        int cycles=SessionState.GetInt(Key+"cycles",0);
        SessionState.SetInt(Key+"phase",0);
        EditorSettings.enterPlayModeOptionsEnabled=SessionState.GetBool(Key+"oldEnabled",false);
        EditorSettings.enterPlayModeOptions=(EnterPlayModeOptions)SessionState.GetInt(Key+"oldOptions",0);
        File.WriteAllText(Output,JsonUtility.ToJson(new Report{passed=error==null&&cycles==2,cycles=cycles,noDomainReload=cycles>=1,domainReload=cycles==2,error=error},true));
        EditorApplication.delayCall+=()=>EditorApplication.Exit(error==null&&cycles==2?0:1);
    }
}
