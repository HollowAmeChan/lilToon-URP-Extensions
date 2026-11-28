# PLR 探针预算与厚度回归

将 [PlanarProbeBudgetChecks.cs](PlanarProbeBudgetChecks.cs) 复制到已安装当前扩展包和 Environment URP 的隔离 HoURP 项目 `Assets/Editor`，用 Unity 6000.3.15f1 的图形 batch 运行 `-executeMethod PlanarProbeBudgetChecks.RunBatch`。分别使用 `-force-d3d11` 和 `-force-d3d12`，保留独立日志。夹具创建自己的 Renderer Data，直接使用组件调度并在验证后退出。

- 四个作者分别放置的共面探针都可见，按优先级恰好保留三个并绑定三个材质槽。重复渲染时命中三个有效缓存。另一个相机取得独立的资源。探针禁用或相机剔除所有接收面后，旧产品失效。
- 一个大探针覆盖四块人工样本，检查镜面上、位于淡出带、超出厚度和倾斜 75° 的接收面。使用同一个已知白色镜像目标，通过打开与关闭的像素差读回厚度与法线门控。
- 平移、滚转和宽画幅改变后，反射覆盖到画面边缘，静止机位继续复用捕获。胶囊 AO 四组合验证底色和反射增量使用同一份可见度，材质槽原有属性在相机结束时恢复。

| API | 候选／使用源／初次捕获 | 复用 | 镜面／淡出带／厚度外／斜面 HDR 增量 |
| --- | --- | --- | --- |
| D3D11 | 4／3／3 | 3 | 0.99954／0.49954／0／0 |
| D3D12 | 4／3／3 | 3 | 0.99954／0.49954／0／0 |

日志包含 `HO_PLR_BUDGET_PASSED`、`HO_PLR_INFLUENCE_PASSED`、`HO_PLR_VIEW_MOTION_PASSED` 和 `HO_PLR_CAPSULE_AO_PASSED`。 [D3D11 日志](D:/Temp/HoPLRMaterialCutover-20261129/probe-capsule-fixed-d3d11.log) · [D3D12 日志](D:/Temp/HoPLRMaterialCutover-20261129/probe-capsule-fixed-d3d12.log)
