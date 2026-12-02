using System;
using System.Collections.Generic;
using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    /// <summary>
    /// 部件表与选择表的**唯一真值**：
    /// <list type="bullet">
    /// <item>把各 <see cref="HoObjectBufferGroup"/> 的条目编成两级 palette（组行 + 部件行）；</item>
    /// <item>分配 16 bit 表面 ID（范围 8 + 槽位 8）与独立选区 ID；</item>
    /// <item>上传 <see cref="GraphicsBuffer"/> 并发布全局。</item>
    /// </list>
    /// 规则（OB 架构 §5.3 / §5.11）：像素里只有索引、属性永远在表里；两级是为了让稀疏的
    /// <c>角色&lt;&lt;8 | 槽位</c> 能定位到稠密行；越界一律回 unknown 行而**不是 clamp 行号**
    /// （clamp 会落到别的角色的行上，读出来看着合法其实是错的）。
    /// <para>
    /// public：消费端（ScreenProcess 规则、AOV 导出、调试与编辑器）需要按名字查 ID、按 ID 查行，
    /// 这是它们与本 feature 之间的只读接口。
    /// </para>
    /// </summary>
    public static partial class HoObjectBufferRegistry
    {
        private static readonly List<HoObjectBufferGroup> Groups = new List<HoObjectBufferGroup>();
        private static readonly HashSet<HoObjectBufferGroup> InvalidGroups = new HashSet<HoObjectBufferGroup>();
        private static readonly Dictionary<uint, int> PartRowByPartId = new Dictionary<uint, int>();
        private static readonly Dictionary<string, uint> SelectionIdByName = new Dictionary<string, uint>(StringComparer.Ordinal);
        private static readonly Dictionary<(int, string), uint> LocalSelectionIds = new Dictionary<(int, string), uint>();
        private static readonly List<string> PartNames = new List<string>();
        private static readonly List<string> SelectionNames = new List<string>();
        private static readonly List<string> GlobalSelectionNames = new List<string>();

        private static HoObjectPartData[] partRows = Array.Empty<HoObjectPartData>();
        private static HoObjectGroupData[] groupRows = Array.Empty<HoObjectGroupData>();
        private static HoObjectSelectionData[] selectionRows = Array.Empty<HoObjectSelectionData>();

        private static GraphicsBuffer partBuffer;
        private static GraphicsBuffer groupBuffer;
        private static GraphicsBuffer selectionBuffer;

        private static bool dirty = true;
        private static int version;
        private static bool warnedMissingGraphicsBufferSupport;

        /// <summary>每帧由 feature 读取：表内容变了才需要重传。</summary>
        public static int Version => version;

        public static int PartRowCount => partRows.Length;

        public static int SelectionCount => Mathf.Max(0, selectionRows.Length - 1);
        internal static int DeclaredSelectionCount => LocalSelectionIds.Count;

        public static GraphicsBuffer PartBuffer => partBuffer;

        public static GraphicsBuffer GroupBuffer => groupBuffer;

        public static GraphicsBuffer SelectionBuffer => selectionBuffer;

        internal static bool IsGroupValid(HoObjectBufferGroup group)
        {
            return group != null && !InvalidGroups.Contains(group);
        }

        /// <summary>平台是否支持 palette 需要的 StructuredBuffer（决策 8 的前置条件）。</summary>
        public static bool SupportsStructuredBuffer => SystemInfo.graphicsShaderLevel >= 45;

        public static void Register(HoObjectBufferGroup group)
        {
            if (group == null || Groups.Contains(group))
            {
                return;
            }

            Groups.Add(group);
            MarkDirty();
        }

        public static void Unregister(HoObjectBufferGroup group)
        {
            if (group == null || !Groups.Remove(group))
            {
                return;
            }

            MarkDirty();
        }

        public static void MarkDirty()
        {
            dirty = true;
        }

        /// <summary>取部件 ID 在部件表里的行号；未注册返回 <see cref="HoObjectBufferPaletteLimits.UnknownRow"/>。</summary>
        public static int GetPartRow(uint partId)
        {
            EnsureBuilt();
            return PartRowByPartId.TryGetValue(partId, out int row) ? row : HoObjectBufferPaletteLimits.UnknownRow;
        }

        /// <summary>取场景级引用名称对应的选区 ID。未登记返回 0。</summary>
        public static uint GetSelectionId(string selectionName)
        {
            EnsureBuilt();
            return SelectionIdByName.TryGetValue(selectionName ?? string.Empty, out uint id)
                ? id
                : HoObjectBufferPaletteLimits.UnknownSelectionId;
        }

        public static uint GetSelectionId(HoObjectBufferGroup owner, string localId)
        {
            EnsureBuilt();
            return owner != null && IsGroupValid(owner) && !string.IsNullOrEmpty(localId) &&
                LocalSelectionIds.TryGetValue((owner.groupId, localId), out uint id) ? id : 0u;
        }

        /// <summary>部件行的只读视图（debug / AOV manifest / 编辑器用）。</summary>
        public static bool TryGetPartRowData(int row, out HoObjectPartData data)
        {
            EnsureBuilt();
            if (row < 0 || row >= partRows.Length)
            {
                data = default;
                return false;
            }

            data = partRows[row];
            return true;
        }

        internal static ReadOnlySpan<HoObjectPartData> GetGroupPartRows(int groupId)
        {
            EnsureBuilt();
            HoObjectGroupData group = groupRows[groupId];
            return partRows.AsSpan((int)group.rowBase, (int)group.slotCount);
        }

        public static bool TryGetSurfaceName(uint partId, out string name)
        {
            EnsureBuilt();
            int row = GetPartRow(partId);
            if (row > 0 && row - 1 < PartNames.Count)
            {
                name = PartNames[row - 1];
                return true;
            }

            name = string.Empty;
            return false;
        }

        public static bool TryGetSelectionName(uint selectionId, out string name)
        {
            EnsureBuilt();
            int index = (int)selectionId - 1;
            if (selectionId > 0 && index < SelectionNames.Count)
            {
                name = SelectionNames[index];
                return true;
            }

            name = string.Empty;
            return false;
        }

        public static bool TryGetSelectionRowData(uint selectionId, out HoObjectSelectionData data)
        {
            EnsureBuilt();
            if (selectionId == 0 || selectionId >= selectionRows.Length) { data = default; return false; }
            data = selectionRows[selectionId];
            return true;
        }

        /// <summary>按需重建表并（重新）上传。渲染线程每帧调用一次即可。</summary>
        public static void EnsureBuilt()
        {
            if (!dirty)
            {
                return;
            }

            dirty = false;
            foreach (var group in Groups) group?.ClearIdentity();
            Build();
            foreach (var group in Groups)
                if (IsGroupValid(group)) group.ApplyIdentity((int)groupRows[group.groupId].slotCount);
            BuildSelectionMembership();
            Upload();
            version++;
        }

        private static void Build()
        {
            PartRowByPartId.Clear();
            PartNames.Clear();
            SelectionIdByName.Clear();
            LocalSelectionIds.Clear();
            SelectionNames.Clear();
            GlobalSelectionNames.Clear();
            InvalidGroups.Clear();

            // 组行固定 256 行，按 groupId 直接索引；行 0 保留给 unknown。
            var groups = new HoObjectGroupData[HoObjectBufferPaletteLimits.MaxGroups];
            groups[0] = new HoObjectGroupData { rowBase = 0, slotCount = 0, tags = 0 };

            // 部件行 0 = unknown：RSUV 未被写入或因重载被重置时索引会变成 0，必须看得见。
            var parts = new List<HoObjectPartData>(Mathf.Min(HoObjectBufferPaletteLimits.MaxPartRows, 256))
            {
                new HoObjectPartData
                {
                    partId = 0,
                    nameHash = 0,
                    tags = 0,
                    displayColor = new Vector4(1f, 0f, 1f, 1f)
                }
            };

            // 选择行 0 = 无选择。
            var selections = new List<HoObjectSelectionData>
            {
                new HoObjectSelectionData
                {
                    selectionId = 0,
                    nameHash = 0,
                    displayColor = new Vector4(0f, 0f, 0f, 1f)
                }
            };

            // 确定性顺序：按场景层级路径，其次实例 ID（同一个场景每次都是同一个顺序）。
            var orderedGroups = new List<HoObjectBufferGroup>(Groups);
            orderedGroups.Sort(CompareGroups);

            // 组 ID 由这里分配，于是"两个组件抢同一个号"从"硬错误"变成"根本不会发生"：
            //   ① 先认领组件上已经写好的号——旧场景里手填的值、以及上次分配的结果，都保持不动；
            //   ② 没号（0）或撞车的，按上面的稳定顺序补到最小可用号，并在编辑器期写回组件。
            // ② 的"写回"是关键：不落盘的话，新建/删除别的组件会让已有组重新编号，
            // 导出的 AOV 与名字的对应关系就跟着漂移了。
            var takenGroupIds = new bool[HoObjectBufferPaletteLimits.MaxGroups];
            var unassignedGroups = new List<HoObjectBufferGroup>();
            for (int i = 0; i < orderedGroups.Count; i++)
            {
                HoObjectBufferGroup candidate = orderedGroups[i];
                if (candidate == null)
                {
                    continue;
                }

                int claimedId = Mathf.Clamp(candidate.groupId, 0, HoObjectBufferPaletteLimits.MaxGroups - 1);
                if (claimedId > 0 && !takenGroupIds[claimedId])
                {
                    takenGroupIds[claimedId] = true;
                    continue;
                }

                unassignedGroups.Add(candidate);
            }

            int nextGroupId = 1;
            var overflowGroups = new List<HoObjectBufferGroup>();
            for (int i = 0; i < unassignedGroups.Count; i++)
            {
                while (nextGroupId < takenGroupIds.Length && takenGroupIds[nextGroupId])
                {
                    nextGroupId++;
                }

                if (nextGroupId >= takenGroupIds.Length)
                {
                    overflowGroups.Add(unassignedGroups[i]);
                    continue;
                }

                takenGroupIds[nextGroupId] = true;
                AssignGroupId(unassignedGroups[i], nextGroupId);
            }

            for (int i = 0; i < overflowGroups.Count; i++)
            {
                InvalidGroups.Add(overflowGroups[i]);
            }

            if (overflowGroups.Count > 0)
            {
                Debug.LogError(
                    $"[Ho-ObjectBuffer] 组 ID 已用满（上限 {HoObjectBufferPaletteLimits.MaxGroups - 1} 个组），" +
                    $"本帧没有身份的是：{DescribeGroups(overflowGroups)}。");
            }

            int selectionCount = 0;
            uint RegisterSelection(HoObjectBufferSelectionEntry entry, string displayName, bool shared = false)
            {
                uint id = (uint)++selectionCount;
                SelectionNames.Add(displayName);
                selections.Add(new HoObjectSelectionData
                {
                    selectionId = id,
                    nameHash = HoObjectBufferHash.Compute(displayName),
                    reserved = shared ? 1u : 0u,
                    displayColor = entry.displayColor
                });
                return id;
            }
            HoObjectBufferGroup.ResolveSurfaceOwners();
            for (int groupIndex = 0; groupIndex < orderedGroups.Count; groupIndex++)
            {
                HoObjectBufferGroup group = orderedGroups[groupIndex];
                if (!IsGroupValid(group))
                {
                    continue;
                }
                int groupId = Mathf.Clamp(group.groupId, 0, HoObjectBufferPaletteLimits.MaxGroups - 1);
                if (groupId == 0)
                {
                    // 角色 0 保留：它的 partId 全部落在 0..255，与 "partId 0 = unknown" 冲突。
                    continue;
                }

                HoObjectGroupData groupData = groups[groupId];
                groupData.rowBase = (uint)parts.Count;
                groupData.slotCount = 0;
                // 组行的 tags 保留在结构里但目前恒 0：没有任何消费端读它，
                // "整组"语义用组 ID 判定即可（OB 架构 §1.2 的两级表里组行只有 组名 / 朝向来源）。
                groupData.tags = 0;

                var surfaces = group.OwnedSurfaces;
                int count = Mathf.Min(surfaces.Count, HoObjectBufferPaletteLimits.MaxSlotsPerGroup,
                    HoObjectBufferPaletteLimits.MaxPartRows - parts.Count);
                if (count < surfaces.Count)
                    Debug.LogWarning($"[Ho Region Mask] '{group.name}' 的表面登记超过容量，只有 {count} 个表面获分配身份。", group);

                for (int slot = 0; slot < count; slot++)
                {
                    uint identity = MakePartId(groupId, slot);
                    PartRowByPartId.Add(identity, parts.Count);
                    PartNames.Add(surfaces[slot].name);
                    parts.Add(new HoObjectPartData { partId = identity, displayColor = group.surfaceDebugColor });
                }
                groupData.slotCount = (uint)count;

                groups[groupId] = groupData;

                foreach (var entry in group.selections)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.name) || string.IsNullOrEmpty(entry.localId)) continue;
                    var localKey = (groupId, entry.localId);
                    if (!LocalSelectionIds.ContainsKey(localKey))
                        LocalSelectionIds.Add(localKey, RegisterSelection(entry, $"{group.name} / {entry.name}"));
                    string sharedName = entry.sharedName;
                    if (!string.IsNullOrEmpty(sharedName) && !SelectionIdByName.ContainsKey(sharedName))
                    {
                        SelectionIdByName.Add(sharedName, RegisterSelection(entry, sharedName, shared: true));
                        GlobalSelectionNames.Add(sharedName);
                    }
                }
            }

            partRows = parts.ToArray();
            groupRows = groups;
            selectionRows = selections.ToArray();
        }

        private static void Upload()
        {
            if (!SupportsStructuredBuffer)
            {
                if (!warnedMissingGraphicsBufferSupport)
                {
                    warnedMissingGraphicsBufferSupport = true;
                    Debug.LogWarning("[Ho-ObjectBuffer] 平台不支持 StructuredBuffer（shader level < 4.5），palette 无法上传，" +
                                     "ID 解析会全部落到 unknown 行。");
                }

                return;
            }

            partBuffer = EnsureBuffer(partBuffer, partRows.Length, HoObjectPartData.Stride, partRows);
            groupBuffer = EnsureBuffer(groupBuffer, groupRows.Length, HoObjectGroupData.Stride, groupRows);
            selectionBuffer = EnsureBuffer(selectionBuffer, selectionRows.Length, HoObjectSelectionData.Stride, selectionRows);

            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.PartBufferId, partBuffer);
            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.GroupBufferId, groupBuffer);
            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.SelectionBufferId, selectionBuffer);
            Shader.SetGlobalFloat(HoObjectBufferShaderConstants.PartCountId, partRows.Length);
            Shader.SetGlobalFloat(HoObjectBufferShaderConstants.SelectionCountId, SelectionCount);
            UploadSelectionMembership();

            WarnAboutConflicts();
        }

        private static int lastWarnedConflictCount = -1;

        /// <summary>
        /// 重复指定（一个 Renderer 被多个条目命中）**必须吵一次**：裁决本身是确定性的，
        /// 但静默裁决会让人以为"我明明拖进去了却没生效"。只在数量变化时打印，避免每次重建刷屏。
        /// </summary>
        private static void WarnAboutConflicts()
        {
            IReadOnlyList<HoObjectBufferConflict> conflicts = HoObjectBufferGroup.GetConflicts();
            if (conflicts.Count == lastWarnedConflictCount)
            {
                return;
            }

            lastWarnedConflictCount = conflicts.Count;
            if (conflicts.Count == 0)
            {
                return;
            }

            Debug.LogWarning($"[Ho Region Mask] {conflicts.Count} 个表面被多个区域遮罩登记。表面归属按层级距离和遮罩 ID 确定，可在 Inspector 查看明细。");
        }

        private static GraphicsBuffer EnsureBuffer<T>(GraphicsBuffer buffer, int count, int stride, T[] source)        {
            // 容量按 2 的幂增长，避免每加一个部件就重建缓冲。
            int capacity = Mathf.NextPowerOfTwo(Mathf.Max(1, count));
            if (buffer == null || buffer.count < capacity)
            {
                buffer?.Dispose();
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
            }

            if (count > 0)
            {
                buffer.SetData(source, 0, 0, count);
            }

            return buffer;
        }

        /// <summary>
        /// 释放 GPU 缓冲，但**立刻改绑占位缓冲**：lilToon 的 OB / SB pass 无条件需要
        /// `_HoObjectBufferEntries` 这个 SRV，D3D12 上"要 SRV 却没提供"会直接跳过 draw
        /// （日志：requires a buffer (SRV) "_HoObjectBufferEntries" ... Skipping draw calls），
        /// 编辑器刚启动、进播放模式、或表还没建好的那一帧都踩得到；D3D11 只是静默读到 0。
        /// 占位符只有一行且计数为 0，语义与"没建表"一致（所有查询落回 unknown 行）。
        /// </summary>
        public static void Release()
        {
            partBuffer?.Dispose();
            groupBuffer?.Dispose();
            selectionBuffer?.Dispose();
            partBuffer = null;
            groupBuffer = null;
            selectionBuffer = null;
            ReleaseSelectionMembership();
            BindPlaceholderBuffers();
        }

        private static GraphicsBuffer placeholderPart, placeholderGroup, placeholderSelection;

        /// <summary>任何时刻都必须有一个合法的 SRV 绑在三个全局名上（见 <see cref="Release"/>）。</summary>
        private static void BindPlaceholderBuffers()
        {
            if (!SupportsStructuredBuffer)
            {
                return;
            }

            if (placeholderPart == null)
            {
                placeholderPart = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, HoObjectPartData.Stride);
                placeholderGroup = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, HoObjectGroupData.Stride);
                placeholderSelection = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, HoObjectSelectionData.Stride);
            }

            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.PartBufferId, placeholderPart);
            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.GroupBufferId, placeholderGroup);
            Shader.SetGlobalBuffer(HoObjectBufferShaderConstants.SelectionBufferId, placeholderSelection);
            Shader.SetGlobalFloat(HoObjectBufferShaderConstants.PartCountId, 0.0f);
            Shader.SetGlobalFloat(HoObjectBufferShaderConstants.SelectionCountId, 0.0f);
            BindSelectionMembershipPlaceholder();
        }

