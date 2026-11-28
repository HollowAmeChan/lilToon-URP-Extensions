using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ImplicitPlanarReceiverWitness
{
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
        var pipeline = UniversalRenderPipelineAsset.Create(rendererData);
        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.renderPipeline = pipeline;
        var baseShader = Shader.Find("Hidden/Probe/ImplicitPlanarBase");
        var overlayShader = Shader.Find("Hidden/Probe/ImplicitPlanarOverlay");
        if (!baseShader || !overlayShader) throw new Exception("Missing private probe shaders");
        var baseMaterial = new Material(baseShader);
        var overlayMaterial = new Material(overlayShader) { renderQueue = 2501 };

        var mesh = new Mesh();
        mesh.vertices = new Vector3[] {
            new(-1,-1,0), new(0,-1,0), new(0,1,0), new(-1,1,0),
            new(0,-1,0), new(1,-1,0), new(1,1,0), new(0,1,0)
        };
        mesh.subMeshCount = 2;
        mesh.SetTriangles(new[] { 0,1,2,0,2,3 }, 0);
        mesh.SetTriangles(new[] { 4,5,6,4,6,7 }, 1);
        mesh.RecalculateBounds();
        var floor = new GameObject("Two material slots");
        floor.AddComponent<MeshFilter>().sharedMesh = mesh;
        var receiver = floor.AddComponent<MeshRenderer>();
        receiver.sharedMaterials = new[] { baseMaterial, baseMaterial };

        var aCam = MakeCamera("First viewer");
        var bCam = MakeCamera("Second viewer");
        var red = MakeTexture(new Color(.65f,0,0));
        var green = MakeTexture(new Color(0,.50f,0));
        var mpb = new MaterialPropertyBlock();
        var target = new RenderTexture(64,64,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
        var readback = new Texture2D(64,64,TextureFormat.RGBAFloat,false,true);
        bool overlay = true;
        int submissions = 0;
        void Draw(ScriptableRenderContext context, Camera viewer)
        {
            if (!overlay || (viewer != aCam && viewer != bCam)) return;
            mpb.SetTexture("_ProbeCapture", viewer == aCam ? red : green);
            var r = new RenderParams(overlayMaterial) {
                camera = viewer, matProps = mpb, layer = receiver.gameObject.layer,
                worldBounds = receiver.bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            };
            Graphics.RenderMesh(r,mesh,viewer == aCam ? 0 : 1,receiver.localToWorldMatrix);
            submissions++;
        }
        (Color,Color) Sample(Camera viewer)
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(viewer,request);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0,0,64,64),0,0,false);
            RenderTexture.active = previous;
            return (readback.GetPixel(16,32),readback.GetPixel(48,32));
        }

        RenderPipelineManager.beginCameraRendering += Draw;
        try
        {
            Color flat = new(.1f,.1f,.1f);
            var a = Sample(aCam);
            var b = Sample(bCam);
            var again = Sample(aCam);
            overlay = false;
            var off = Sample(aCam);
            Debug.Log($"IMPLICIT_PLR_DRAW_SAMPLES submissions={submissions} first={a} second={b} repeat={again} off={off}");
            Check(a.Item1, flat + new Color(.65f,0,0), "first camera selected left submesh");
            Check(a.Item2, flat, "first camera preserved right submesh");
            Check(b.Item1, flat, "second camera preserved left submesh");
            Check(b.Item2, flat + new Color(0,.50f,0), "second camera selected right submesh");
            Check(again.Item1, a.Item1, "repeat first camera did not retain old draw");
            Check(again.Item2, a.Item2, "repeat first camera did not retain second camera draw");
            Check(off.Item1, flat, "disable left no stale draw");
            Check(off.Item2, flat, "disable right no stale draw");
            overlay = true;
            receiver.enabled = false;
            var noDepth = Sample(aCam);
            Check(noDepth.Item1, Color.black, "overlay needs matching base depth");
            Check(noDepth.Item2, Color.black, "right submesh clear");
            var slots = receiver.sharedMaterials;
            if (slots.Length != 2 || slots[0] != baseMaterial || slots[1] != baseMaterial || submissions != 4)
                throw new Exception("Test altered slots or unexpected number of camera submissions");
            Debug.Log($"IMPLICIT_PLR_DRAW_PASSED api={SystemInfo.graphicsDeviceType} submissions={submissions}");
        }
        finally { RenderPipelineManager.beginCameraRendering -= Draw; }
    }
    static Camera MakeCamera(string name)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 1;
        camera.transform.position = new Vector3(0,0,-3);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        return camera;
    }
    static Texture2D MakeTexture(Color color)
    {
        var tex = new Texture2D(1,1,TextureFormat.RGBA32,false,true);
        tex.SetPixel(0,0,color);
        tex.Apply();
        return tex;
    }
    static void Check(Color actual, Color expected, string context)
    {
        if (Mathf.Abs(actual.r-expected.r) > .025f || Mathf.Abs(actual.g-expected.g) > .025f || Mathf.Abs(actual.b-expected.b) > .025f)
            throw new Exception($"{context}: expected {expected}, got {actual}");
    }
}
