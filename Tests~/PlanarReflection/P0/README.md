# PLR 实施基线

执行分支从扩展仓库的 `41dc59c600e243079685a179de5d17450bde0e25` 开始。阶段和生产验收见 [执行计划](../../../Documentation~/计划/Ho-PLR-Execution-Plan.md)。

| 依赖 | 基线提交 |
| --- | --- |
| HoUrp17.3.0 | `f86e12c26fbbd51923d1a04065f3094fee3b5351` |
| HoUrpConfig17.0.3 | `c4f66e2d52bbad3f477a1db0256d67807a10e5cf` |
| HoShader | `9f66e22e256221b59096d7d02aa17daaeac772a3` |
| BREAK_URP | `d12fc6a096666c39b70d538004187e821d2d6d7e` |

BREAK_URP 的生产画面基线使用当前保存的工作区资产。开工时有未提交的生产资产，场景试验需要额外保存实际复制到隔离工程的依赖清单和文件指纹。提交号用于定位来源版本。

## 无材质槽绘制夹具

在 Unity `6000.3.15f1` 的隔离 URP 工程中安装上述 HoURP 和 HoURPConfig，将本目录三个源码复制到工程的 `Assets/Editor`。夹具现场创建 Renderer 和两个测试相机，以两张固定的线性纹理模拟每台相机各自的捕获源。

```powershell
$project = 'D:/Temp/HoPLRImplicitDraw/Project'
$editor = Join-Path $project 'Assets/Editor'
New-Item -ItemType Directory -Force -Path $editor | Out-Null
Copy-Item -LiteralPath 'Tests~/PlanarReflection/P0/ImplicitPlanarReceiverWitness.cs' -Destination $editor
Copy-Item -LiteralPath 'Tests~/PlanarReflection/P0/ImplicitPlanarBase.shader' -Destination $editor
Copy-Item -LiteralPath 'Tests~/PlanarReflection/P0/ImplicitPlanarOverlay.shader' -Destination $editor
unity run $project --editor-path 'C:/Program Files/Unity/Hub/Editor/6000.3.15f1/Editor/Unity.exe' `
  --timeout 180 --log-file (Join-Path $project 'plr-implicit-d3d12.log') --no-tail -- `
  -force-d3d12 -executeMethod ImplicitPlanarReceiverWitness.Run
```

换成 `-force-d3d11` 和独立日志复跑。成功标记为 `IMPLICIT_PLR_DRAW_PASSED`，日志应有四次提交。检查相机 A 指定左子网格、相机 B 指定右子网格、A→B→A 的纹理隔离、关闭后的无残留、底层深度不存在时的拒绝，以及原材质槽引用。

| 2026-11-29 原始试验 | 相机 A 左／右 RGB | 相机 B 左／右 RGB |
| --- | --- | --- |
| D3D11 | `(.751,.100,.100)` / `(.100,.100,.100)` | `(.100,.100,.100)` / `(.100,.602,.100)` |
| D3D12 | `(.751,.100,.100)` / `(.100,.100,.100)` | `(.100,.100,.100)` / `(.100,.602,.100)` |

原始试验用相同的三份夹具文件，挂载本机 HoURP 工作区。两个 API 均正常退出。Shader 仅覆盖静态不透明网格的叠加时序和数据绑定。旧捕获、AO 隔离和生产 HDR 画面分别记录。 [D3D11 原始日志](<D:/Temp/HoPlanarImplicitDraw-20261129/witness-d3d11.log:351>) · [D3D12 原始日志](<D:/Temp/HoPlanarImplicitDraw-20261129/witness-d3d12.log:3479>)

## 旧捕获和羽啾画面

- 旧捕获使用独立工程和提交归档，按 [AO／PLR 对照](../../GTAO/PlanarReflection/README.md) 复跑。D3D11 与 D3D12 各通过 18 项检查。两种斜裁剪状态下反射 AO 均为 1，主相机读回原有的 0、0.25 和 1。两个进程退出时各报告四份尚未定位的持久分配。 [旧捕获复跑记录](D:/Temp/HoPlanar-P0-AOReplay-20261129/p0-ao-baseline-report.json)
- 隔离工程复制羽啾保存的场景、Renderer 与 550 个依赖文件，固定包提交。保存机位 D3D12、TAA、640×360、每组预热 8 帧，在内存关闭性能 HUD 并统一读回方向。旧路由关闭／开启／再次关闭时，捕获和材质有效状态均为 0／1／0。捕获 1024×576，共 11 级 mip。地板掩码内每像素最大 RGB 通道的平均变化为 0.03544581，关闭重复对照为 0.000009968。此机位镜像源是约 0.03549 的清屏灰色，可验收接收开关。把隔离相机对准角色脚下并拓宽到 30° 后，可以读回角色倒影和非均匀 HDR mip，作为投影和反射几何对照。
- 生产场景和当前工作区 Renderer 配置是按文件指纹重放的。场景引用的 Ho Shadows Volume 脚本尚在并行工作区，提交归档中的渲染包未加载该脚本；PLR 的 Volume、Feature 与 Floor 材质均已解析。幅度与耗时以同一隔离输入 A/B 对照，迁移前再核对当前生产包图。 [生产依赖快照](D:/Temp/HoPLRP0Feather-20261129/asset-manifest.json) · [未提交输入清单](D:/Temp/HoPLRP0Feather-20261129/dirty-saved-inputs.json) · [羽啾 HDR 基线](D:/Temp/HoPLRP0Feather-20261129/Artifacts-Direct3D12-saved-camera-clean/feather-plr-baseline.json)
- 羽啾 30° 倒影验证机位在 D3D11／D3D12 均读回角色，镜像 HDR 峰值 3.184。地板投影掩码的打开差分约 0.04075，关闭重复差分约 0.00040。D3D12 的六个预热后样本中，实际镜像 GPU 中位数 2.156 ms，复制与预过滤 0.288 ms。Profiler 记录该探针 RT 合计约 16.51 MiB。两项 GPU 计时是此机位和本机的基线。 [倒影试验与计时](D:/Temp/HoPLRP0Feather-20261129/feather-p0-summary.json)
