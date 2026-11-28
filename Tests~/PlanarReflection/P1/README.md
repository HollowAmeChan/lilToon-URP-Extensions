# Shared planar probe validation

`HoPlanarSharedProbeValidation` creates a forward URP renderer, one probe and two coplanar opaque receivers. The reflected view contains an offset red block and a green block of a different shape. The fixture computes receiver sample positions from the mirrored camera geometry, then captures the probe disabled, enabled and disabled again.

The check requires one capture, two receiver draws and a reflection mip chain. The red and green objects must appear on their respective floor halves. The receivers use different material instances and metallic responses. Disabling the probe restores the original floor samples. The renderer stays free of Renderer Features, the material slots are preserved, and both receiver visibility flags are restored after the capture.

The same fixture reads back three compositing cases. Linear fog attenuates the reflection increment, an opaque foreground cube fully hides the receiver at the sample point, and four-sample MSAA preserves the interior reflection. A bound green mesh outside the receiving thickness tests whether keeping its base geometry in the capture controls the reflected image while restoring its main-view visibility. A receiver lifted 115 mm checks both projection modes. The small green reflection moves between pixel `(174,138)` on the actual surface and `(174,131)` when projected onto the probe plane. The combined check passed on D3D11 and D3D12. [D3D11 run](<D:/Temp/HoPLRProbeRuntime-20261129/p1-projection-d3d11.log:391>) · [D3D12 run](<D:/Temp/HoPLRProbeRuntime-20261129/p1-projection-d3d12.log:358>)

An isolated Win64 Player build with zero Renderer Features loaded the hidden receiver and tent prefilter shaders from package Resources. The D3D11 and D3D12 Players each found the named passes and read back mip 2 after two tent passes. Across its 16 texels the HDR value stayed at `(2.7500, 1.2500, 0.3748)` within FP16 quantization. [Win64 build](<D:/Temp/HoPLRP3Migration-20261129/plr-player-build.log:7869>) · [D3D11 Player](<D:/Temp/HoPLRP3Migration-20261129/plr-player-d3d11.log:26>) · [D3D12 Player](<D:/Temp/HoPLRP3Migration-20261129/plr-player-d3d12.log:28>)

Use a physical Unity 6000.3.15f1 batch project under a directory named `Temp~`. Install the current Extensions and Environment URP packages and the URP / Config pair being tested. Copy `HoPlanarSharedProbeValidation.cs` to `Assets/Editor` in that isolated project. Run once per API with a fresh `TestResults/HoPlanarReflectionP1/<API>` directory. The fixture writes off/on/off images, a capture image and a JSON report.

```powershell
$project = 'D:/Temp/HoPlanarProbeSmoke/Temp~/Project'
$editor = 'C:/Program Files/Unity/Hub/Editor/6000.3.15f1/Editor/Unity.exe'
unity run $project --editor-path $editor --timeout 180 --log-file 'D:/Temp/HoPlanarProbeSmoke/d3d11.log' --no-tail -- -force-d3d11 -job-worker-count 2 -executeMethod HoPlanarSharedProbeValidation.Run
unity run $project --editor-path $editor --timeout 180 --log-file 'D:/Temp/HoPlanarProbeSmoke/d3d12.log' --no-tail -- -force-d3d12 -job-worker-count 2 -executeMethod HoPlanarSharedProbeValidation.Run
```

Marker `PLR_P1_SHARED_PROBE_PASSED` records the backend-specific success. The test uses synthetic opaque materials to qualify the real capture and draw path. Capture content policy, the three-probe budget under contention, authored material synchronization and saved-scene comparisons belong to separate tests.
