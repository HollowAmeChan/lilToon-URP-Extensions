# Ho-SurfaceBuffer（SB）

本页记录 **Ho Geometry Buffer 的材质表面输出**。在 Renderer 的 Geometry Buffer 中配置材质表面队列和开关，在同名 Volume 查看表面调试。下文的 SB 指既有材质绘制、着色器绑定和字段协议。配置与升级见 [Ho Geometry Buffer](Ho-GeometryBuffer.md)。

## 材质数值按相机生成

**启用表面数据**允许 Geometry Buffer 生成数值、材质限定和逐样本关联所需的表面输入。数值绘制按相机请求执行。合并路径同时产出几何与材质数值，反射率、owner 和不透明设备深度共用一张附件。材质限定和逐样本关联根据各自的语义请求执行，只查询 Region Mask 遮罩的相机可以省略整趟数值绘制。

原有的 `SurfaceAttributes`、`SurfaceColor`、`SurfaceNormal` 和 `HighPrecisionSurfaceNormal` 请求也会触发数值绘制。Volume 的 **All** 调试同时请求数值和语义，单独查看语义通道或语义 owner 时只请求语义相关的输入。

自定义 Renderer Feature 在 `AddRenderPasses` 中确认本次相机会执行取样后，使用当前相机和自身实例声明材质数值请求。RenderGraph 在记录 Pass 时冻结需求，兼容路径可在 `OnCameraSetup` 冻结需求。

```csharp
using lilToon.URP.Extensions.AttributeComposite;

// In AddRenderPasses, after deciding this camera will read the material surface.
HoAttributeCompositeConsumerRegistry.DeclareForCamera(
    renderingData.cameraData.camera,
    this,
    "My material surface consumer",
    queries: null,
    resources: HoACDemandResources.MaterialSurface);
```

每个消费者在单次相机渲染中的声明按实例保存。需要其他资源时，在同一次调用中合并 flags。读取全局绑定时检查 `_HoSurfaceBufferActive`。未更新需求代码的旧效果可开启 **高级 → 始终输出材质数值**。该开关默认关闭，使用时仍需开启表面数据。

在 Render Graph Viewer 中，`Ho GB Unified Opaque` 表示已合并生成几何与材质数值。`Ho-SurfaceBuffer Surface` 表示兼容相机沿用独立的材质数值绘制。语义捕获与样本关联显示为独立 Pass。

独立材质数值路径的 **高级 → 复用相机深度** 默认关闭。开启后，可复用已由完整预通道写好的单采样相机深度，Graph 中显示为 `Ho-SurfaceBuffer Surface (Camera Depth)`。加载的数值表面材质如有模板测试、模板写入或使用未经核实的着色器，继续使用原独立深度。复用条件由每次相机渲染判断，开关本身不会发起深度预通道。

### SSS 的相机开关

Renderer 中的 **Ho SSS** 提供渲染能力。相机的 Volume 栈开启 **Ho SSS → 启用** 后，才会入队 SSS 并请求材质数值。SSS 关闭时，仍有 RT 或角色阴影等其他请求的相机会继续绘制材质表面。

从 Renderer 默认开启的版本升级时，在需要保留 SSS 的 Volume Profile 中只覆盖 **启用**，场景原有的扩散和透射参数继续由 Renderer 提供。若要保留整套现有项目的画面，可以把旧开启状态迁到项目的 URP 默认 Volume Profile，再用场景或局部 Volume 控制各机位。使用自定义默认 Profile 构建 Player 时，请在其中包含 Ho SSS 组件，供 Unity 注册类型。

### 无消费者的 GPU 测量

2026-12-03 使用 Unity 6000.3.15f1、RTX 4060 和羽啾保存机位。在隔离工程中保留几何与 Region Mask，关闭材质数值消费者，以相同的相机和渲染设置交替测试按需与强制生产。D3D12 的相机 GPU 时间来自原生 Profiler 时间戳。

| 分辨率 | 强制生产 GPU P50 / P95 | 按需 GPU P50 / P95 | P50 差值 |
| --- | --- | --- | --- |
| 1920 × 1080 | 2.95 / 4.59 ms | 2.33 / 3.49 ms | 0.62 ms |
| 3840 × 2160 | 8.01 / 9.90 ms | 6.32 / 8.72 ms | 1.70 ms |

按需模式在所有抽查帧均跳过数值 Pass 及其八个附件。D3D11 同样跳过数值 Pass，整台相机的 GPU 时间未表现出一致降幅。有 SSS 请求的对照组继续产出完整数值附件。

