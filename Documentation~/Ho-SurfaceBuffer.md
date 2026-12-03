# Geometry Buffer 材质表面

在 Renderer Data 添加 **Ho Geometry Buffer**，在同名 Volume 启用模块和材质表面。Region Mask 管理身份、具名遮罩、材质限定和逐样本关联。SSS、RT 与角色阴影按相机请求合适的输入。 [Geometry Buffer](Ho-GeometryBuffer.md) · [Region Mask](Ho-ObjectBuffer.md)

## 材质数值按相机生成

开启 **材质表面** 允许当前相机按需生产材质数值。有数值需求时，`Ho GB Unified Opaque` 对不透明和裁切材质执行一次 `HoGeometrySurfaceUnified` 绘制，同时写几何和材质。只用几何或 Region Mask 的相机可以跳过数值绘制。旧自定义效果也可用 Volume 中的 **始终输出材质数值** 强制生产。

材质数值使用全视口、全分辨率、单采样的 Base Render Graph 相机。XR、动态分辨率和 Overlay 不在数值生产的支持范围内。几何与表面必须使用相同的事件、层和队列下限，表面队列上限固定在 GeometryLast；设备须支持七个颜色附件和所用格式。无材质数值时仍可使用 Geometry Buffer 的几何输出。

自定义 Feature 在 `AddRenderPasses` 决定本相机确实会读取后，声明本次需求。需要多个资源时在同一次调用中合并 flags。RTDI / RTGI 可请求 `HighPrecisionSurfaceNormal`，把法线附件从紧凑格式提升到可用的 RGBA16 UNorm 或 RGBA16F。读取数值全局纹理前检查 `_HoSurfaceBufferActive`。

```csharp
using lilToon.URP.Extensions.AttributeComposite;

HoAttributeCompositeConsumerRegistry.DeclareForCamera(
    renderingData.cameraData.camera,
    this,
    "My material surface consumer",
    queries: null,
    resources: HoACDemandResources.MaterialSurface);
```

## 输出布局

| 颜色附件 | 内容 |
| --- | --- |
| 0 Color | RGB 材质底色 |
| 1 Normal | RG 为八面体编码的着色法线，BA 为八面体编码的网格法线 |
| 2 Material | RGBA 为感知粗糙度、金属度、厚度、网格法线有效标志 |
| 3 Packed | RGBA32F。R 为反射率，GB 为 16 位 owner 的两个归一化字节，A 为不透明表面设备深度 |
| 4 Classification | RGBA 为 SSS profile ID、曲率、透射提示、材质类别 ID |
| 5 Emission | RGB 为 HDR 自发光，A 表示有效材质写入。owner 为 0 时也可写入 |
| 6 NormalDepth | RGB 为编码世界法线，A 为几何线性视深 |

显式声明几何覆盖的材质可以随后参与 `Ho GB Authored Geometry Coverage`，只写几何。透明前景可以遮挡几何，后方不透明材质的深度和各项数值仍保留。需要确认几何与材质来自同一表面时，使用 `HoSurfaceAssociationStatus` 作深度关联。不要将 Packed.A 视为覆盖绘制之后的几何深度。

反射率、owner 和材质深度的现有 `_HoSurfaceBuffer*` 全局名绑定同一张 Packed 纹理。自定义 shader 通过 `HoSurfaceNumericPacking.hlsl` 的函数解包。已有 Volume 的脚本 GUID 和调试字段继续有效，在 Inspector 中通过 **Ho Geometry Buffer** 查看。

## SSS 与遮罩

相机的 Volume 栈启用 **Ho SSS → 启用** 时，SSS 才入队并请求材质数值。已有 Renderer 上的扩散和透射配置仍作为输入。若 SSS 已关闭，RT 或角色阴影等其他效果仍可发出各自的请求。Region Mask 的材质限定与逐样本关联拥有独立的需求，使用其自身的调试和结果接口。
