# PLR（Planar Reflection）

## 静态不透明表面的平面反射探针

在场景中放置带有「Ho 平面反射探针」的物体。一台镜像相机可给多块地板共用反射图。探针通过相机回调调度，用包内接收材质提交叠加绘制，原 Renderer 的材质槽保持原样。

1. 把探针放到镜面上。Transform 的位置和本地 Y 轴定义镜面。本地 X／Z 方向的影响半径覆盖所有绑定接收面，本地 Y 半径设置镜面两侧各自的厚度。半径使用世界单位，Transform 的缩放不参与计算。
2. 在「接收面」中逐个指定 MeshRenderer、源材质槽和子网格。普通单槽地板两项索引用 0。同一子网格使用一个探针绑定。
3. 设置反射层、清屏、分辨率和更新帧间隔。「捕获时隐藏接收面」默认从镜像相机隐藏接收网格。需要某个网格的底材质留在倒影里时，在接收条目开启「捕获时保留底网格」。镜像相机始终跳过接收叠加。
4. Environment_URP 底材质的底色、法线、PBR、AO 和环境反射权重会在探针启用时同步。修改底材质后可点击「从来源材质同步」，脚本也可以调用 `SynchronizeReceivers()`。反射强度、色调和淡出导入一次，此后在接收条目维护。

台阶可在影响厚度内共用一个源，接近边界逐渐淡出，陡直表面由几何法线过滤。手动创建的接收条目按网格实际位置投影。开启「沿视线投到镜面」可让微微高低不齐的地板对齐到同一个倒影，迁移旧表面时会开启这一选项。不同高度需要各自准确倒影时，分别放置探针。

每台源相机每帧最多使用三个探针并发起三次新捕获。缓存复用占使用名额。只有实际可见、在范围内且具备有效接收绑定的地板会使探针入选。先比较优先级，再比较屏幕覆盖。Scene View 可独立启用预览。

### 检查无反射或迁移旧地板

- 先确认底材质为写深度的普通不透明材质。当前接收支持具备 MeshFilter 的 MeshRenderer。静态合批、裁切、透明和变形接收沿用各自原路径。标记为静态的地板可仅关闭 Batching Static。
- 在探针 Inspector 查看所选相机的候选数、入选数、捕获数、缓存和接收绘制数，以及当前探针的反射颜色预览。新场景里的普通地板只需探针和接收绑定。
- 在「HoLil → 平面反射 → 迁移旧表面」选中旧 Surface 后执行「只读预检」。留空「现有探针」会按旧镜面新建。共用镜面时显式选择现有探针，追加条目默认把底网格留在镜像里。只有开启「允许扩展现有探针的影响范围」才会扩大已有探针。
- 迁移前确保目标材质槽的旧平面反射开关已关闭。旧材质还被其他场景使用时，只为迁移槽复制一份。成功转换会停用旧 Surface 并保留其字段，可撤销。回退时同时恢复旧 Surface、材质槽和旧接收开关。

示例与复跑记录见 [共享探针](../Tests~/PlanarReflection/P1/README.md)、[预算与厚度](../Tests~/PlanarReflection/P2/README.md)和[旧表面迁移](../Tests~/PlanarReflection/P3/README.md)。

## 兼容路径

PLR 为水面、光滑地面、玻璃和镜子生成镜像相机反射源。它只生产 radiance source，不决定材质最终反射强度；最终消费必须结合 roughness、metallic、reflectance/F0、Fresnel 和接收 mask。

当前 opaque lilToon ForwardLit 已直接消费 source；fullscreen composite 只保留给水面/OIT、调试或明确声明的特殊材质，并且默认关闭。

PLR 的 PBR 材质路径只支持完整 lilToon Forward，不接入 lilToonLite/Gem；本管线不为低质量材质变体维护另一套反射模型。

## 快速设置