> **2026-11-25 静态化状态**：源码已切换为原生 ShaderLab / HLSL 维护。本轮已停止追加测试，GPU 对照、Player 和安装复开等完整验收未完成，未完成项不记为通过；历史记录仅代表其注明日期与范围。

> 调试架构更新：单视图与模块内 All 共用本模块 shader，并在最终后处理之后显示。DebugTile 已收缩为 APV 等外部系统入口；本文中原 DebugTile 接入要求由模块内 All 替代，见 [Ho-Debug.md](Ho-Debug.md)。

> **状态：已落地并稳定**（代码在 `Runtime/SurfaceBuffer/`，材质侧直接维护 lilToon 的 8 个普通 `Shader/lts*.shader`）。
> 本文是 **SB 的现行架构说明**：字段、名字、执行记录与冻结决议；§0 是流水线复核与勘误基线。
> 相关：`Ho-ObjectBuffer.md`、`Ho-AttributeComposite.md`（AC 面向合成与后处理；RT 按需直接读取已有 SB 输入）、`架构边界/MSAA.md`。
> **已删除的旧来源**：MetadataBuffer 的 `SurfaceColor` / `SurfaceData` / `ReflectionMaterial`（R6/R7 删除，见 `CHANGELOG.md`）。

表面数值 buffer：回答"表面是什么样"。**几何在 GB，身份与逐物体属性在 OB，合成在 AC。**

**2026-11-25 原生 Shader 维护入口**：8 个材质 Shader 直接声明
`HO_SURFACE_BUFFER`、`HO_SURFACE_SEMANTIC` 与关联语义 Pass，源码位于
lilToon `Shader/lts*.shader`。三个无现役消费者的旧共享 Pass provider 已退役。
共享实现继续使用 `lil_pass_surface_buffer.hlsl`、`lil_pass_surface_semantic.hlsl`、
`lil_pass_surface_correlated.hlsl` 和 `lil_pass_surface_common.hlsl`；静态功能集合在
`Shader/Includes/lil_feature_config.hlsl`。普通 `.shader` 是正式源码，旧 block/容器与生成菜单
不再参与安装或构建。这里的源码声明范围不改变 SB 的实际入队队列、透明参与规则、owner、
MRT 或 AC 关联协议。下文 R3 / R6 / R7 的 22 模板数量只描述当时执行过程。


**2026-10-19 零透明度输出规则**：普通透明片元的最终有效alpha为0时，在共享材质构建路径直接discard，不能仅把颜色或validity清零后继续写深度。数值MRT、Emission writer、owner、语义owner/lane与关联写入共用这项裁剪，后方有效表面应保留。规则不把Opaque的Color.a或折射强度直接当作透明度。GPU覆盖范围与边界见[审计](../Tests~/Infrastructure/ZeroAlpha/README.md)。

> **2026-10-07 数值面更新**：独立 Emission 已接入第 7 个 MRT（旧 0..5 索引不变），现为六张数值图 + owner。下文 R3 等执行记录中的“五张图 / 6 MRT”是旧实现记录，以本段与字段表为当前事实。Emission 可直接供 RT 消费，不要求经过 AC；SSS 本轮不扩展。
>
> 当前自发光契约为单层。Unity 6000.3.15f1 D3D12 RenderGraph GPU 验证覆盖 HDR、mask、组分混色分离、未登记/零发光 writer、cutout、全屏/平铺调试及开关/销毁。入口为 `HoSurfaceBufferEmissionValidation.Run`；`RunCompatibility` 需隔离工程定义 `URP_COMPATIBILITY_MODE`。

> **2026-10-08 深度与主表面关联**：SB 开始发布已有单采样深度附件，供 RT 等消费者验证 GB/SB 深度关联；不增加 MRT、不复制深度、不让 SB 生产端读取 GB。新增 `Depth` / `Geometry Association` 调试，规则见 §1.3。此决议替代旧记录中的“不发布深度”。

