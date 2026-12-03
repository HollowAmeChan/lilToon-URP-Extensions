using lilToon.URP.Extensions.GeometryBuffer;
using lilToon.URP.Extensions.SurfaceBuffer;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace lilToon.URP.Extensions.Editor.SurfaceBuffer
{
    [CustomEditor(typeof(HoSurfaceBufferVolume))]
    internal sealed class HoSurfaceBufferVolumeEditor : HoVolumeComponentEditor
    {
        private static bool showDebug;
        private SerializedDataParameter enable;
        private SerializedDataParameter materialSurface;
        private SerializedDataParameter sky;
        private SerializedDataParameter alwaysProduce;
        private SerializedDataParameter geometryDebugMode;
        private SerializedDataParameter debugMode;
        private SerializedDataParameter debugDepthNear;
        private SerializedDataParameter debugDepthFar;
        private SerializedDataParameter debugInSceneView;
        private SerializedDataParameter debugInGameView;

        public override void OnEnable()
        {
            var fetcher = new PropertyFetcher<HoSurfaceBufferVolume>(serializedObject);
            enable = Unpack(fetcher.Find(x => x.enable));
            materialSurface = Unpack(fetcher.Find(x => x.materialSurface));
            sky = Unpack(fetcher.Find(x => x.sky));
            alwaysProduce = Unpack(fetcher.Find(x => x.alwaysProduce));
            geometryDebugMode = Unpack(fetcher.Find(x => x.geometryDebugMode));
            debugMode = Unpack(fetcher.Find(x => x.debugMode));
            debugDepthNear = Unpack(fetcher.Find(x => x.debugDepthNear));
            debugDepthFar = Unpack(fetcher.Find(x => x.debugDepthFar));
            debugInSceneView = Unpack(fetcher.Find(x => x.debugInSceneView));
            debugInGameView = Unpack(fetcher.Find(x => x.debugInGameView));
        }

        public override void OnInspectorGUI()
        {
            PropertyField(enable);
            PropertyField(materialSurface);
            PropertyField(sky);
            PropertyField(alwaysProduce);

            if (!HoVolumeEditorGUI.Section(ref showDebug, "调试", "在最终后处理之后显示当前相机的缓冲。"))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                var geometry = (HoGeometryBufferDebugMode)geometryDebugMode.value.intValue;
                PropertyField(geometryDebugMode, new GUIContent("几何视图", DescribeGeometry(geometry)));
                var material = (HoSurfaceBufferDebugMode)debugMode.value.intValue;
                PropertyField(debugMode, new GUIContent("材质视图", DescribeMaterial(material)));

                if (geometry is HoGeometryBufferDebugMode.LinearDepth or HoGeometryBufferDebugMode.OutlineLinearDepth or HoGeometryBufferDebugMode.All)
                {
                    PropertyField(debugDepthNear);
                    PropertyField(debugDepthFar);
                }

                PropertyField(debugInSceneView);
                PropertyField(debugInGameView);
            }
        }

        private static string DescribeGeometry(HoGeometryBufferDebugMode mode)
        {
            return mode switch
            {
                HoGeometryBufferDebugMode.Coverage => "显示几何覆盖率。",
                HoGeometryBufferDebugMode.LinearDepth => "显示几何线性视深。",
                HoGeometryBufferDebugMode.WorldNormal => "显示几何缓冲的世界空间法线。",
                HoGeometryBufferDebugMode.NormalValidity => "高亮几何缓冲中的有效法线。",
                HoGeometryBufferDebugMode.SkyRadiance => "显示天空辐射，需要启用天空输出。",
                HoGeometryBufferDebugMode.SkyContribution => "显示天空覆盖，需要启用天空输出。",
                HoGeometryBufferDebugMode.OutlineNormal => "显示描边壳的世界空间法线。",
                HoGeometryBufferDebugMode.OutlineLinearDepth => "显示描边壳的线性视深。",
                HoGeometryBufferDebugMode.All => "平铺几何视图。",
                _ => "选择几何缓冲中的调试通道。"
            };
        }

        private static string DescribeMaterial(HoSurfaceBufferDebugMode mode)
        {
            string description = mode switch
            {
                HoSurfaceBufferDebugMode.All => "平铺材质视图。",
                HoSurfaceBufferDebugMode.Color => "显示材质底色。",
                HoSurfaceBufferDebugMode.Emission => "显示未经后处理的线性 HDR 自发光。",
                HoSurfaceBufferDebugMode.Depth => "显示不透明材质的线性视深。",
                HoSurfaceBufferDebugMode.GeometryAssociation => "绿为深度匹配，橙为深度不同，红为无材质写入。",
                HoSurfaceBufferDebugMode.Normal => "显示材质着色法线。",
                HoSurfaceBufferDebugMode.GeometryNormal => "显示未受法线贴图扰动的网格法线。",
                HoSurfaceBufferDebugMode.Material => "R 为光滑度，G 为金属度，B 为厚度。",
                HoSurfaceBufferDebugMode.Reflection => "显示材质反射率。",
                HoSurfaceBufferDebugMode.Classification => "R 为 SSS 档位，G 为曲率，B 为透射提示。",
                HoSurfaceBufferDebugMode.Owner => "显示材质身份与 Region Mask 匹配的结果。",
                HoSurfaceBufferDebugMode.ClassId => "显示材质类别。",
                HoSurfaceBufferDebugMode.SemanticOwner => "显示材质语义与 Region Mask 身份匹配的结果。",
                HoSurfaceBufferDebugMode.SemanticLanes => "平铺八个材质语义通道。",
                _ => "选择材质表面缓冲中的调试通道。"
            };
            return description + " 需要启用材质表面，几何视图优先显示。";
        }
    }
}
