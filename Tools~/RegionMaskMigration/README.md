# BREAK_URP 区域遮罩迁移

在工程副本的 `Assets/Editor` 中放入 `BreakUrpRegionMaskMigration.cs`，用 Unity 批处理执行 `BreakUrpRegionMaskMigration.Run`。`HO_REGION_MIGRATION_REPORT` 指定报告文件名前缀。

1. 留空 `HO_REGION_MIGRATION_MODE` 执行扫描，核对表面登记数量与场景、Prefab 范围。
2. 设为 `bind`，按实际旧归属生成可重叠选区，保留已配置的场景级名称，并写入角色阴影、光追接收、边光和角色特化绑定。Prefab 基础资产先于实例处理。
3. 设为 `finalize`，用已验证的「表面范围」显式登记 Renderer，清除旧部件列表。选区排序与表面编号分开。
4. 用 `StageBreakUrpRegionMasks.py --project <源工程> --migrated <迁移副本> --output <暂存目录> <bind.files> <finalize.files>` 提取遮罩和效果绑定改动。暂存脚本保留源工程中的其他组件和场景数据。
5. 在副本中重开暂存的资产，再执行 `finalize` 核对零改动。可设置 `HO_REGION_MIGRATION_SCENE` 并执行 `BreakUrpRegionMaskMigration.SnapshotScene`，比较迁移前后的表面、共享选区、角色特化和阴影接收成员。

每轮的 `.files` 记录成功写入的场景和 Prefab，`.log` 记录区域遮罩统计。正式工程使用暂存目录中已验证的改动。若 Unity 因已有的缺失脚本拒绝保存 Prefab，可在副本中临时加载归档脚本，再由暂存脚本保留原组件数据。