1. 按管线总览的列表顺序放置 PLR（Atmosphere 后、GeometryBuffer 前）。镜像源在 `beginCameraRendering` 生成；特殊合成和调试在 GB/OB/SB/AC 产出之后执行，不能用 Feature 列表位置代替 pass 时序。
2. 启用 `Ho-PlanarReflection` Renderer Feature，在需要透明/OIT 合成时才打开 `启用特殊表面后处理合成`。
3. 在水面、镜面或光滑地面 renderer 上添加 `Ho-PlanarReflection Surface`。
4. 设置反射层遮罩，通常排除接收平面自身；按需要设置分辨率、更新帧间隔、裁剪和 Scene View 开关。
5. opaque ForwardLit 只依赖 surface 写入的 source 与 `_UsePlanarReflection`；特殊 fullscreen 路径还要求材质拥有 `HoGeometryBuffer` pass 与 SB 的材质 pass（`HO_SURFACE_BUFFER`，22 个 lilToon URP lilblock 都带）。
6. 特殊合成与材质调试还需要 GB、OB、SB、AC，以及接收 Renderer 的 `HoObjectBufferGroup` 身份。没有身份时，SB owner=0，AC 返回空遮罩；仅把 Feature 填进列表不能赋予物件身份。场景物件使用 `tags=None`，不要添加角色标签。

## Surface 参数

| 参数 | 语义 |
| --- | --- |
| `目标渲染器` | 接收 property block 的 renderer；留空使用当前 GameObject 的 Renderer |
| `反射平面锚点` | 平面位置取 Transform.position，法线取 Transform.up |
| `反射层遮罩` | 镜像相机的 culling mask |
| `反射分辨率` | color-only source 的宽度；高度按源相机宽高比计算 |
| `反射中隐藏本体` | 生成 source 时临时关闭目标 renderer |
| `更新帧间隔` | 大于 1 时复用上次 source |
| `使用平面裁剪` / `裁剪平面偏移` | oblique clip plane 及其偏移 |
| `复制相机清屏设置` | 是否复制源相机 clear flags 和背景色 |

镜像相机仍使用带 depth/stencil 的 HDR target；渲染后复制到不带 depth/stencil 的 color-only RT，并通过逐级 13-tap tent downsample 生成完整 HDR 预过滤 mip chain。后者才是对外发布的 PLR source，ForwardLit 用 perceptual roughness 选择 mip；预过滤 shader 缺失时才回退到 Unity `GenerateMips`。

## 运行时边界

```text
beginCameraRendering
  -> 选择有效 surface
  -> 镜像 source camera
  -> oblique clip + GL.invertCulling
  -> RenderSingleCamera
  -> 发布 color-only source 与有效性参数
```

递归相机、Reflection/Preview 相机、被禁用的 Game/Scene View 或超过 `每相机最大表面数` 时跳过 surface，并把 `_UsePlanarReflection` 清零。ForwardLit 通过每个 Renderer 的 PropertyBlock 读取各自 source，因此支持多个 surface；特殊 fullscreen 路径仍只有一个全局 source，在 source id/PLR 专用 receiver RT 落地前，多于一个有效 surface 时会自动关闭特殊合成。

### GTAO 相机隔离

目前 GTAO 和 GeometryBuffer 只处理 Game / Scene View，相机反射捕获没有独立的实时 GTAO。PLR 在捕获期间将 `_HoAOAvailable` 置零、`_HoAOTexture` 绑定为全白；完成后恢复调用前的 AO 纹理、有效标记和 Compatibility 发布记录，主视图继续使用自己的 AO。材质自己的烘焙 AO 不受这个实时项的隔离影响。

这里必须显式隔离：URP 的 `RenderSingleCamera` 不触发 `beginCameraRendering` / `endCameraRendering`，不会执行 GTAO 通常使用的相机重置回调。直接继承主视图的屏幕空间 AO，会按错误的视角和 UV 压暗反射，甚至使反射全黑。隔离同时写入 CPU 全局状态和渲染上下文的命令流，避免延迟执行时重新读到外层状态。

这不是镜像视角的 GTAO 实现。将来若需要镜内实时 AO，必须补齐反射相机的几何输入、oblique 深度重建和独立历史，不能直接放开相机类型过滤。复现与 GPU 检查见 [GTAO / PLR 回归](../Tests~/GTAO/PlanarReflection/README.md)。