#if UNITY_EDITOR
        /// <summary>
        /// 编辑器刚启动时（场景还没加载、OB feature 还没跑）先把 SRV 绑上，否则第一帧的
        /// lilToon pass 会被 D3D12 跳过。此时表是空的，等场景里的组注册后会重建。
        /// </summary>
        [UnityEditor.InitializeOnLoadMethod]
        private static void BindOnEditorLoad()
        {
            BindPlaceholderBuffers();
        }
#endif

        /// <summary>
        /// 进入播放模式时丢掉旧的 GPU 缓冲并标脏（关闭 Domain Reload 时静态字段会跨播放存活，
        /// 缓冲区可能已经被释放）。**不清 Groups**：无 Domain Reload 时 OnEnable 不会重跑，
        /// 清了就再也注册不回来了；保留列表可以靠 EnsureBuilt 重新上传并重写 RSUV。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeState()
        {
            Release();
            warnedMissingGraphicsBufferSupport = false;
            lastWarnedConflictCount = -1;
            dirty = true;
        }

        /// <summary>播放模式里第一帧之前也要有绑定（SubsystemRegistration 与首次渲染之间的窗口）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BindBeforeSceneLoad()
        {
            BindPlaceholderBuffers();
        }

        public static uint MakePartId(int groupId, int slot)
        {
            return ((uint)(groupId & 0xFF) << 8) | (uint)(slot & 0xFF);
        }

        public static uint GetGroupId(uint partId)
        {
            return partId >> 8;
        }

        public static uint GetSlotId(uint partId)
        {
            return partId & 0xFF;
        }


        /// <summary>
        /// 把分配结果写回组件。编辑器期（非播放）才落盘：运行期只改内存，免得播放时把场景标脏；
        /// 打出来的包用的是编辑器期已经落盘的号。
        /// <para>
        /// 标脏推迟到 <c>delayCall</c>：分配可能发生在渲染回调里（pass 每帧 <c>EnsureBuilt</c>），
        /// 在渲染过程中标脏不是个好时机。
        /// </para>
        /// </summary>
        private static void AssignGroupId(HoObjectBufferGroup group, int groupId)
        {
            if (group == null || group.groupId == groupId)
            {
                return;
            }

            group.groupId = groupId;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (group != null)
                    {
                        UnityEditor.EditorUtility.SetDirty(group);
                    }
                };
            }
#endif
        }

        private static string DescribeGroups(List<HoObjectBufferGroup> groups)
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < groups.Count; i++)
            {
                if (i > 0)
                {
                    text.Append('、');
                }

                text.Append(groups[i] != null ? groups[i].name : "(已销毁)");
            }

            return text.ToString();
        }

        private static int CompareGroups(HoObjectBufferGroup a, HoObjectBufferGroup b)
        {
            // 场景层级路径优先：同一个场景、同一份层级结构，分配的号就一致；
            // 实例 ID 只是兜底（同名同路径的极端情况）。
            int pathCompare = string.CompareOrdinal(GetHierarchyPath(a), GetHierarchyPath(b));
            if (pathCompare != 0)
            {
                return pathCompare;
            }

            return a.GetInstanceID().CompareTo(b.GetInstanceID());
        }

        private static string GetHierarchyPath(HoObjectBufferGroup group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            Transform transform = group.transform;
            var path = new System.Text.StringBuilder(transform.name);
            Transform parent = transform.parent;
            while (parent != null)
            {
                path.Insert(0, '/').Insert(0, parent.name);
                parent = parent.parent;
            }

            return path.ToString();
        }
    }
}
