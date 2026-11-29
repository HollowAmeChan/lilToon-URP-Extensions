# Ho Shadows 使用说明

`Ho-Shadows` 是 HoURP 的屏幕阴影 Renderer Feature。它汇总 URP 主光级联、角色局部投影、原生附加灯和可选 RT 产品，供材质和专用绘制阶段读取当前相机的实时可见度。光栅阴影使用固定 PCF。材质继续控制投影接收强度、接收遮罩和阴影色。

## 主光与 Full

| 材质范围 | 阴影来源 |
| --- | --- |
| Main | 主方向光的原生投影与匹配接收者的角色局部阴影。 |
| Full | 主光及相机预算内的 Point／Spot 投影。对于匹配灯、相机和可见接收面的像素，RT 可见度替换该灯的光栅实时阴影。缺少匹配结果时继续读取光栅来源。 |

继续在 Unity Light 上设置投射、强度、范围、Cookie 和渲染层。Full 的逐灯光栅接收需要开启 URP 逐像素附加灯和附加灯阴影。屏幕逐灯预算为 `0` 时停发该组可见度。

## 配置 Renderer

1. 在 HoURP Renderer 上添加一次 `Ho-Shadows`。保留相机需要的 Geometry、Object、Surface 输入生产端，把该 Feature 放在对应输入之后。角色 Capture 与 Weighted OIT 使用各自的接收通道和身份匹配。按实际依赖配置 Feature 顺序。[RendererFeature 顺序](Ho-RenderFeatureOrdering.md)
2. 给 Directional Light 开启投影，再增加两盏不同颜色的 Spot。给同一接收面分别使用 Main 和 Full。三段风格材质需要让用于对照的阴影段有 Cast 接收权重，才能观察对应投影。
3. 给角色设置局部投影范围、接收部位和 ObjectBuffer 组。用跨越局部范围的角色姿势检查交接。布料的角色屏幕阴影需要相机深度、SurfaceBuffer 深度和接收者 ID 匹配同一可见面。[角色局部阴影](Ho-CharacterShadow.md)
4. Hair、Cloth 和 Eye 的合格普通透明面按队列接收。`0–2500` 使用早队列，`2501–5000` 使用常规透明队列。覆盖和深度参与原生阴影匹配。角色局部阴影、Weighted OIT 和 Capture 还校验身份。早队列支持 Forward／Forward+，相机须关闭 Depth Priming。

HoURP 的合格材质自动读当前相机的屏幕结果。相机缺少有效结果时，保留烘焙阴影，实时可见度为中性。标准 URP 独立安装继续使用原生阴影。Environment 透明、Effect 描边和特殊混合、Hair 的 OIT 与 Fur 当前保留原生接收。

## 相机与镜头覆盖

在 Volume Profile 中选择 **Add Override → Ho Shadows**。相机的 Volume Layer Mask 和触发器决定生效的 Profile。Renderer 提供默认值、接收通道、容量与资源。按需勾选 **Ho Shadows** 的参数覆盖，未覆写的字段沿用相机原有配置和 Renderer 默认值。

| 分组 | 可调内容 |
| --- | --- |
| 主光与角色 | 启停角色局部阴影、单角色分辨率与固定 PCF 半径。软阴影半径取 `1–2` 个角色图集纹素，默认 `1.5`。 |
| Full 与附加灯 | 逐灯屏幕结果预算，范围 `0–16`。`0` 停止发布逐灯结果。 |
| 透明接收 | 早队列、常规透明和加权 OIT 的相机开关。Renderer 须启用对应通道。 |
| 光追阴影 | 显式关闭时，Full 忽略该相机的 RT 结果。采样和重建参数控制托管 RT，独立生产端使用自身的 Feature 与 Volume 设置。 |

关闭 **启用屏幕阴影** 会停止当前相机的 Ho Shadows 发布。URP 自身的阴影图集及材质烘焙阴影按原配置工作。

## 调试实时阴影

在 **Ho Shadows Volume → 调试** 选择主光、含 RT 的 Full 主光，或当前相机已解析的附加灯槽。每类都可检查实时可见度和来源。视图读取不透明接收面的当帧产品，在材质渐变、AO 和烘焙混合之前显示。附加灯槽从 `0` 开始，灯或预算变化时槽位可变。

可见度用灰度显示，黑色为遮挡，白色为无遮挡。来源图用蓝色表示原生、橙色表示角色局部、青绿色表示 RT。深灰色是无可见接收面的像素，紫色表示当前请求的产品缺失。默认调试模式为关闭，选择模式后可分别打开场景视图或游戏视图。

## Cast 接收遮罩

支持 `_ShadowReceiveMask` 的材质以线性 R 通道控制投影接收。可先制作一张左黑右白的灰度图。关闭 sRGB 导入，把贴图放入 Cast 接收遮罩槽，再让投影横跨黑白边界。为需要对照的阴影段开启 Cast 接收。黑区减少投影接收，白区保留材质设定的接收强度。阴影色、渐变、AO 与材质 SDF 继续分别设置。

![左半为黑色、右半为白色的 Cast 接收遮罩测试图](Images/Ho-Shadows-Cast-Receive-Mask.png)

## 具名镜头启用 RT

RT 默认关闭。已有独立 `Ho-RTShadow` 的镜头，由该 Feature 及其 Volume 控制生产，`Ho-Shadows` 自动接收同相机的有效结果。使用托管 RT 的镜头，由 `Ho-Shadows` 的 RT 生产开关及 **Ho Shadows Volume → 光追阴影** 控制。保留该镜头的 RT 灯、接收组和程序资源，在 **主光阴影来源（含 RT）** 调试视图确认接收面为青绿色，再在 Full 材质上查看投影。[Ho RT](Ho-RT.md)
