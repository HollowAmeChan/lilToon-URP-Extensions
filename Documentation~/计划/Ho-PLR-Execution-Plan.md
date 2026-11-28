# Ho PLR 探针重构执行计划

立项日期 2026-11-29。P0 至 P2 完成隔离验收。P3 迁移了 36 个生产场景和一份由 17 个场景共用的动画 Prefab，羽啾制作场景也切到探针。P4 移除普通材质的旧取样、旧全屏合成、旧组件和 Renderer Feature。透明水面走专用 Forward 探针接收。场景制作见 [PLR 使用说明](../PlanarReflection.md)。

## 1. 已确定的设计

- 作者在场景里放置探针。空物体的 Transform 定义镜面，探针的接收列表绑定 Renderer 和对应的子网格。同一探针可以服务多块地板。运行时以作者的绑定为准。
- **每台源相机同时最多使用三个探针，每台源相机每帧最多发起三次镜像捕获。** 缓存命中也占一个使用名额。场景里可放置更多探针。
- 探针、调度、接收 Shader 和 Inspector 都归 `lilToon-URP-Extensions`。不透明接收由组件提交绘制，用户只配置探针和接收对象。接收 Shader 是随扩展发布的内部资源。
- 来源材质参数在接收绑定初始化和编辑器「从来源材质同步」时读取。运行时脚本可显式请求重同步。相机每次绘制只绑定该相机的捕获产品和缓存好的接收参数。
- 新不透明路径由场景组件启用，使用单一相机调度器。旧 Renderer Feature 在迁移期间继续服务未转换的资产和需要指定合成时序的路径，其保留范围由透明验收决定。

## 2. 探针与接收合同

| 部分 | 职责 |
| --- | --- |
| 探针 | 镜面原点和法线、面内影响范围、沿法线的影响厚度、裁剪偏移、反射层、分辨率、更新间隔、优先级，以及显式接收列表。沿用现有平面锚点的朝向约定。 |
| 接收条目 | 记录一个 Renderer 及参加叠加的原材质和子网格索引。普通单子网格默认用第一个；多子网格可以明确选择。每个 Renderer 的每个子网格由一个探针接收条目负责，重复绑定在 Inspector 与迁移报告中指出。 |
| 捕获产品 | 按源相机和探针保存预过滤 HDR 颜色、与这张图匹配的镜像 VP、纹理尺寸与 mip 上限、有效状态和上次更新帧。RT 和矩阵一起更新、复用与失效。 |
| 接收 Shader | 用接收点和实际捕获 VP 取样，检查投影范围及源有效性；用几何法线和离面距离限定接收范围，用材质法线、粗糙度、F0 和遮罩计算反射贡献。源无效时叠加贡献为零。 |

