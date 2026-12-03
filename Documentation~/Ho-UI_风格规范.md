# Ho Renderer Feature 与 Volume 界面

## 添加入口与命名

Renderer Feature 的添加菜单、Renderer Data 标题和 Volume 标题使用同一个 Ho 名称。名称由 HoVolumeNames 声明，形式为「Ho + 模块名」，保留 GTAO、RTDI 等领域缩写和 Region Mask 等已使用的名称。序列化类型、脚本 GUID 和 shader 接口沿用原值。

添加菜单仅列出可用的公开类型，并按名称排序。验证夹具、旧别名和由其他 Feature 管理的实现从添加入口隐藏。

## Renderer Feature

Renderer Data 保存项目级的渲染能力、资源和默认参数。层、渲染队列、注入时机、Shader 和容量属于这里。可用性或接口依赖出现问题时显示一条具体诊断。其他说明写入字段或标题的悬浮提示。

Ho Feature 标题使用 Unity 原生折叠栏，逐相机启停由 Volume 控制。运行和调试默认关闭，添加 Feature 后不会自动安排效果绘制。已有项目应把可用效果的旧启用值明确写入 URP 默认 Volume，区域或镜头 Volume 可以覆盖它。

## Volume 与调试

使用原生字段、覆盖复选框和折叠栏。先显示启用和常用参数，调试默认折叠。覆盖复选框表示此 Profile 是否参与取值。运行时消费相机解析后的值，包括 URP 默认 Profile 给出的值。数值及资源参数可以沿用 Renderer 的默认设置。

角色特化、Image Process 和 Screen Process 继续使用各自的效果浏览器，调试放在各自 Volume 的「调试」折叠栏。中间结果和视图选择在这里编辑。最近一帧的状态只读。枚举标签保留简短视图名称，通道解释写在悬浮提示里。

Geometry Buffer 的 Volume 同时容纳几何和材质调试。两者同时有显示请求时，优先显示几何。Region Mask 的标签、部件和组选区继续由物体组件声明，Volume 控制相机输出和预览。

## 调度与诊断

依赖错误应指出缺少的 Feature 或限制条件。编排申请与阶段约束以 Renderer Feature 顺序契约为准。 [Renderer Feature 顺序](Ho-RenderFeatureOrdering.md) · [调试约定](Ho-Debug.md)
