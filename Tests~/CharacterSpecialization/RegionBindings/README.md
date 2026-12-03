# Character region SRV lifecycle regression

2026-12-04, Unity 6000.3.15f1, URP 17.3, Direct3D12, RTX 4060.

The material writers declare `_HoCharacterRegionMasks` even when the runtime
semantic gate is disabled. D3D12 requires a live StructuredBuffer for the draw.
The old `Release` set `shuttingDown`, suppressed the zero fallback, then disposed
both buffers. `Application.quitting` also runs when leaving Editor Play Mode,
so later Editor draws could remain without an SRV.

`Release` now clears availability, binds the valid zero fallback, and retires
only the semantic data. Actual Editor quit and assembly unload use `Shutdown`;
the next domain initialization recreates the fallback. Entered Edit/Play events
also ensure initialization when Domain Reload is disabled. Publishing real
semantics and the shader ABI are unchanged.

## Recorded checks

- `srv-baseline.json`: old code reproduced a missing SRV and skipped draw. The
  witness stayed at the magenta clear color. `passed` means the old defect was
  successfully reproduced, not that the old implementation was correct.
- `srv-result.json`: fixed code passed 42 assertions and nine actual GPU probe
  draws, including a direct draw immediately after Release with no camera or
  Reset callback. Real subject/face semantics projected `0x103` and rebuilt
  correctly after release. No-source capture and final shutdown/reinit passed.
- `playmode.json`: two real Editor Play Mode entry/exit cycles passed, first
  without Domain Reload, then with normal Domain Reload. This verifies resource
  lifetime across the transitions, not a rendered production camera comparison.

The GPU probe unconditionally reads buffer element zero. It checks the shared
SRV contract directly; these are not separate visual regressions for every
Skin/Eye/Cloth/Hair/Effect pass. Fixed GPU and Play Mode logs contained no
missing-SRV or shader compile error. Full logs remain under
`D:/Temp/HoRegionSrv-20261204/`.

## Re-run

Use an isolated project at `D:/Temp/HoRegionMaskP1-20261203/Project`, with the
current extension package installed. Copy the three source files from this
folder into its `Assets/Editor` directory. Do not run these harnesses in a
production project: they replace the loaded scene with an empty test scene.

```powershell
unity run D:/Temp/HoRegionMaskP1-20261203/Project --editor-version 6000.3.15f1 --timeout 180 --no-tail --log-file D:/Temp/HoRegionSrv-20261204/srv-fixed.log -- -force-d3d12 --burst-disable-compilation -executeMethod RegionSrvBindingChecks.Run
unity open D:/Temp/HoRegionMaskP1-20261203/Project --editor-version 6000.3.15f1 --batchmode --args '-force-d3d12 --burst-disable-compilation -executeMethod RegionSrvPlayModeChecks.Run -logFile D:/Temp/HoRegionSrv-20261204/playmode.log'
```

The second harness exits automatically after both Play Mode cycles, restoring
its original Enter Play Mode settings. The GPU harness accepts
`HO_REGION_SRV_OUTPUT` as an alternate report directory. `RunBaseline` must only
be used against the old implementation and intentionally produces the native
missing-SRV diagnostic.
