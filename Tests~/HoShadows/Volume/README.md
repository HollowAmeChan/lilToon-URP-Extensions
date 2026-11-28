# Ho Shadows Volume 与调试回归

在独立 Unity 6000.3.15f1 工程中接入 HoURP 17.3 和本包，将 `HoShadowsVolumeProbe.cs` 复制到 `Assets/Editor`。使用 D3D11 和 RenderGraph，报告写入新建空目录。

```powershell
$env:HO_SHADOWS_VOLUME_OUTPUT = 'D:/Temp/HoShadowsVolumeProbe/d3d11'
New-Item -ItemType Directory -Path $env:HO_SHADOWS_VOLUME_OUTPUT | Out-Null
unity run $project --editor-version 6000.3.15f1 --timeout 240 --no-tail `
  --log-file "$env:HO_SHADOWS_VOLUME_OUTPUT/unity.log" -- `
  -force-d3d11 --burst-disable-compilation -executeMethod HoShadowsVolumeProbe.Run
```

夹具交替提交两个拥有不同 Volume Layer Mask 的 Base 相机，把 `StandardRequest` 更新过的 Volume 栈与随后的 `SingleCameraRequest` 分开检查。主光和逐灯帧数据必须属于当前相机。附加灯预算覆盖 0、1 和沿用 Feature 的默认值，同时检查逐灯输出槽存在与缺失。

当前主光和逐灯产品在最终画面呈现灰度。移除投影、预算归零或选择缺失的槽应呈现紫色。关闭调试后恢复原相机色图。Volume 停用 B 相机的 Ho Shadows 后，B 无当前帧产品，A 仍恢复默认运行。通过时日志含 `HO_SHADOWS_VOLUME_OK`，`shadows-volume-report.json` 的 `passed` 为 `true`。

Unity 6000.3.15f1／D3D11 的 14 项回归全部通过。三种缺失结果均显示 13,824 个紫色像素。关闭调试、停用 B 相机、恢复 A 相机的对照图中，最大 RGB 分量差为 0。