## 输入（已换到 OB / SB / GB）

特殊 fullscreen resolve 的输入**只**来自现役 producer；opaque ForwardLit 直接使用材质值：

| 输入 | 来源与读取内容 |
| --- | --- |
| 接收面遮罩 | **OB 的 `coverageTexture`**（四层身份覆盖率之和）；composite 里用 `HoAC_TotalCoverage(uv)` 读，同一份也用于"这一格有多少属于角色" |
| 材质数值 | **SB 的 `Material` / `Reflection`**，经 AC 门面 `HoAC_Attribute(uv, 1)`（perceptualRoughness / metallic / thickness）与 `HoAC_Attribute(uv, 2)`（reflectance / plrStrength）两行拼出老的 `reflectionMaterial` 四通道序 |
| 表面色提示 | **SB 的 `_HoSurfaceBufferColorTexture`**（线性 HDR，`Color.a` 不承载覆盖率） |
| 几何 | `_HoGeometryBufferNormalDepthTexture`（RGB 世界法线编码，A 线性深度 / coverage） |
| 有效性 | `HoAC_SurfaceValid(uv)`：SB 有产出 **且** SB 的 owner 与 OB 层 0 身份一致 |

`_LILPBRPlanarReflectionParams` 的冻结语义为 `(valid, width, height, maxMipLevel)`；`maxMipLevel` 用于 roughness-aware source 采样。

规范化响应：

```text
roughness = perceptualRoughness²
F0        = lerp(reflectance, baseColor, metallic)
```

smoothness map、MetallicGlossMap 和 GSAA 必须在 lilToon producer 端完成。不要在 PLR fullscreen shader 中通过 `_Smoothness` 或 Custom0 重新推导。目标输入归属和迁移顺序见 [`ReflectionPipelineDesign.md`](ReflectionPipelineDesign.md)。

## 时序要求

```text
PLR source update         -> beginCameraRendering
GB / OB / SB output       -> BeforeRenderingOpaques（或更早）
Opaque ForwardLit         -> 直接消费 PLR（已实现）
Transparent/OIT           -> PLR 专用 composite（过渡路径）
SSR                       -> AfterRenderingOpaques，作为屏幕内补充
Probe/Sky                 -> PLR/SSR miss fallback
```

同一表面不能同时启用 ForwardLit PLR 与特殊 fullscreen PLR resolve，否则会重复累计间接高光。

PLR 归属环境照明，受 `_UseEnvironmentLighting`、`_EnvironmentReflectionStrength` 和自己的 `_UsePlanarReflection` / `_PlanarReflectionStrength` 控制。`_UseReflection` 与 `_SpecularStrength` 只控制直接光高光，不再门控 PLR、Probe/Sky 或 SB 的 PLR 接收强度。

因此可以关闭「高光」而保留倒影。`_ApplyReflection` 继续只控制探针/天空 Cubemap 接收，PLR 由自己的子开关控制；各分支仍共用 PBR 法线、光滑度、metallic、F0 和 Fresnel 响应。透明材质的环境反射覆盖只乘一次 alpha。

「最小光滑度」是接收筛选，不是镜面程度：低于 1 时保留原有线性渐变，设为 1 时只接收最终光滑度恰好为 1 的表面。Forward 与特殊合成共用 `HoPlanarReflectionSmoothnessWeight`，避免端点处 `(1-1)/epsilon` 把完美镜面也过滤掉。

## 调试与排查

DebugTile / 整屏调试里 PLR 有自己的一整套视图（`planar-reflection.*`，与 `HoPlanarReflectionDebugMode` 一一对应）：

