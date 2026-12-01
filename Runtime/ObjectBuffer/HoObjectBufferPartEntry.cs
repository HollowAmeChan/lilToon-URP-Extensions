using System;
using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    /// <summary>
    /// 部件条目：<b>只回答身份问题</b>——"这是谁、属于哪个角色、带哪些角色标签、能不能被单独选中、debug 长什么样"。
    /// 名字必须**在所属角色内唯一**（它决定 palette 的槽位号，也就是像素里的 ID）。
    /// <para>
    /// **这里刻意不放材质数值**（thickness / curvature / roughness / metallic / reflectance /
    /// PLR strength / materialClass / transmittance）：这些是**材质自己填过一遍**的东西，
    /// 组件再存一份就会出现两个来源。它们的权威归属与写入路径见OB 架构 §5.3 的"材质数值从哪里来"，
    /// 在定下来之前 palette 里那几栏恒为 0，消费端不得依赖。
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class HoObjectBufferPartEntry
    {
        [InspectorName("名字")]
        [Tooltip("角色内唯一。它决定槽位号 = 像素里 ID 的低字节；改名会改变 ID（跨帧稳定性由组件保证）。")]
        public string name = "Part";

        [InspectorName("标签")]
        [Tooltip("这个部件在角色语义上属于哪几类（**位掩码，可多选**）：可以同时是「全角色」和「脸」。\n" +
                 "只有角色特化读它，按「组 + 标签 + 覆盖率」取遮罩。\n" +
                 "这里只放**角色语义**——材质类的语义（皮肤、不透明测试、半透明…）是表面语义，归 SB。\n" +
                 "新的角色级开关都往这张表里加一位，不要再新开字段。")]
        public HoObjectBufferPartTags tags = HoObjectBufferPartTags.None;

        [InspectorName("显示色")]
        [Tooltip("debug 与 Nuke color picker 用的颜色；像素里不存颜色，只存 ID。")]
        public Color displayColor = new Color(0.75f, 0.75f, 0.75f, 1f);

        [InspectorName("展开子级")]
        [Tooltip("拖入 GameObject 或预制件实例时，包含它下面的子级 Renderer；关闭时只使用物体自身的 Renderer。")]
        public bool includeChildren = true;

        [InspectorName("渲染器")]
        [Tooltip("这个部件包含哪些 Renderer（拖 GameObject 或 Renderer 进来）。")]
        public UnityEngine.Object[] renderers;
    }

    /// <summary>
    /// 选择条目（OB 架构 §5.11）：一个**具名的选区**，用来取代 `custom0~3` 这类匿名通道。
    /// <list type="bullet">
    /// <item>部件回答"这是谁"；选择回答"我想把哪些对象单独拿出来调"，可横跨多个部件、身份组并重叠；</item>
    /// <item>名字属于全局空间，同名声明合并成员。ID 由注册表分配；消费者按名字解析，不持久化数字 ID。</item>
    /// </list>
    /// </summary>
    [Serializable]
    public sealed class HoObjectBufferSelectionEntry
    {
        [InspectorName("名字")]
        [Tooltip("选区显示名称。所属区域遮罩内的效果通过稳定引用选择该项。")]
        public string name = "Selection";

        [HideInInspector]
        public string localId;
        [Tooltip("供场景级后处理查询的名称。留空仅在当前区域遮罩内使用。")]
        public string sharedName;

        /// <summary>
        /// **保留位掩码，面板上没有输入**：选区的语义由它的**名字**承担（名字还能横跨部件），
        /// 位掩码只适合角色那种固定词表。字段留着只为不动 palette 结构体与跨仓契约。
        /// </summary>
        [HideInInspector]
        [InspectorName("标签（保留）")]
        public HoObjectBufferPartTags tags = HoObjectBufferPartTags.None;

        [InspectorName("显示色")]
        [Tooltip("debug 与 AOV manifest 用的颜色。")]
        public Color displayColor = new Color(0.2f, 0.6f, 1f, 1f);

        [InspectorName("展开子级")]
        [Tooltip("包含所添加物体下的子级 Renderer。")]
        public bool includeChildren = true;

        [InspectorName("选择组成员")]
        [Tooltip("拖入 GameObject 或 Renderer；允许跨部件、跨身份组，同一对象可加入多个选择组。当前以整个 Renderer 为单位。")]
        public UnityEngine.Object[] renderers;
    }
}
