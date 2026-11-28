# PLR 探针预算与厚度回归

将 [PlanarProbeBudgetChecks.cs](PlanarProbeBudgetChecks.cs) 复制到已安装当前扩展包的隔离 HoURP 项目 `Assets/Editor`，用 Unity 6000.3.15f1 的图形 batch 运行 `-executeMethod PlanarProbeBudgetChecks.Run`。分别使用 `-force-d3d11` 和 `-force-d3d12`，保留独立日志。夹具创建自己的 Renderer Data，直接使用组件调度。

- 四个作者分别放置的共面探针都可见，按优先级恰好保留三个并提交三个接收绘制。重复渲染时命中三个有效缓存。另一个相机取得独立的资源。探针禁用或相机剔除所有接收面后，旧产品失效。
- 一个大探针覆盖四块人工样本，检查镜面上、位于淡出带、超出厚度和倾斜 75° 的接收面。使用同一个已知白色镜像目标，通过打开与关闭的像素差读回厚度与法线门控。

| API | 候选／使用源／初次捕获 | 复用 | 镜面／淡出带／厚度外／斜面 HDR 增量 |
| --- | --- | --- | --- |
| D3D11 | 4／3／3 | 3 | 0.99954／0.49954／0／0 |
| D3D12 | 4／3／3 | 3 | 0.99954／0.49954／0／0 |

日志标记为 `HO_PLR_BUDGET_PASSED` 与 `HO_PLR_INFLUENCE_PASSED`。 [D3D11 日志](D:/Temp/HoPLRProbeRuntime-20261129/p2-influence-d3d11.log) · [D3D12 日志](D:/Temp/HoPLRProbeRuntime-20261129/p2-influence-d3d12.log)