> **2026-10-08 两种法线与 RT 读取**：Normal.RG 保留着色法线，原预留 BA 写入未经过 normal map 的网格法线；Material.A 写该组分可用标记。Normal 格式/MRT 数量不变。GB 的 lilToon 法线实际也含 normal map/Tesion，不能当作通用无扰动几何法线。共享读取接口见 [RT 主表面契约](Ho-RT.md#primary-surface)。

> **2026-10-10 RT 法线精度**：启用且实际入队的 Ho-RTDI / Ho-RTGI 通过现有 camera demand 声明 `HighPrecisionSurfaceNormal`。SB 原 Normal 附件优先用 RGBA16 UNorm，再回退 RGBA16F；两者不可用时保留紧凑 UNorm 回退。没有该请求时继续 RGBA8。编码、纹理名和七个 MRT 不变，不创建第二份法线或请求 AC 的 normal copy/语义 lane。16-bit 附件比 RGBA8 多4 B/像素，720p/1080p约3.52/7.91 MiB；各相机请求独立。详见 [DI 曲面测量](RTDI/技术/Ho-RTDI-NRD.md)。



> **落地状态（R3-sb，数值面 + 语义 lane 本轮）**：SB 的**数值面**已经可以跑：
> - 已落地：`Runtime/SurfaceBuffer/`（feature + 数值 pass + 语义 lane pass + 资源集 + 格式工具 + Volume/调试直出）、材质侧 `lil_pass_surface_buffer.hlsl` / `lil_pass_surface_semantic.hlsl`（两者共用 `lil_pass_surface_common.hlsl` 的几何 + alpha clip 前半段）与当时 22 个 URP lilblock 的 `LightMode=HoSurfaceBuffer` / `HoSurfaceSemantic` 两个 pass（模板数为 R3 历史记录；现行入口见下段）、5 个新材质属性（`_HoSurfaceThickness` / `_HoSurfaceCurvature` / `_HoSurfaceTransmittanceHint` / `_HoSurfaceMaterialClassId` / `_HoSemanticWeight`）。
> - **owner 用两个字节（RGBA8 的 R/G）承载 16-bit IdentityId**（规划写的是 `R16_UINT`，此处按可采样性改）：0..65535 逐值精确，且消费端仍是普通浮点采样；`R16_UINT` 需要整数纹理通道，会污染所有消费端。语义 lane 的 owner 同布局。
> - **透明不生产**：队列上限压在上不透明段末尾（`GeometryLast`），对应 §0.5 的第三种策略（"对 transparent 不生产"）；其余两种策略等定了再放开。
> - **语义 lane（§0.4 的 8-lane 档）已落地，但读端走单采样**：材质侧 `HoSurfaceSemantic` 逐像素写 `owner + 8 条 (SemanticId, value)`（4 张 RGBA8，5 MRT + 自用深度），AC 用**普通采样**读、按 catalog 的 `sourceMode` 合成（默认 `Intersection`：表面侧只能收窄 / 细化）。**SB 只覆盖 OB 语义**——材质先按 palette 表读自己 renderer 的物体位，只写它真有的那几位，lane → SemanticId / 物体位掩码由 `HoSemanticSchema` 上传，材质侧是 `_HoSemanticWeight`（0..1）× 可选的 `_HoSemanticWeightTex`（R 通道，**要显式打开 `_HO_SEMANTIC_MASK`** 才采样 —— 老材质没有这张图，无条件采样会读到未定义的绑定）。
>   **为什么读端是单采样**：让 AC 按 `Texture2DMS` + `Load` 读 SB 的 MSAA lane 时，坐标 / 采样数 / `bindMS` 任何一处对不上都会**静默**读出邻域或旧 sample（实测表现：池子整片均匀、无形状，角色移动时局部拖影）。2026-10-06 Scalar V1 已按此形态实现 owner/共享权重关联；逐 lane 独立细分仍待实现。形态为"**SB 自己按 MSAA 渲染 → 自己 resolve 成单采样 lane → 再发布**"。
> - **消费者与登记都已收口**：SSS 的覆盖率改吃 AC 总覆盖率、ScreenProcess 的图层遮罩改吃角色覆盖率、DebugTile 与 Volume 的五张图 / owner / 语义 lane 视图都在；MB 的 surface 族与 MB 本体已整块删除（§3）。
> - **验收口径**：owner 视图（调试模式 6）绿 = 与 OB 层 0 对齐、红 = 不一致或没人写、洋红 = OB 没产出；五张图与 AC 门面（`HoAC_Attribute`）在同一像素上取值一致。
> - **SRP Batcher**：`_HoSurface*` / `_HoSSS*` / `_HoSemanticWeight` 已按规划并进 `UnityPerMaterial`
>   （写在各 pass 里的那份全局声明会破坏 SRP Batcher 兼容性 —— 这条坑已经填掉）。

---

## 0. 流水线复核与 P0 勘误（2026-09-20）

### 0.1 SB 用 SurfaceOwner 表达显式 validity

规划同时声明“0 是合法表面值”、“不写 `subjectValid`”、“valid 由 OB/AC 表达”，但 GB/OB/SB producer 又被定义为互不读。这要求必须冻结一条可验证的对齐契约：

- OB 身份 layer 0 与 SB 表面值必须代表同一个前表面，使用同一 camera descriptor、layer/render-queue filter、clip/dissolve/cull 和深度胜出规则。
- SB 数值 pass 同时写 **internal `_HoSurfaceBufferOwnerTexture`**（RGBA8 的两个字节），内容是该表面的 16-bit IdentityId。0 = 无登记身份；独立 writer 由 `Emission.a` 表达，不能再用 owner=0 推断没写。数值 RT 中的 0 始终是合法值。
- AC 只在 `SurfaceOwner == OB ranked layer 0 IdentityId` 时接受 SB 数值；不匹配使用属性 fallback 并写 alignment diagnostic。
- Texture-level valid（这张图本帧是否存在）与 pixel-level valid（这个像素是否有 writer）必须分开。

### 0.2 Classification 四通道冻结

当前 shader 在 SSS 启用时把 `_HoSSSProfileId` 写入 MB `surfaceData.b`，否则才写 `_HoMetadataBufferMaterialClass` 的 hash-like 标量。而 SSS 消费端明确把该 byte 当 profile ID 精确比较。因此 SB 不能把 `Classification.r` 同时冻结为通用 `materialClass` 和 SSS profile。

冻结为：`R=sssProfileIdByte`、`G=curvatureHint`、`B=transmittanceHint`、`A=materialClassIdByte`。profile 与通用 class 都是精确 byte ID，采样后用 `round(v*255)` 还原；G/B 是连续 UNORM 值。

### 0.3 “不用 MPB”与当时的 `_HoMetadataBuffer*` 来源相互矛盾（历史记录）

- thickness 规划仍与 `_HoMetadataBufferThickness` 取 max；curvature/transmittance/materialClass 的当前来源也是 `HoMetadataBufferSubject` MPB。
- 如果 SB 禁止 MPB 并且不再新增 `_HoMetadataBuffer*`，就至少要冻结新的材质侧 `_HoSurfaceThickness`、`_HoSurfaceCurvature`、`_HoSurfaceTransmittanceHint`，以及 classification/profile 的最终名字。
- `_HoSSSThicknessScale` 是缩放参数，不是独立 thickness fallback 的替代品。

新材质侧名字冻结为 `_HoSurfaceThickness`、`_HoSurfaceCurvature`、`_HoSurfaceTransmittanceHint`、`_HoSurfaceMaterialClassId`；SSS profile 复用 `_HoSSSProfileId`。

### 0.4 SB surface semantic sample 与 batching

- SB 的语义 pass 与数值 pass 分开，因为附件集合不同（5 个 MRT vs 6 个），不能并成一趟。
- 每个 lane 逐像素写 `(SemanticId,value)`；ID=0 是未写，ID=声明值且 value=0 是显式 0。一张 RGBA8 存两个 lane（单采样）。
- 同时写 `_HoSurfaceSemanticOwnerTexture`（RGBA8 两个字节 = 16-bit IdentityId）。旧的像素合成不检查语义 owner；Scalar V1 在对应样本上匹配任一 OB ranked owner 后归约。数值面的 layer-0 validity 是独立规则。
- 4 lane = owner + 2 RT；8 lane = owner + 4 RT；16 lane = 两个 8-lane batch，每 batch 都重写 owner + 4 RT。每趟最多 5 MRT。
- 中间图命名为 `_HoSurfaceSemanticOwnerMS`、`_HoSurfaceSemanticLane{0..7}MS`；都是 internal RenderGraph 句柄，不发布给业务消费者。

### 0.5 透明表面必须单独定义

“opaque/cutout 写 depth，transparent 只 ZTest 后叠加”不足以定义逐像素表面真值：多层透明的 roughness/normal/classification 不能用普通 alpha blend 得到唯一表面。SB 必须为每个字段选择一个策略：前表面近似、按 alpha 预乘合成，或对 transparent 不生产。在此之前不得把 SB 语义泛化为“最终画面的表面真值”。

---

## 1. 字段（冻结）

| 纹理 | 通道 | 语义 | 格式 | 生产端 | 消费端 |
| --- | --- | --- | --- | --- | --- |
| `Color` | `rgb` | linear HDR base color，producer 不钳制；**无 coverage 语义** | RGBA16F | 材质 | 角色特化·脸色扩散、SSS、PLR、AOV `diffuse_albedo` |
| `Normal` | `rg` | `octa(shadingNormal)`——**含法线贴图的着色法线** | RGBA8；RT 请求时优先 RGBA16 UNorm | 材质 | PBR 光照、SSR 反射方向、一切吃法线贴图的效果 |
| | `ba` | `octa(meshNormalWS)`——顶点路径之后插值的网格法线，不经过 normal map | | | RT 主表面读取；不是逐三角形 flat face normal |
| `Material` | `r` | **`perceptualRoughness`**（不是 linear roughness） | RGBA8 | 材质 | PLR / SSR / Probe |
| | `g` | `metallic` | | | PLR / PBR |
| | `b` | `thickness` | | | SSS / 透射 |
| | `a` | `meshNormalAvailable`：1 表示 Normal.BA 已写上述网格法线；旧/自定义 writer 未提供则为 0 | | | RT 读取端拒绝不完整布局 |
| `Reflection` | `r` | `reflectance`（F0 的标量近似） | RGBA8 | 材质 | PLR / SSR / Probe |
| | `g` | 保留 | | | |
| | `ba` | 备用 | | | |
| `Classification` | `r` | `sssProfileIdByte` | RGBA8 | 材质 | SSS（经 AC） |
| | `g` | `curvature` | | | SSS |
| | `b` | `transmittanceHint` | | | SSS |
| | `a` | `materialClassIdByte` | | | ScreenProcess / 其他分类消费者（经 AC） |
| `SurfaceSemantic` | 成对 | 每 lane `(SemanticId,value)`，两 lane / RGBA8；另有 owner（16-bit IdentityId 两字节） | RGBA8 ×4 + RGBA8 owner（单采样） | 材质 | 只给 AC semantic resolve |
| `Emission` | `rgb` / `a` | 材质自发光的线性 HDR 加权贡献 / surface writer（写入=1，清屏=0） | RGBA16F（可回退 RGBA32F，不能 UNORM） | 材质 | RT 输入准备、独立调试 |
| `DepthTexture` | `r` | SB 本次绘制的 raw device depth，借用已有附件，不是线性深度或独立 MRT | 原有单采样 depth-stencil | SB 深度测试 | 主表面关联、位置重建前的验证 |

- SurfaceSemantic 承接材质逐像素的具名 SemanticId/value，不做导出源；SB 只使用 `HoSemanticSchema` 声明的 ID/lane。AC 在 sample 级合成后才产生对外 Selection coverage。
- SB `Normal.rg` 是着色法线，`Normal.ba` 是无 normal map 的插值网格法线；均按材质现有 `_FlipNormal` / facing 约定翻转。GB 的 lilToon `RGB` 也经过 normal map/Tesion，fallback 则输出无贴图的网格法线，不能统一作为 RT 的无扰动法线。
- `Emission.rgb` 为唯一自发光组分的 `sampledColor * blendWeight`，保留大于 1 的 HDR 值；不包含 Rim、MatCap、高光或溶解边缘。`_EmissionBlendMode` 仍用于 forward 的最终混色，不用于把底色混入独立输出。
- SB 在光照前输出材质组分：主色混合使用当前 SB 主色，荧光的入射光门控固定为中性 1；原 forward 继续使用原来的 `fd.invLighting`，显示行为不变。Emission 不宣称是完整最终画面的差值。
- `Emission.a` 是本次表面 pass 确实写入的标记，与 OB 身份无关；未登记对象也可为 1，黑色且 A=1 是合法零发光。不是透明覆盖率。现有 AC 的 owner 对齐规则没有改变。

### 1.1 换算与开关（冻结）

```text
roughness = perceptualRoughness²
F0        = lerp(reflectance, saturate(baseColor), metallic)
_UseReflection = 0                → 所有 reflection strength 归零
```

### 1.2 约束（冻结）

- **发布已有深度附件，不生产新几何图**；SB 深度仅表示自身 opaque/cutout 绘制集合中的最近表面，不保证与 GB 或最终相机前表面一致。透明不生产数值，owner 保留现有身份关联职责。
- **GB / OB / SB 数值生产并列**。明确例外：SB Scalar V1 关联归约读取 OB 原始身份样本及 ranked 身份，在 producer 侧完成配对；普通数值 pass 不增加该依赖。
- **不与别的语义打包**：几何 → GB，效果调参 → 材质轻量参数，屏幕空间产物 → 各效果自己的通道。
- 采样 **Point**（材质值属于最近的那个面）。
- `Color.a` 不承载覆盖率；覆盖率只有 OB/AC 一个来源。

### 1.3 主表面深度关联

RenderGraph 直接借用 `HoSurfaceBufferRenderGraphResources.depthTexture`。全局名称为 `_HoSurfaceBufferDepthTexture`，有效性与 `_HoSurfaceBufferActive` 一起使用。跳过生产时清有效性并绑定黑色。读取时声明 `UseTexture(Read)`，深度借用现有的单采样附件。

`HoSurfaceAssociationInputs.Read` 为 raster 消费者登记并借用 SB depth/Emission writer、GB depth/normalDepth；`Bind` 显式绑定共享 HLSL `HoSurfaceAssociation.hlsl` 的输入。兼容模式使用 `BindCompatibility`，从实际生产者的 CPU 资源记录取句柄，不用 CPU `Shader.GetGlobalTexture` 推断 GPU 发布结果。

`HoSurfaceAssociationStatus(uv, out surfaceEyeDepth)` 的状态：

| 值 | 含义 | Geometry Association 调试 |
| --- | --- | --- |
| 0 | 当前相机缺少 SB 或 GB 所需输入 | 洋红 |
| 1 | 无 SB writer | 红 |
| 2 | SB 有 writer，但 GB 无几何 | 蓝 |
| 3 | 分辨率、纹理维度/层数或取样位置域不能确认一致 | 黄 |
| 4 | 两份深度不一致 | 橙 |
| 5 | 同取样域内深度一致 | 绿 |
| 6 | UV 越界 | 洋红 |

只把状态 5 当作本检查的成功结果；OB 未登记、黑色、零 roughness/metallic/emission 都不影响 writer。取样域检查优先于逐像素读取；深度使用 point、mip 0，按相机透视/正交及 reversed-Z 约定转换到眼空间，比较容差为 `max(0.0001, abs(depth)*0.00001)`。`surfaceEyeDepth` 仅在状态 4/5 时填充，其他状态为 0，不能当作有效近表面。

**首版限制**：只确认相同分辨率、维度与层数的单采样中心域。GB 的 MSAA resolve 选择最近 sample，不能把它冒充 SB 的中心 sample；当前返回状态 3，不插值、不放宽容差。GB/SB 同时随相机 render scale 缩放且取样域一致时可以通过。后续支持 MSAA 或异分辨率须增加明确的采样关联规则。

深度一致不等于 primitive 身份证明；共面重叠无法由深度区分。GB 未表示的几何、透明/OIT 与最终相机表面域也不由这个函数补齐。未来 RT 消费者仍须确定自身 opaque/cutout 支持域，世界空间 AS 身份单独管理。此检查不改变已有 AC 的 owner 对齐策略。

`Depth` 调试使用线性眼空间 `depth/(1+depth)` 显示，无 writer 为暗红。验证入口 `HoSurfaceAssociationValidation.Run` / `RunCompatibility`，辅助 feature 通过空 `SupportedOnRenderer` 从添加菜单隐藏。

---

## 2. 名字（冻结）

### 2.1 全局纹理名

| 名字 | 谁在写 |
| --- | --- |
| `_HoSurfaceBufferColorTexture` | SB 数值 pass：`fd.col`（线性 HDR 主色） |
| `_HoSurfaceBufferEmissionTexture` | SB 数值 pass：专用自发光组分，RGB=HDR 贡献，A=writer |
| `_HoSurfaceBufferNormalTexture` | 同上：着色法线 octa RG |
| `_HoSurfaceBufferMaterialTexture` | 同上：`perceptualRoughness` / `metallic` / `thickness` |
| `_HoSurfaceBufferReflectionTexture` | 同上：`reflectance` / `plrStrength` |
| `_HoSurfaceBufferClassificationTexture` | 同上：`sssProfileId` / `curvatureHint` / `transmittanceHint` / `materialClassId` |
| `_HoSurfaceBufferOwnerTexture` | 同上（internal）：pixel validity / 与 OB 层 0 对齐的键 |
| `_HoSurfaceSemanticOwnerTexture` / `_HoSurfaceSemanticLane{0..3}Texture` | SB 语义 pass（单采样，逐像素） |

契约通道名走契约 v2 的点分家族名，不在这里定。**桥接期已经结束**：MB 的 `SurfaceColor` / `SurfaceData` /
`ReflectionMaterial` 三个来源在 R6/R7 里随 MB 一起删除，五张图现在只有 SB 一个写者（当时的通道对照见
`CHANGELOG.md` 的 R6/R7 条目）。

### 2.2 材质侧属性名

| SB 字段 | 材质侧名字 | 状态 |
| --- | --- | --- |
| 平滑度 / 金属度 | `_Smoothness` / `_Metallic`（及贴图） | 已有 |
| `Material.b` = `thickness` | `_SSSThicknessMap.r` 链 + `_HoSSSThicknessScale`；无贴图/非 SSS fallback 改为 `_HoSurfaceThickness`，不再读 `_HoMetadataBufferThickness` | `_HoSurfaceThickness` **新增** |
| `Classification.r` = `sssProfileIdByte` | `_HoSSSProfileId` | 已有 |
| `Classification.b` = `transmittanceHint` | `_HoSurfaceTransmittanceHint`；是否由 `_HoSSSTransmissionStrength/Radius` 派生作为 bridge 需单独记录 | **新增** |
| `Classification.g` = `curvatureHint` | `_HoSurfaceCurvature` | **新增** |
| `Classification.a` = `materialClassIdByte` | `_HoSurfaceMaterialClassId` | **新增** |
| 语义 lane 的值（权重） | `_HoSemanticWeight`（标量 0..1，默认 1）× `_HoSemanticWeightTex`（遮罩，R 通道；不填 = 白） | **新增**（规划 §2.3 的"材质可写语义"落点；**不新增语义名字**，lane 用物体位那 8 条） |
| `Color.rgb` | `fd.col`——lilToon 主色链（主色 × `_MainTex`，两/三层叠加已在其中），**不是单独采样 `_MainTex`** | 已有 |

### 2.3 命名规则（冻结）

- SB 的材质参数一律用 **`_HoSSS*` / `_HoSurface*` 前缀**；`_HoMetadataBuffer*` 那套已随 MetadataBuffer 删除。
- **不用 MPB**（决策 13：MPB 破坏 SRP Batcher）。曲率、`materialClass`、`transmittanceHint` 靠材质参数
  （`_HoSurfaceCurvature` / `_HoSurfaceMaterialClassId` / `_HoSurfaceTransmittanceHint`），不走逐 renderer 覆盖。
- Volume：**`HoSurfaceBufferVolume`**（调试入口）；UI 按 `Ho-UI_风格规范.md`——**调试在 Volume，feature 只放高级设置 + 兜底默认值**。

---

## 3. 执行

> **R6 / R7 checklist：已完成（MB 已整块删除）**
>
> 跨两仓按序走完，每一步都过了 `check_compile` / `check_shaders`（lilToon 侧另加
> `check_compile_liltoon.ps1`），提交记录见 `CHANGELOG.md` 的 R6-1 / R6-2 / R7-1 … R7-5：
>
> 1. **删 SurfaceColor 那一趟**（含只为它而活的 `MBufferDepth`）：22 个 lilblock 的该 pass、
>    `fragMetadataBufferSurfaceColor` 与它的 resolve 函数、C# 的 ShaderTagId / RT / draw list / clear pass /
>    兼容绑定 / `SurfaceColor*` 常量 / debug 模式与视图条目。
> 2. **删主 pass 的 SurfaceData / ReflectionMaterial 槽**：输出去掉两槽、布局重编号为
>    `0 MaskId / 1 Custom0 / 2 ObjectCustom0 / 3 ObjectCustom1`（**6 → 4 MRT**，D3D 要求附件从 0 连续）。
> 3. **重编号 debug 枚举**：去 surface 六项后重排成
>    `1 Mask / 2 Id / 3 Flags / 4..7 Custom0-3 / 8..15 ObjectCustom0-7 / 16..19 RSUV`，
>    枚举、`mode == N` 字面量、视图登记表三处同步改（DebugTile 的 `HoDebugViewRenderKind` 同时重排）。
> 4. **消费者换源**（换完才敢删本体）：SSS 的覆盖率 → `HoAC_TotalCoverage`；ScreenProcess 的图层遮罩 →
>    角色覆盖率（并顺手修好恒为 0 的 texel size）；DebugTile 的 MB 格退役、PLR 格改用 OB/SB。
> 5. **删本体**：`Runtime/MetadataBuffer/` 与 `Editor/MetadataBuffer/` 整目录（含三个 shader）、lilToon 侧
>    `HO_METADATA_BUFFER` pass 与 `_HoMetadataBuffer*` 材质属性 / inspector 分节；`HoFaceAxis` 搬到 OB。
>
> **留下来给下一轮的**：lilPBR（第三仓）的 MB pass 与属性没动（MB 没了以后那趟永远不会被绘制）；
> 资产里 5 个挂着 `HoMetadataBufferGroup` 的旧场景保留 Missing Script。


| 步骤 | 内容 | 验收 |
| --- | --- | --- |
| **1** | 名字进契约 v2（§3 模板 + §5 变更记录） | ✅ 五张数值纹理 + internal SurfaceOwner 按 §2.1 定名；语义 lane 是单采样 4 张 RGBA8（见 §0.4） |
| **2** | feature 骨架：单采样数值 pass + 自用深度 + RG/兼容两条路径 | ✅ 数值 pass + 语义 lane pass 都已落地；16-lane 分批未做（词表只有 8 位，用不上） |
| **3** | 落地 `Color` + `Material` + `Reflection` + `Normal` + `Classification` | ✅ 五张一次写全 |
| **4** | 反射侧停止新增 Target5 消费者 | ✅ PLR 的 mask 已改读 OB 覆盖率、材质数值改读 SB（经 AC 门面） |
| **5** | 迁 `Classification`（R=profile ID、G=curvatureHint、B=transmittanceHint、A=materialClass ID） | ✅ SSS 的 profile 精确 byte 比较不变；通用 class 不再与 profile 混用 |
| **6** | 与 OB/AC 一起删 MetadataBuffer | ✅ R6-1/R6-2/R7-1…R7-5 走完，MB 代码整块删除 |
| **全程** | 五张数值图、SurfaceOwner/对齐错误、每个 semantic lane 的 ID/value/written 都进 `HoDebugViewRegistry` / DebugTile | ✅ 五张 + owner + 语义 lane 都有整屏调试与 DebugTile 格子 |

---

## 4. 冻结决议

1. `Material` 与 `Reflection` **不并**（各自一张 RT）。
2. `Normal` **只存着色法线**（`octa`，含法线贴图）；几何法线留在 GB。
3. `Emission` **登记为占位**：契约留名，不分配通道、不阻塞本轮。
4. SurfaceSemantic 逐像素写 `(SemanticId,value)` + owner IdentityId；AC 在 resolve 时与 object 语义合成。ID=0 是未写，ID!=0/value=0 是显式 0。
5. Classification 冻结为 `sssProfileIdByte / curvatureHint / transmittanceHint / materialClassIdByte`。
6. `plrStrength` 材质侧是 `Range(0,1)` ⇒ **8 bit 足够**。
7. 表面色来源 = **`fd.col`**（lilToon 主色链）。
8. 数值 RT 不预乘 `subjectValid`；用 `_HoSurfaceBufferOwnerTexture` 的 16-bit owner 校验 pixel validity 与 OB layer-0 对齐。
9. 0 是合法值；数值 pass 用 owner=0 表示未写，semantic pass 用 SemanticId=0 表示未写。
10. 对外只发布 `Color/Normal/Material/Reflection/Classification`；SurfaceOwner 与 semantic owner/lane 纹理是 AC 依赖的 internal ContextItem 句柄（单采样）。
11. **材质侧参数**：新增 `_HoSurfaceThickness`、`_HoSurfaceCurvature`、`_HoSurfaceTransmittanceHint`、`_HoSurfaceMaterialClassId`，profile 复用 `_HoSSSProfileId`；**不用 MPB**（会破坏 SRP Batcher）。
12. 通道一律用 SB 纹理名（`target` / `Target5` 这类 slot 号是桥接期叫法，随 MB 的删除一起作废）。
13. **调试与登记是落地的一部分**：五张数值图、owner alignment 与每个 surface semantic lane 都有 debug 视图。
14. **UI 按 `Ho-UI_风格规范.md`**：调试入口在 **`HoSurfaceBufferVolume`**，feature 里只放高级设置 + 兜底默认值。

## 7. Scalar V1 关联（2026-10-06）

`enableCorrelatedSemantics` 默认为开。新增 `HoSurfaceCorrelatedV1` 捕获 RGBA8 owner/weight/written，私有深度与 OB 实际 N 一致；专用三 MRT 归约输出 RGBA16F W/V 与 RGBA8 status。发布的是单采样 owner 统计，业务消费者不读取 raw MSAA。旧数值面与单采样语义捕获本轮保留。支持域、fallback、writer 协议和性能成本详见 [关联契约](计划/Ho-AC-SemanticPrecision-Contract.md)。
