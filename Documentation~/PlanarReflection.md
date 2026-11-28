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
- 迁移前确保目标材质槽的旧平面反射开关已关闭。旧材质还被其他场景使用时，只为迁移槽复制一份。成功转换会停用旧 Surface 并保留其字段，可撤销。
- 旧底材质使用 Environment 兼容 Shader 时，先完成转换，让工具把旧强度、色调、最小光滑度和淡出写到探针接收条目。确认倒影后，可以把底材质切回普通 Environment Lit。回退时同时恢复旧 Surface、兼容材质槽和旧接收开关。

示例与复跑记录见 [共享探针](../Tests~/PlanarReflection/P1/README.md)、[预算与厚度](../Tests~/PlanarReflection/P2/README.md)和[旧表面迁移](../Tests~/PlanarReflection/P3/README.md)。

## 旧 Surface 与透明水面

仍使用 `HoPlanarReflectionSurface` 的接收者保留 Renderer 上的 `Ho-PlanarReflection` Feature。Feature 在 `beginCameraRendering` 捕获镜像，并把有效标记与反射源绑定给目标 Renderer。百鸟溯归水面使用 Environment 的「旧平面反射」兼容 Shader，在自己的预乘透明 Forward Pass 内消费，沿用透明队列、深度写入状态和材质裁切。Ho GeometryBuffer 的透明覆盖与原生深度子 Pass 的裁切可分别调整。

1. 在旧接收面上确认 Surface 的目标 Renderer 和反射平面锚点。兼容 Shader 由原反射材质持有，环境照明和反射强度保持启用。
2. 在对应场景的 Renderer Data 中配置旧 Feature，按需要调整镜像可见层、分辨率、裁剪和 Scene View。新探针由组件独立调度。
3. 接收面通过材质强度、色调、最小光滑度与淡出调节倒影。关闭直接高光时，环境反射独立保留。

旧全屏合成已退役。旧 Renderer Data 和 Volume 中保存的合成开关可继续反序列化。Weighted OIT 使用自己的积累与合成，透明 Forward 与它按正常顺序混合。Surface Buffer 的布局和旧调试标识保持可读。

### Surface 参数

| 参数 | 语义 |
| --- | --- |
| 目标渲染器 | 接收 PropertyBlock 的 Renderer。留空时使用同对象的 Renderer |
| 反射平面锚点 | 平面取 Transform 的位置与本地 Y 轴 |
| 反射层遮罩 | 镜像相机的 Culling Mask |
| 反射分辨率 | 反射图宽度，按源相机宽高比计算高度 |
| 反射中隐藏本体 | 捕获时临时隐藏目标 Renderer |
| 更新帧间隔 | 大于 1 时复用上次反射源 |
| 使用平面裁剪、裁剪平面偏移 | 斜裁剪状态与偏移 |
| 复制相机清屏设置 | 复制源相机的清屏方式及背景色 |

镜像相机使用带深度／模板的 HDR 目标，捕获后复制到纯颜色反射图并逐级做 13-tap tent 预过滤。旧绑定发布的 `_LILPBRPlanarReflectionParams` 为 `(valid, width, height, maxMipLevel)`，粗糙度决定 mip。旧 Surface 在源相机关闭、捕获无效或超出旧 Feature 的表面预算时清理接收绑定。

### GTAO 相机隔离

镜像捕获期间会把 `_HoAOAvailable` 置零并绑定全白 `_HoAOTexture`。捕获结束后恢复外层相机的 AO 纹理、有效标记和 Compatibility 发布记录。材质自身的烘焙 AO 继续生效。URP 的嵌套 `RenderSingleCamera` 会跳过 begin／end 回调，捕获路由因此显式管理这组状态。 [GTAO／PLR 回归](../Tests~/GTAO/PlanarReflection/README.md)

## 调试与排查

探针 Inspector 按相机显示捕获与接收计数，可直接预览所选探针的反射源。旧 Feature 提供 `planar-reflection.*` 调试视图，继续使用现有调试 ID。

- `planar-reflection.reflection-color` 显示反射源 mip 0。多个旧 Surface 时显示最后成功捕获的源。此图可单独查看来源反射。
- `planar-reflection.inputs` 的 RGB 分别表示反射源、OB／SB／AC 和 GB 的输入状态。
- `planar-reflection.surface-mask`、`perceptual-roughness`、`metallic`、`reflectance` 和 `reflection-strength` 显示旧材质诊断读回。
- `planar-reflection.composite-weight`、`depth-gate` 和 `edge-extend` 用于读回旧权重、深度门控和边界。Forward 实际反射权重在材质路径计算。

旧材质调试通过 AC 读取 OB 的覆盖及 SB 的材质、反射、颜色附件。GB 提供世界法线和深度。SB owner 与 OB 第一层一致时，AC 才给出相应的表面值。纯反射颜色预览可直接读取镜像源。

无反射时，先检查是否有实际捕获和有效接收。旧 Surface 路径随后核对 Feature、目标 Renderer、反射层、环境权重和旧接收开关。探针路径随后核对绑定、影响厚度、相机可见性和预算。对镜面强度为零的材质可检查最小光滑度。最小光滑度为 1 时仍允许最终光滑度为 1 的镜面。

`HoMmdPlrValidation.Run -plrMode on/off/debug -hoStage 孔雀月令` 可导出同镜头开关对照及各镜像源 mip。CLI 入口复制到项目制作工具后使用，使用具备图形设备的编辑器批处理。

迁移顺序和生产验收见 [Ho PLR 探针重构执行计划](计划/Ho-PLR-Execution-Plan.md)。
