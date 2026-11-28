# Shared planar probe validation

`HoPlanarSharedProbeValidation` creates a forward URP renderer, one probe and two coplanar opaque receivers. The reflected view contains an offset red block and a green block of a different shape. The fixture computes receiver sample positions from the mirrored camera geometry, then captures the probe disabled, enabled and disabled again.

The check requires one capture, two receiver draws and a reflection mip chain. The red and green objects must appear on their respective floor halves. Disabling the probe restores the original floor samples. The renderer stays free of Renderer Features, the material slots are preserved, and both receiver visibility flags are restored after the capture.

Use a physical Unity 6000.3.15f1 batch project under a directory named `Temp~`. Install the current Extensions package and the URP / Config pair being tested. Copy `HoPlanarSharedProbeValidation.cs` to `Assets/Editor` in that isolated project. Run once per API with a fresh `TestResults/HoPlanarReflectionP1/<API>` directory. The fixture writes off/on/off images, a capture image and a JSON report.

```powershell
$project = 'D:/Temp/HoPlanarProbeSmoke/Temp~/Project'
$editor = 'C:/Program Files/Unity/Hub/Editor/6000.3.15f1/Editor/Unity.exe'
unity run $project --editor-path $editor --timeout 180 --log-file 'D:/Temp/HoPlanarProbeSmoke/d3d11.log' --no-tail -- -force-d3d11 -job-worker-count 2 -executeMethod HoPlanarSharedProbeValidation.Run
unity run $project --editor-path $editor --timeout 180 --log-file 'D:/Temp/HoPlanarProbeSmoke/d3d12.log' --no-tail -- -force-d3d12 -job-worker-count 2 -executeMethod HoPlanarSharedProbeValidation.Run
```

Marker `PLR_P1_SHARED_PROBE_PASSED` records the backend-specific success. The test uses synthetic opaque materials to qualify the real capture and draw path. Capture content policy, the three-probe budget under contention, authored material synchronization and saved-scene comparisons belong to separate tests.
