using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.ObjectBuffer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Isolated Editor regression. Copy both files into Assets/Editor. Run on D3D12 with
// -executeMethod RegionSrvBindingChecks.Run (or RunBaseline against the unfixed source).
public static class RegionSrvBindingChecks
{
    const string PublicationType = "lilToon.URP.Extensions.AttributeComposite.HoACSurfacePublicationPass";
    const BindingFlags StaticMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static readonly Color ClearWitness = new Color(1f, 0f, 1f, 1f);
    static Type publication;
    static Report report;
    static Material probe;
    static RenderTexture target;
    static Texture2D readback;
    [Serializable] public sealed class Draw
    {
        public string stage;
        public Color pixel;
        public bool rendered;
    }
    [Serializable] public sealed class Report
    {
        public bool passed, baseline, oldDefectObserved;
        public string error, api, device;
        public int assertions, releaseCycles;
        public uint identity, realSemanticWord;
        public List<string> checks = new List<string>();
        public List<Draw> draws = new List<Draw>();
    }
    public static void Run() => Execute(false);
    public static void RunBaseline() => Execute(true);
    static void Execute(bool baseline)
    {
        string output = Environment.GetEnvironmentVariable("HO_REGION_SRV_OUTPUT");
        if (string.IsNullOrWhiteSpace(output)) output = "D:/Temp/HoRegionSrv-20261204";
        Directory.CreateDirectory(output);
        report = new Report { baseline = baseline, api = SystemInfo.graphicsDeviceType.ToString(), device = SystemInfo.graphicsDeviceName };
        GameObject fixture = null;
        var priorTarget = RenderTexture.active;
        bool priorAsync = ShaderUtil.allowAsyncCompilation;
        try
        {
            Check(Application.dataPath.Replace('\\', '/').StartsWith("D:/Temp/HoRegion", StringComparison.OrdinalIgnoreCase), "Private project guard");
            Check(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12, "Actual D3D12 device");
            publication = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(PublicationType)).First(t => t != null);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ShaderUtil.allowAsyncCompilation = false;
            var shader = Shader.Find("Hidden/Ho/Tests/RegionSrvBindingProbe");
            Check(shader != null && shader.isSupported, "Unconditional SRV probe shader available");
            probe = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            target = new RenderTexture(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                { hideFlags = HideFlags.HideAndDontSave, antiAliasing = 1, name = "Ho Region SRV GPU Witness" };
            target.Create();
            readback = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            Invoke("Initialize");
            CheckZeroFallback("initial");
            DrawProbe("initial-without-region-feature", false, true);
            Invoke("Release");
            if (baseline)
            {
                Invoke("ResetGlobalState");
                var fallback = ReadBuffer("emptyBuffer");
                report.oldDefectObserved = fallback == null || !fallback.IsValid();
                Check(report.oldDefectObserved, "Old Release then Reset leaves missing fallback");
                DrawProbe("old-release-then-reset", false, false);
                report.passed = true;
                return;
            }

            // No Reset or camera callback between Release and draw: Release itself must leave a safe binding.
            CheckZeroFallback("release-without-reset");
            DrawProbe("release-without-reset-or-camera", false, true);
            for (int i = 0; i < 3; ++i)
            {
                Invoke("Initialize"); Invoke("ResetGlobalState"); Invoke("Release");
                CheckZeroFallback("release-cycle-" + i);
                DrawProbe("release-cycle-" + i, false, true);
                report.releaseCycles++;
            }

            fixture = new GameObject("RegionSrvBinding Fixture");
            var child = GameObject.CreatePrimitive(PrimitiveType.Quad);
            child.name = "Semantic Surface";
            child.transform.SetParent(fixture.transform, false);
            var renderer = child.GetComponent<Renderer>();
            var group = fixture.AddComponent<HoObjectBufferGroup>();
            group.useExplicitSurfaceScope = true;
            group.surfaceScope = new Object[] { child };
            group.includeSurfaceChildren = false;
            const string selectionId = "srv-regression-face";
            group.selections = new List<HoObjectBufferSelectionEntry> {
                new HoObjectBufferSelectionEntry { name = "Probe Face", localId = selectionId,
                    renderers = new Object[] { renderer }, includeChildren = false }
            };
            var binding = fixture.AddComponent<HoCharacterSpecializationRegions>();
            binding.objectGroup = group; binding.subjectOutline = selectionId; binding.face = selectionId;
            HoObjectBufferGroup.RefreshLoadedScenes();
            Invoke("Invalidate");
            report.identity = HoACSurfaceCatalog.GetSurfaceIdentity(renderer);
            Check(report.identity > 0 && report.identity <= 0xffffu, "Real source acquired a surface identity");
            var capture = Capture();
            Check(capture.membership != null && capture.membership.IsValid(), "Capture supplies actual membership buffer");
            Check(capture.bindings != null && capture.bindings.IsValid() && capture.info.z > .5f, "Capture supplies enabled semantic projection");
            var word = new uint[1];
            capture.bindings.GetData(word, 0, (int)report.identity, 1);
            report.realSemanticWord = word[0];
            Check(word[0] == 0x103u, "Source projects explicit ownership plus subject and face lanes");
            Shader.SetGlobalBuffer("_HoACRegionMembership", capture.membership);
            Shader.SetGlobalBuffer("_HoCharacterRegionMasks", capture.bindings);
            Shader.SetGlobalFloat("_HoCharacterRegionMasksEnabled", capture.info.z);
            DrawProbe("real-projection-enabled", true, true);
            var semantic = ReadBuffer("semanticBuffer");
            Invoke("Release");
            Check(semantic == null || !semantic.IsValid(), "Release retires semantic business buffer");
            CheckZeroFallback("release-after-real-projection");
            DrawProbe("release-after-real-projection", false, true);

            capture = Capture();
            Check(capture.bindings != null && capture.bindings.IsValid() && capture.info.z > .5f, "Capture rebuilds real data after release");
            capture.bindings.GetData(word, 0, (int)report.identity, 1);
            Check(word[0] == 0x103u, "Rebuilt source retains exact semantic membership");
            Invoke("ResetGlobalState");
            DrawProbe("reset-after-recapture", false, true);

            Object.DestroyImmediate(fixture); fixture = null;
            HoObjectBufferGroup.RefreshLoadedScenes();
            Invoke("Invalidate");
            capture = Capture();
            Check(capture.info.z < .5f && capture.bindings != null && capture.bindings.IsValid(), "No-source capture still returns valid fallback");
            Invoke("Shutdown");
            Check(ReadBuffer("emptyBuffer") == null && ReadBuffer("semanticBuffer") == null, "Final shutdown frees owned GPU resources");
            Invoke("Initialize");
            CheckZeroFallback("initialize-after-shutdown");
            DrawProbe("initialize-after-shutdown", false, true);
            report.passed = true;
        }
        catch (Exception error) { report.error = error.ToString(); throw; }
        finally
        {
            if (publication != null) { try { Invoke("Initialize"); } catch { } }
            if (fixture != null) Object.DestroyImmediate(fixture);
            RenderTexture.active = priorTarget;
            if (probe != null) Object.DestroyImmediate(probe);
            if (readback != null) Object.DestroyImmediate(readback);
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            ShaderUtil.allowAsyncCompilation = priorAsync;
            File.WriteAllText(Path.Combine(output, baseline ? "srv-baseline.json" : "srv-result.json"), JsonUtility.ToJson(report, true));
            Debug.Log("HO_REGION_SRV_BINDING_RESULT " + JsonUtility.ToJson(report));
        }
    }
    static void CheckZeroFallback(string stage)
    {
        var fallback = ReadBuffer("emptyBuffer");
        Check(fallback != null && fallback.IsValid() && fallback.count >= 1, stage + ": valid zero fallback");
        uint[] data = new uint[1]; fallback.GetData(data);
        Check(data[0] == 0u, stage + ": placeholder data initialized to zero");
        Check(Shader.GetGlobalFloat("_HoCharacterRegionMasksEnabled") < .5f, stage + ": semantic gate disabled");
    }
    static void DrawProbe(string stage, bool enabled, bool requireRendered)
    {
        RenderTexture.active = target;
        GL.Clear(false, true, ClearWitness);
        Graphics.Blit(Texture2D.blackTexture, target, probe, 0);
        RenderTexture.active = target;
        readback.ReadPixels(new Rect(0, 0, 8, 8), 0, 0); readback.Apply();
        Color actual = readback.GetPixel(4, 4);
        Color expected = new Color(.25f, enabled ? .75f : .25f, .5f, 1);
        bool rendered = Mathf.Abs(actual.r - expected.r) < .005f && Mathf.Abs(actual.g - expected.g) < .005f &&
            Mathf.Abs(actual.b - expected.b) < .005f && Mathf.Abs(actual.a - expected.a) < .005f;
        report.draws.Add(new Draw { stage = stage, pixel = actual, rendered = rendered });
        if (requireRendered) Check(rendered, stage + ": real GPU draw reached expected witness color");
    }
    static (GraphicsBuffer membership, GraphicsBuffer bindings, Vector4 info) Capture()
    {
        object[] args = { null, null };
        var info = (Vector4)Method("Capture").Invoke(null, args);
        return ((GraphicsBuffer)args[0], (GraphicsBuffer)args[1], info);
    }
    static GraphicsBuffer ReadBuffer(string name) => (GraphicsBuffer)publication.GetField(name, StaticMembers).GetValue(null);
    static MethodInfo Method(string name) => publication.GetMethod(name, StaticMembers) ?? throw new MissingMethodException(PublicationType, name);
    static void Invoke(string name)
    {
        try { Method(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException ?? error; }
    }
    static void Check(bool condition, string description)
    {
        report.assertions++;
        report.checks.Add(description);
        if (!condition) throw new InvalidOperationException(description);
    }
}
