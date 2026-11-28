# 旧平面反射表面的迁移回归

打开 Unity 菜单「HoLil → 平面反射 → 迁移旧表面」，或从旧表面组件的上下文菜单进入。选定旧表面后，先执行「只读预检」。留空「现有探针」会依据旧镜面的当前世界姿态和捕获设置新建探针。指定探针时由该探针的镜面及捕获设置接管。只有明确允许扩展时才会增加该探针的影响半径。预检会列出选定材质槽、子网格和覆盖目标 Renderer 所需的范围。

目标材质槽须已关闭旧平面反射接收。共享材质可以先复制，只在要迁移的槽位使用并关闭旧接收。转换会添加新绑定、保留旧组件的数据并停用它。可在同一个 Undo 步骤中撤销场景转换。重新迁移已绑定的同一个子网格会返回现有探针。透明、裁切、静态合批及无法确定唯一来源材质的接收面有明确的阻止原因。

## 隔离测试

在 Unity `6000.3.15f1` 的独立工程中安装 HoURP、HoURPConfig、HoShader Environment 和当前扩展包。将 [HoPlanarMigrationChecks.cs](HoPlanarMigrationChecks.cs) 复制到该工程 `Assets/Editor`，再执行以下命令。测试会新建场景和材质资产，应使用测试工程。

```powershell
unity run 'D:/Temp/HoPLRP3Migration-20261129/Project' --editor-path 'C:/Program Files/Unity/Hub/Editor/6000.3.15f1/Editor/Unity.exe' --timeout 300 --no-tail -- -nographics -executeMethod HoPlanarMigrationChecks.Run
```

隔离测试在 Unity `6000.3.15f1` 以退出码 0 完成，记录 `HO_PLR_MIGRATION_PASSED 37 checks`。覆盖预检无写入、旧材质开关拦截、镜面与捕获参数保留、影响范围、原材质不变、重复转换、显式追加及范围变更、追加时保留底网格、沿视线投到镜面、Undo／Redo，以及透明、多槽、标记为 Batching Static 的拦截。检查涉及编辑器和场景数据。首次无图形导入报告了其他 Shader 的采样资源提示，退出时记录四项未定位的原生持久分配。 [隔离运行日志](<D:/Temp/HoPLRP3Migration-20261129/p3-migration-static.log:337>)

与拆分后的 Environment 包联测通过 42 项。旧兼容 Shader 继续导入旧反射强度和色调。普通 Lit 去除这些字段后，探针首次同步使用自己的反射默认值，仍读取底材质的环境反射权重。后续同步保留已编辑的探针强度。 [拆分包联测](<D:/Temp/HoPLRP3Migration-20261129/p4-environment-split-migration-retry.log:366>)