影响厚度负责接收和淡出。一个探针的颜色源始终来自一个镜面。台阶或浅浮雕可以由作者选定一个镜面做近似共享，竖直踢面可按几何法线退出。需要准确近景倒影的不同高度由作者分别布置探针。捕获裁剪偏移独立于厚度。本期采用颜色与 VP 投影，Blender 式镜像深度追踪单独评估。 [Blender 影响范围](https://docs.blender.org/manual/en/4.5/render/eevee/light_probes/plane.html) · [Blender 深度追踪](https://github.com/blender/blender/blob/blender-v4.5-release/source/blender/draw/engines/eevee/shaders/eevee_ray_trace_planar_comp.glsl#L70)

首版接收目标为静态不透明网格。镜像相机沿用现有层遮罩与捕获能力，角色等动态物体仍可出现在地板倒影中。透明、裁切、变形或依赖特殊模板状态的接收面分别验证。生产迁移时保留这些资产各自已验证的路径。

### 相机调度

1. 启用探针时注册，禁用或卸载时注销。由一个 `beginCameraRendering` 回调处理支持的源相机。首版覆盖 Game Base 和启用预览的 Scene View，验证 Overlay 与镜像相机不会重复捕获。
2. 从实际绑定的接收几何筛选候选。检查对象启用、相机层、影响范围、距离和当前视锥，再估算屏幕覆盖。使用当前相机的 `GeometryUtility.CalculateFrustumPlanes` 和 `TestPlanesAABB`。大探针边界跨屏时仍以有效接收面为准。 [Ho 现有视锥筛选](../../Runtime/CharacterShadow/HoCharacterShadowFrame.cs)
3. 按显式优先级、屏幕覆盖和稳定顺序选出最多三个探针。排序接近时保留上一帧已选中的探针，避免临界切换。实际捕获前检查更新间隔、缓存以及当前源相机的帧内剩余预算。同帧再次渲染同一源相机时沿用该相机的预算记录。
4. 按源相机维护资源。只有入选且需要捕获的探针才开镜像相机和申请捕获目标。有效缓存随其原捕获 VP 使用，切镜、投影突变、描述符变化或探针移动时检查失效。清理失效和闲置资源。超出预算且无有效源时，接收面使用底材质的环境反射。
5. 复用现有镜像矩阵、斜裁剪、反面剔除、HDR 预过滤和 AO／AC 隔离。将本次探针的接收叠加排除出镜像相机，保留镜内其他几何的实际可见性。清理时恢复相机及 Renderer 原状态。更换嵌套渲染入口时单独做相机事件和递归验证。 [旧捕获实现](../../Runtime/PlanarReflection/HoPlanarReflectionSurface.cs)

### 接收绘制与材质同步

以 `Graphics.RenderMesh` 向指定源相机提交原 Mesh 的指定子网格。受管材质在不透明底层之后执行反射叠加，使用原表面深度，首版验证 `ZTest Equal`、`ZWrite Off` 和线性 HDR 加色。接收绘制只贡献反射颜色。排序在后处理前核对，并覆盖主视图前景遮挡、远景雾与 MSAA。运行时逐次绑定源数据，源和底材质都由各自所有者管理。由包内资源显式引用内部 Shader，在 Player 构建中核对接收 Pass 可用。 [Unity RenderMesh](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/graphics/rendermesh)

首个同步适配器面向 Environment_URP。按字段映射底色、法线、金属度、平滑度、介质 F0、AO 以及它们的贴图、通道、ST 和标量。旧 PLR 的强度、色调、最小光滑度、边缘与距离淡出迁入接收参数。明确来源字段和接收端独立调节项，同步仅刷新来源字段。未知来源在 Inspector 显示缺项，允许显式填写。数据在组件内部用于生成接收绘制，原 Renderer 的材质槽不参与改写。

探针 Inspector 显示镜面、影响范围、接收列表、来源同步状态和纹理预览。诊断按源相机记录候选、入选、实际捕获、缓存命中、跳过原因、分辨率、RT 占用以及捕获与叠加耗时。可从 Ho 调试入口集中查看，正常静态不透明渲染无需专用全屏调试 Pass。

## 3. 执行顺序

| 阶段 | 改动范围 | 完成门槛 |
| --- | --- | --- |
| P0 基线与夹具 | 固定 Unity、HoURP、HoShader、扩展与 BREAK_URP 的基线。保存代表场景的旧反射颜色／mip、目标画面、Renderer 与 Volume 生效值。把无材质槽验证复制为可在隔离工程复跑的夹具。 | 可重放旧路由与无 Feature 接收小样；报告区分源颜色、接收画面、捕获数、绘制成本与 RT 占用。 |
| P1 探针与接收闭环 | 在扩展仓库实现探针、显式绑定、相机调度、旧镜像捕获复用和内部 Shader。实现静态不透明隐式绘制、材质同步与基本诊断。 | 含镜像相机的真实图像通过 D3D11／D3D12。一个探针供两个不同 PBR 材质使用；每个材质正确取样，同源且各自响应，原槽数组一致。普通验证 Renderer 无需挂 PLR Feature。 |
| P2 厚度、预算与相机 | 加入逐片元影响范围、法线淡出、候选优先级、前三名、镜像捕获预算和缓存状态。对多探针、切镜、多相机、Overlay、禁用和场景切换测试。 | 四个以上合格候选时每台源相机仅三个源可用，单帧捕获不超三次。无可见接收者不捕获或为之新建 RT。已有缓存、落选、无效源和多相机产品可区分，关闭后无残留绘制。 |
| P3 隔离迁移与生产试切 | 先生成只读报告，再转换代表镜头。把旧 Surface、Material 和所需的 Renderer／Volume 语义映射为探针、接收列表和同步后的参数。作者指定哪些接收面共享哪个探针。 | 下节场景验收通过。旧组件自动写入的开关和 MPB 随场景切换退出，每个接收面的新旧贡献互斥。迁移重复执行无重复探针或重复绘制，可按场景回退。 |
| P4 材质和旧入口收口 | 扩展能力先随包可用。生产资产切换并完成消费者盘点后，再清理 HoShader 普通材质和仍在支持范围的旧消费端。同步迁移工具、测试、术语和使用说明。 | 生产中的普通 Shader 已退出旧 Forward PLR。仍有需求的接收面通过独立兼容 Shader 和旧 Surface 接收。每条透明和工具消费路径有明确归属。普通 Shader 公共反射、SSR 与 Cubemap 的独立作用域通过回归，并记录相关 Forward 的编译、采样资源与材质契约差异。 |

实现以阶段提交为单位。扩展先交付可用版本，再启用生产迁移，最后退役消费者。普通不透明路径优先沿用现有 HoURP 相机回调。需要精确的透明插入时序时，单独用真实镜头确认应接入的 Pass。旧组件和 Volume 的 GUID、配置和读取入口保留到对应资产与工具完成迁移。先核对共享工作树的并行改动，再按本阶段文件提交。

迁移先读取 Renderer、材质继承以及有效的 Feature／Volume 配置，再输出新旧绑定和需人工处理的清单。每批记录旧组件、接收槽、旧开关与镜头配置，按场景验收后再扩批。MMD 舞台生成、Repair 和 Audit 一起核对，下次重建场景应沿用迁移后的探针绑定和上限。普通材质退役 PLR 时单独检查 Surface Buffer 的共享通道布局与其它消费者。 [MMD 舞台生成入口](../../Tools~/MmdStages/Unity/Editor/HoMmdStageRemaining.cs) · [旧 PLR Repair](../../Tools~/MmdStages/Unity/Editor/HoMmdPlrRepair.cs)

## 4. 代表场景验收

BREAK_URP 的文本盘点记录为 45 个场景及一个 Prefab 中 75 个旧 Surface，36 份 Volume 和四份 Renderer Data 引用了旧 PLR。75 个旧 Surface 均会用 MPB 自动开启接收。针对实际引用，60 处直接 Renderer 或 PMX 绑定确认使用 Environment_URP。另 15 处来自退役导入器的 glTF 绑定，其完整材质映射也都指向 Environment，但 YAML 无法确定剥离对象的具体子网格，包含 10 个恢复副本。56 份显式开启的材质全为 Environment，其中一份透明。94 份 Cloth 材质都显式关闭且无材质继承。 [资产绑定盘点](<D:/Temp/HoPLRP4Audit-20261129/summary.json>) · [Renderer 明细](<D:/Temp/HoPLRP4Audit-20261129/legacy-targets.json>)

| 场景 | 核对项 |
| --- | --- |
| 羽啾 | 一个接收面和一次合格捕获。倒影中保有动态角色。比较同机位同曝光的 HDR 地面，覆盖光滑度与最小光滑度均为 1、直射高光关闭、TAA 及镜像 mip。 |
| 孔雀月令／青瓷 | 作者绑定八个旧接收 Renderer 到一个大探针。每源相机只需一个捕获产品，全部接收者绑定同一源，且各自的 PBR、遮挡和裁切可核对。检查共享后镜像中接收面的可见性。 |
| 虫染阶梯／虫无阶梯 | 源楼梯网格已有 24 个水平高度，可用一个大探针观察踏面高差。验证一次捕获、厚度边界平滑、踢面退出和拉远剔除。记录现有颜色投影在近景可接受的边界。 |
| 月昔梅-WTD | 原场景有三个接收对象，分布在两个实际镜面高度。本轮分别显式绑定，保存镜头与切镜各渲染两个同时可见的源，验证相机间没有纹理串用。 |
| 百鸟溯归水面 | 生产材质是预乘透明，关闭深度写入。Forward 与 Ho GeometryBuffer 用材质裁切，原生 DepthNormals 用独立的子 Pass 裁切。分别核对反射 HDR 增量和两套覆盖率。专用 OIT 合成时序由另一个带实际 OIT Pass 的夹具验证。 |

隔离验证先用 D3D11 与 D3D12。合成变化采用同相机、灯光、曝光、TAA 状态和相同帧序列的 HDR 读回，对照新旧路径各自打开／关闭 PLR 的反射增量。由重复基线确定像素容差。捕获次数、共享源、无效状态和绑定归属用精确断言。性能记录镜像相机与预过滤耗时、接收者实际绘制数、缓存命中和峰值 RT 占用。摄像机组至少测探针无接收面、三个入选、四个以上候选、移动镜头和历史复用。性能目标以 P0 基线与重复测量确定。

## 5. 已有依据与待补证据

- [P0 基线](../../Tests~/PlanarReflection/P0/README.md)记录旧捕获的双 API 回归和羽啾 HDR／性能。 [P1 共享探针](../../Tests~/PlanarReflection/P1/README.md)验证一个真实镜像源的两个无材质槽接收面。 [P2 预算与厚度](../../Tests~/PlanarReflection/P2/README.md)验证四选三、相机隔离、缓存、厚度淡出及法线门控。
- P1 新增线性雾、主视图前景遮挡、4× MSAA 检查，D3D11／D3D12 均通过。无 Renderer Feature 的 Win64 Player 在两种 API 均能加载接收与预过滤 Shader 并读回 HDR mip 2。 [合成与构建回归](../../Tests~/PlanarReflection/P1/README.md)
- P3 羽啾的保存机位，使用各路线自己的重复关闭帧作为对照，230,400 个像素的新旧 HDR 增量逐像素一致。倒影机位的原始捕获平均 RGB 误差约 `5.46×10⁻⁷`，最终增量全屏平均误差 `0.000660`，倒影区域 `0.01597`，关闭 TAA 后该区域 `0.00321`。探针选择、捕获、接收绘制均为 1。 [羽啾 D3D12 对照](<D:/Temp/HoPLRFeatherP3Preview-20261129/preview-summary.json>)
- 使用实际产品投影开关复跑羽啾倒影机位，镜面与地板同高，TAA 下全屏增量平均误差仍约 `0.000660`。2,549 个高贡献像素的平均误差为 `0.05225`。隔离对照把该机位的镜面取样临时切到屏幕 UV，局部误差下降到 `0.00794`，产品仍维持世界坐标与捕获 VP，以支持高度差和缓存。羽啾生产场景含未提交的角色制作，保留原配置。 [羽啾投影复验](<D:/Temp/HoPLRFeatherPlaneCheck-20261129/Artifacts-Direct3D12-reflection-framing-clean-exit-drain/feather-plr-preview.json>) · [屏幕 UV 隔离对照](<D:/Temp/HoPLRFeatherPlaneCheck-20261129/ab-screen-uv-summary.json>)
- P3 孔雀月令的八个绑定均在同一镜面。保留其他七个底网格时，原始 HDR 捕获相对主地板旧源的平均最大通道误差为 `0.000079`。主地板网格低于镜面约 6～22 mm。沿当前视线投到镜面并用原捕获 VP 取样后，地板反射增量的平均最大通道误差从 `0.00914` 降为 `0.000248`，P95 为 `0.000977`。旧路线捕获 8 次，共用路线捕获 1 次并提交 8 个接收面。 [孔雀月令 D3D12 对照](<D:/Temp/HoPLRPeacockP3-20261129/Artifacts-Direct3D12-authored-camera-uv-experiment-ray-plane-uv-mapping/peacock-plr-p3.json>)
- P3 孔雀月令试切 `11627e36` 只提交一份场景和八份材质。原共享 Renderer 的旧 Feature 继续启用，保存重载后该场景实测旧捕获和 MPB 源均为 0，新捕获 1 次，接收绘制 8 次。89,599 个地板投影像素的反射增量平均最大通道误差为 `0.0001553`，P95 为 `0.0004883`，重复帧噪声约 `0.000094`。试切可用独立生产提交回退。 [部署前字节与 HDR 验证](<D:/Temp/HoPLRPeacockP3-20261129/Artifacts-Direct3D12-narrow-feature-on/narrow-verification.json>)
- P3 青瓷试切 `addc3236` 使用同样的八条显式绑定，只提交场景与八份材质。保存重载后旧捕获和 MPB 源均为 0，新捕获 1 次，接收绘制 8 次。地板反射增量的平均最大通道误差为 `0.0001626`，P95 为 `0.0004883`，重复帧噪声约 `0.000165`。 [青瓷的重复关闭帧对照](<D:/Temp/HoPLRCeladonP3-20261129/Artifacts-Direct3D12-narrow-feature-on/repeat-off-parity.json>)
- P3 虫染阶梯在保存机位验证一次捕获和一次接收提交。缩短最大接收距离后，入选与接收均归零，原捕获纹理失效。月昔梅-WTD 的三个显式绑定分别在 Y=0、0、−0.84 m，保存机位和切镜各渲染两份有效纹理，相机资源独立。厚度和立面衰减由 P2 夹具量化。 [两个原场景的隔离验证](<D:/Temp/HoPLRStagesP3-20261129/stages-d3d12.log:8799>)
- 虫染阶梯的保存机位以网格法线划分踏面和踢面。5,132 个踏面像素的反射增量平均误差为 `0.0000233`，P95 为 `0.0001221`。踢面受法线门控，平均增量从 `0.000428` 降到 `0.000198`。生产试切 `730ed628` 只提交场景和楼梯材质。重载验证旧捕获为 0，新捕获与接收绘制各 1 次，反射源 mip 0 与旧路径逐像素一致。以上使用迁移默认厚度和保存机位。 [HDR 分区对照](<D:/Temp/HoPLRStagesP3-20261129/Artifacts-Direct3D12-saved-camera-clean-stairs-ab/stairs-plr-preview.json>) · [窄补丁重载验收](<D:/Temp/HoPLRStagesP3-20261129/Artifacts-Stairs-narrow-reload/stairs-final-verification.json>)
- 月昔梅-WTD 的水面原先会在捕获时读入其他旧表面的倒影，旧场景与单层水面的原始 HDR 源平均最大通道误差为 `0.0848`。关闭另外两个旧 Surface 后，旧水面源与新水面源的 589,824 个 HDR 像素逐值相同。经确认采用单层倒影，生产试切 `dc97ee45` 只提交场景与三份材质。保存机位与切换机位各捕获两次，旧捕获和 MPB 源均为 0，两个相机的纹理独立。主体地板与旧源逐像素一致。 [水面单层对照](<D:/Temp/HoPLRStagesP3-20261129/Artifacts-WTD-water-only-legacy/water-raw-isolation-comparison.json>) · [月昔梅重载验收](<D:/Temp/HoPLRStagesP3-20261129/Artifacts-WTD-narrow-reload/wtd-final-verification.json>)
- P3 百鸟溯归固定旧捕获并用 PropertyBlock 对照水材质的反射强度，三张 HDR 源图哈希一致。水面有 5,846 个像素的反射增量超过 `0.002`，平均差 `0.00233`，同状态重复噪声 `0.0000562`，Alpha 最大差 `0.000488`。真实材质的 Forward／Ho GeometryBuffer 采用 `0.001` 裁切，Native DepthNormals 仍采用 `0.5`，覆盖像素数分别为 83,451、0。该水面走预乘 Forward，Renderer 上的 Weighted OIT 不会调用它。 [百鸟溯归 D3D12 对照](<D:/Temp/HoPLRBirdsTransparent-20261129/Artifacts-Direct3D12-receiver-mpb-pair/birds-legacy-transparent.json>)
- P4 Cloth 已单独移除旧 PLR。D3D11／D3D12 通过真实 Cubemap、旧全局属性、直接高光、预乘透明和裁切检查。选取的四个 D3D 片元配置中，Forward 纹理绑定 25 → 24，HoOIT 26 → 25，采样器均为 7。Environment 旧消费者和共享 Surface Buffer 布局仍有生产用途。 [Cloth 字节码资源对照](<D:/Temp/HoPLRClothP4-20261129/resource-comparison.json>)
- P4 官方舞台工具已支持探针绑定、捕获报告和按相机的源图及 mip 导出。重复执行制作与修理入口时，已迁移接收面保留明确绑定。纯探针场景无需新增旧 Surface、Feature 或 Volume，混用场景保留透明接收。合成夹具通过 53 项路由检查、4 项捕获报告检查及四种抓图。 [工具路由](<D:/Temp/HoPLRFeatherP3Preview-20261129/stage-tools-routing-r3.log:874>) · [捕获报告](<D:/Temp/HoPLRFeatherP3Preview-20261129/stage-tools-report.log:441>) · [抓图](<D:/Temp/HoPLRFeatherP3Preview-20261129/stage-tools-plr-validation.log:394>)
- Unity 6000.3.15f1 的隔离 HoURP 小样已在 D3D11／D3D12 通过。它在 `beginCameraRendering` 按相机提交静态网格指定子网格，分别绑定不同纹理，检查深度匹配、关闭回退、相机隔离和原材质槽。 [D3D11 试验日志](<D:/Temp/HoPlanarImplicitDraw-20261129/witness-d3d11.log:351>) · [D3D12 试验日志](<D:/Temp/HoPlanarImplicitDraw-20261129/witness-d3d12.log:3479>)
- HDRP 组件注册给管线，管线按相机剔除和安排捕获。其探针容量和图集设置可作参考。Ho 的三个源和三次新捕获由相机调度器在捕获前落实。 [HDRP 反射设置](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.3/manual/HDRP-Asset.html#reflections)
- 旧捕获重构复用了 [AO／PLR 对照](../../Tests~/GTAO/PlanarReflection/README.md) 与 [舞台反射回归](../../Tools~/MmdStages/PlrRegression-20261030.md) 的夹具。

## 6. 分批切换和阶段证据

| 生产提交 | 范围 | 隔离验收 |
| --- | --- | --- |
| **ce6a77d2** | 万象天文、乐园·深命、六角花台绣球、炫光夜厅、琉璃万花镜 | 各场重载后一次捕获、一次接收绘制。每场 589,824 个原始 HDR 像素与旧源逐值一致。 [验收清单](<D:/Temp/HoPLRP4BatchA-20261129/NarrowPatches/batch-a-verification.json>) |
| **6108cb77** | 孔雀月令红墨、乐园·葡萄柚、乐园·西瓜霜、茉莉庭院、虫无阶梯、拟花十字之棺、丝苇楼梯 | 验证保存机位 HDR、重复关闭帧及窄补丁重载。虫无阶梯的踢面由几何法线衰减，踏面增量误差约 0.000055。茉莉庭院与丝苇楼梯以 D3D11 正常退出记录补足 D3D12 退出异常。 [验收清单](<D:/Temp/HoPLRBatchB-20261129/batch-b-ready.json>) |
| **87e70d09** | 长门 NGT、Hiro 测试场景、云景千山水面 | 三场原始 HDR 源分别有 589,824 个像素与旧源逐值一致。重载后三场各捕获一次、绘制一次，旧捕获和 MPB 均为零。长门和 Hiro 共用的原地板材质未改。Hiro 重载用 D3D11，另一个测试平面已有的缺失 Shader 保持原样。 [验收清单](<D:/Temp/HoPLRP4Direct-20261129/NarrowPatches/direct-group-manifest.json>) |

以上与首批四个场景合计停用 35 个旧 Surface。迁移场景保留原组件字段，可按生产提交回退。本批验收时的旧 Surface 统计以跟踪文件为准，启用值共有 38 处。其中 15 处来自退役 glTF 导入器，当前生产依赖下重载确认没有可解析的 Renderer／材质槽，包括 10 处恢复记录。羽啾制作中的独立场景当时仍有一个旧接收。该接收在最终批转为探针。 [退役导入器核对](<D:/Temp/HoPLRResidualSlots-20261129/gltf-slot-audit.txt>)

- **普通 Environment** 由 HoShader 9294a45 切换，沿用原 Shader GUID。生产提前通过 2b415e70、959d8f0d、74fd2c3f 将仍启用或由 MPB 自动开启的真实接收绑定切入独立兼容 Shader，保留材质 GUID。普通 Forward 三个实测配置各减少一个纹理绑定，采样器数量保持。D3D11／D3D12 验证了 Cubemap、AO、透明 Forward、材质 MPB 和 Surface Buffer 读回。 [默认切换审计](<D:/Temp/HoPLRLegacyAssignments-20261129/default-activation-audit.json>) · [D3D11](<D:/Temp/HoPLREnvironmentP4-20261129/environment-planar-d3d11.log:585>) · [D3D12](<D:/Temp/HoPLREnvironmentP4-20261129/environment-planar-d3d12.log:558>)
- **旧全屏合成** 由 Extensions 9b135e9f 退役。D3D11／D3D12 各测试 15 个组合，涵盖真实 Weighted OIT、预乘透明 Forward、旧标志设为开启的反证，以及旧反射颜色／覆盖调试。Weighted OIT 和透明 Forward 继续使用自己的积累、成像与覆盖。 [D3D11](<D:/Temp/HoPLROitRetirement-20261129/p4-d3d11-retired.log:592>) · [D3D12](<D:/Temp/HoPLROitRetirement-20261129/p4-d3d12-retired.log:634>)
- **保留的透明与多镜面**。百鸟溯归水面仍由旧捕获提供纹理，兼容 Shader 的原始 HDR 与旧普通 Shader 逐像素一致，Forward／Ho GeometryBuffer 和原生子 Pass 的覆盖计数保持 83,451／0。秘月之泉保留两侧相互影响的旧源。兼容 Shader 保持两份捕获逐像素一致，新探针的单层测试会改变倒影。羽啾生产机位预切保留旧取样，在兼容 Shader 上最终 HDR 平均差约为 5.02×10⁻⁷，P95 为零。 [百鸟水面](<D:/Temp/HoPLRBirdsShaderBridge-20261129/split-vs-ordinary.json>) · [秘月之泉](<D:/Temp/HoPLRP4Next-20261129/OpaqueCompatibility/秘月之泉/same-opaque-legacy-routing.json>) · [羽啾](<D:/Temp/HoPLRFeatherPlaneCheck-20261129/feather-shader-parity.json>)
- **制作入口**。Extensions 463317f8 与生产 54c758b3 将需要继续制作旧反射的入口接到兼容 Shader，并识别已有探针绑定。纯探针场景重复执行修理时不会补旧 Feature／Volume。迁移窗口验证了普通材质和兼容材质，生产制作工具验证兼容材质选择及 53 项路由断言。 [迁移窗口](<D:/Temp/HoPLRP3Migration-20261129/p4-environment-split-migration-retry.log:366>) · [生产制作工具](<D:/Temp/HoPLRFeatherP3Preview-20261129/p4-production-tool-routing-retry.log:791>)

## 7. 最终切换

用户确认一次性收口。生产资产全部转为探针，旧接收、捕获 Feature、Volume 和相应编辑器入口退役。没有实际网格的旧导入器占位和恢复记录只清理反射组件引用。

| 提交 | 范围及实测 |
| --- | --- |
| **dac175af** | 圣诞万花镜、夜月蓝、古典机械剧场黑蓝白和花吐电気舞台。四个原始 HDR 源逐像素一致，稳定地板 P95 均小于 0.0005。 [重载清单](<D:/Temp/HoPLRP4Profiles-20261129/NarrowPatches/verified-profiles-manifest.json>) |
| **caa4a730** | 百鸟溯归透明水面。生产材质槽与材质 GUID 沿用，原始 HDR 源逐像素一致，预乘排序和裁切计数 83,451／0 保持。新调度器在两台相机间保持独立源，恢复已有的逐槽 PropertyBlock。 [移除旧产物后的双相机实测](<D:/Temp/HoPLRFinal-20261129/Artifacts-Direct3D12-final-probe/birds-probe.json>) |
| **3c162a46** | 秘月之泉、古典机械剧场。新捕获与旧单源隔离对照逐像素一致。秘月之泉水面改为单层倒影，原先多镜面互相混入的部分随切换移除。 [多探针对照](<D:/Temp/HoPLRP4Opaque-20261129/NarrowPatches/verified-group-manifest.json>) |
| **3178e26e** | 乐园·墟实、月极蝶夜礼、芋泥咩咩、冷色古堂和月昔梅。保存的 Git 版本与作者工作区分别重载验证。冷色古堂在制作中新增的地毯接收仅保留在工作区。 [提交范围与双版本验收](<D:/Temp/HoPLRP4Dirty-20261129/IndexCandidates/index-transfer-manifest.json>) |
| **09e90a35** | 羽啾地板使用普通 Environment。未跟踪的制作场景仅写入探针变化，继续留在作者工作区。保存机位一次捕获、一次接收，反射源逐像素一致。另一个拓宽到 30° 的测试机位在 TAA 下仍有局部取样差异。 [保存机位](<D:/Temp/HoPLRFeatherPlaneCheck-20261129/p4-feather-cutover-narrow-d3d12.log:430>) |
| **396f021d** | 五个旧摄影棚。五个镜像源逐像素一致，保留 GTAO 后稳定地板平均误差约 0.00003～0.00018。 [摄影棚清单](<D:/Temp/HoPLRP4Studios-20261129/NarrowPatches/verified-studios-ao-manifest.json>) |
| **19eb2c79** | 花吐电気动画共用 Prefab，17 个引用场景沿用原地址。两台保存相机视锥未包含地板，探针跳过捕获。临时露出地板后各一次捕获，原始 HDR 逐像素一致。 [两台模板相机验收](<D:/Temp/HoPLRAnimationPrefab-20261129/animation-prefab-parity.json>) |
| **c59f5110** | 制作工具移除旧反射生产入口，保留探针绑定、调试计数及 HDR 源导出。生产工具在最终包上通过隔离 Unity 编译。 [编译日志](<D:/Temp/HoPLRFinal-20261129/production-tools-hard-cut-retry.log:5626>) |

透明材质仅在专用 Shader 的原 Forward 绘制内采样。HoShader 7ed8c48 新增专用透明 Shader，122bfc8 移除旧别名与采样。普通 Lit 的变体和纹理绑定未因透明接入增加，专用透明变体增加一张探针纹理，复用原采样器。

不透明接收叠加的队列序号为 2501，属于 URP 透明绘制阶段。Extensions bcb0b5e3 给 Ho GTAO 实际输出和白色发布路径登记透明读取依赖，保留原绘制顺序。实际摄影棚的 D3D11 和 D3D12 验收覆盖两种 AO 发布。最终探针的 AO 隔离另在 D3D11 和 D3D12 各过 18 项。 [D3D11 白色发布](<D:/Temp/HoPLRP4Studios-20261129/EvidenceD3D11White/NEMONEMO/verification.json>) · [D3D12 AO 隔离](<D:/Temp/HoPLRFinal-20261129/Temp~/ao-d3d12-final.log:413>)

旧全屏调试随旧 Feature 退役。当前调试从探针 Inspector 按相机查看捕获、缓存、绑定和 HDR 源。Surface Buffer 的存储布局保持原有地址，探针从接收条目读取反射参数。

生产提交 1a5ff110 清理 83 个跟踪资产，另同步三个已有制作工作区资产。四份 Renderer Data 的旧条目及序列化映射一并移除。生产 HEAD 和工作区的旧 Surface、Feature、Volume、兼容 Shader GUID 均为零。Extensions bcc61a78 退役旧代码和编辑器入口。