- `planar-reflection.inputs`：RGB 输入自检 —— R = source 句柄存在、G = AC/覆盖率/颜色/反射属性资源存在、B = 几何资源存在，A 恒 1。白色表示资源存在，仍需检查 Mask/属性图确认接收像素。
- `planar-reflection.surface-mask` / `perceptual-roughness` / `metallic` / `reflectance` / `reflection-strength`：逐项对齐 composite 的输入。
- `planar-reflection.composite-weight` / `depth-gate` / `edge-extend`：特殊合成权重、深度门控与边界。它们不代表 ForwardLit 的最终逐材质权重。
- `planar-reflection.reflection-color`：未遮罩的 source mip 0；多 surface 时显示最后一个成功渲染的 source。全屏合成关闭或存在多个 surface 不再使调试返回紫色。
- `geometry.world-normal` / `geometry.linear-depth`：物理几何输入；描边不得成为 coverage。
- PLR source debug：检查镜像相机内容、Flip Y、source 有效性和分辨率。

无反射时依次检查 Feature、surface renderer、反射层遮罩、环境照明开关与反射权重、材质 `_UsePlanarReflection`，并读回 source 的 mip 0 和粗糙度使用的 mip。原图有内容而 mip 1+ 全黑，仍然会让光滑度小于 1 的材质几乎没有反射。预过滤必须显式采样输入的 LOD 0；隐式 LOD 会在第一次缩小时读到尚未生成的 mip 1。

2026-11-25 的羽啾地板个案中，已保存材质同时有 `_UseReflection=0`、`_PlanarReflectionMinSmoothness=1`、`_Smoothness=1`。旧版的高光联动与端点公式都会使接收归零；source 调试不经过这些材质门控，所以仍能显示镜像相机内容。按当前分组约定已解除高光联动并修复端点，没有自动修改生产材质参数。

该次修复的共享函数 GPU 专项在 Unity 6000.3.15f1 / D3D12 通过 24 组组合检查，最大绝对误差为 0，记录见 [Smoothness regression](D:/Temp/ho-rim-20261125/Test/Results-PLR-Smoothness-02/plr-smoothness-regression.json)。初版测试 Shader 缺少 Blit 输入纹理的 Properties 声明，已修正夹具并保留失败记录。原生 lilToon 材质专项在 420 秒编译时限内未完成，未产生结果 JSON；这项不记作通过，也不据函数专项宣称生产地板整帧已恢复。[原生专项日志](D:/Temp/ho-rim-20261125/Test/plr-01.log)

解除高光联动后的权重专项在 D3D12 完成 27 项检查，CLI 退出码 0、结果 `passed=true`：[Independence regression](D:/Temp/ho-rim-20261125/Test/Results-PLR-Independence-02/plr-independence-regression.json)。它逐字提取生产端的 PBR 准备、环境反射、Forward PLR 与 SB 接收函数，使用固定 PBR 输入和光源辐射值，验证不透明/透明的独立开关、强度及一次 alpha 覆盖；未代替完整原生帧、贴图输入、捕获相机或 OIT 验收。首轮已有成功读回，但进程退出超时，仅第二轮记作完整专项通过。

`Ready=true` 只代表镜像源被分配并提交渲染，不证明像素非黑或最终地面有反射。使用 `HoMmdPlrValidation.Run -plrMode on/off/debug -hoStage 孔雀月令` 做同镜头开关对比、source/mip 读回；debug 模式还执行 `HoMmdPlrGpuCheck.CheckPrefilter` 的恒定 HDR 能量测试。CLI 入口复制到项目制作工具后使用，不加 `-quit` 或 `-nographics`。

回归检查：环境照明与 PLR 开启且 source 有效时，关闭 `_UseReflection` 或将 `_SpecularStrength` 归零，Forward PLR 与 `Reflection.g`（PLR 接收强度）应保持不变。关闭环境照明、归零环境反射权重或关闭 PLR 时，对应接收贡献应为零；无有效 source 时 Forward PLR 也应为零。

## 后续边界

PLR 后续只处理水面/玻璃的直接消费、必要时的 receiver/source-id RT，以及预过滤质量评估。SSR、Probe 工作流和完整优先级统一在 [`ReflectionPipelineDesign.md`](ReflectionPipelineDesign.md) 规划，本文不再复制路线图。

PLR 不维护 lilToon 卡通反射模式；材质统一使用 glTF/PBR 风格的 smoothness、metallic、baseColor 和 reflectance 输入。
