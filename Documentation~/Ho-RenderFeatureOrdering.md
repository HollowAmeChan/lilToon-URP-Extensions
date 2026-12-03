# RendererFeature 顺序契约

状态：HoUrp17.3.0 fork 已实现，待 Unity 实机回归。

## 结论

RendererFeature 的顺序由两级键决定：

1. `RenderPassEvent` 决定管线大阶段；
2. 同一事件内，`ScriptableRenderer.EnqueuePass` 的调用序号决定先后。

Renderer Feature 列表顺序会决定 `AddRenderPasses` 的调用顺序，因此会直接决定同事件 pass 的入队序号。同阶段的常规输入依赖由 Renderer Data 列表表达。Ho Shadows 对可替换 RT 来源的解析和绑定采用下文规定的不透明绘制前子阶段。

## HoUrp 实现

HoUrp 的 `ScriptableRenderer` 在每帧开始清空 active pass queue，并给每次 `EnqueuePass` 分配 `renderPassEnqueueOrder`。排序键为：

```text
(pass.renderPassEvent, pass.renderPassEnqueueOrder)
```

这保留了 URP 原有的大阶段排序，同时把同事件的列表顺序变成显式代码契约。该序号是每帧重新分配的，不跨帧保存，也不影响 NativeRenderPass 的 `renderPassQueueIndex`。

## 资源依赖规则

`Ho-Shadows` 依赖原生主光与逐灯图集、相机深度，以及需要的几何、身份和材质表面。把 `Ho-Shadows` 排在这些输入 Feature 后，把 Weighted OIT 与角色 Capture 放在其对应输入生产之后。启用 RT 时，把 `Ho-RT` 和提供材质表面的 Ho Geometry Buffer 排在对应的 RT 生产 Feature 前。

默认输入顺序为 **Ho Region Mask → Ho Geometry Buffer**。Region Mask 在 `BeforeRendering` 发布表面查询，在 `BeforeRenderingOpaques` 写入身份与覆盖率。同事件下，Geometry Buffer 随后写几何，有数值需求时使用合并绘制。Region Mask 独立调度材质限定和逐样本关联。屏幕查询默认在 `BeforeRenderingOpaques + 1` 发布，供角色特化、SSS 和 ScreenProcess 使用。

同事件顺序只保证 RenderGraph 的记录顺序。真正的 GPU 依赖仍必须声明：

- 生产者：`SetRenderAttachment` / `SetGlobalTextureAfterPass`；
- 消费者：`UseTexture` 或明确的全局纹理声明；
- 跨 Feature 的资源不得依赖未声明的全局状态。

同一事件内，先入队的消费者可能在 `RecordRenderGraph` 时读不到资源句柄。应检查 Renderer Feature 的列表顺序与生产依赖。

### Ho Shadows RT 解析

独立与托管 RT 在 `BeforeRenderingOpaques` 发布当前相机的逐灯产品。Ho Shadows 在该事件加 `1` 解析 RT 候选，加 `2` 绑定不透明接收纹理，随后 URP 绘制不透明表面。独立 `Ho-RTShadow` 与 `Ho-Shadows` 的相对顺序可互换。RT 生产端仍须遵守上游输入顺序。

### RT producer / ScreenProcess consumer

RTDI 与 RTGI 的 producer 固定在 `BeforeRenderingOpaques`，要求 Geometry Buffer 和 Ho-RT 的输入在同一帧先发布；它们不再 enqueue 自己的 camera-color CompositePass。ScreenProcess 的 RT-light consumer 固定在 `BeforeRenderingTransparents`，读取 producer 发布的 typed RenderGraph handles，或在 compatibility 路径读取同相机的 borrowed RTHandles。普通 ScreenProcess layer stack 仍在 `AfterRenderingPostProcessing`。

这个边界不要求 ScreenProcess Feature 在 RTDI/RTGI Feature 列表中排在后面：不同 `RenderPassEvent` 会先按事件排序；RenderGraph consumer 只会在 producer 事件之后记录。若未来把二者改到同一事件，必须恢复显式列表顺序并检查 ContextItem 是否已创建。

### Feature-local Debug

模块的调试显示不应和生产 pass 共用同一个注入事件。生产 pass 可以在 opaque 前生成语义资源；调试显示 pass 应放到 `AfterRenderingPostProcessing`，读取该资源并替换 `cameraColor`。否则 opaque 或后处理会覆盖调试结果，表现为“Frame Debugger 中 pass 有输出、画面却看不到”。

## 已核对的事实

- HoUrp `SortStable` 使用插入排序，原本已经具有稳定性，但原实现仅比较 `RenderPassEvent`，同事件顺序依赖隐式稳定性。
- HoUrp RenderGraph 按事件区间调用 `RecordRenderGraph`，并不会为跨 Feature 的资源自动推断“谁先创建 ContextItem”。
- Unity 官方 RenderGraph 示例要求每个 pass 显式声明读取/写入的资源，RenderGraph 据此建立依赖和优化；Renderer Feature 的 `EnqueuePass` 只是把 pass 放入队列。

## 验收

1. Renderer Data 中 GeometryBuffer 在 Ho-GTAO 上方，二者使用同一命名事件；Frame Debugger/Render Graph Viewer 中 GeometryBuffer 必须先出现。
2. 在两者中间插入一个同事件 Feature，该 Feature 必须出现在二者之间，不需要修改任何数值事件。
3. 移动列表顺序后，执行顺序随之改变；不同事件仍按事件值优先。
4. GeometryBuffer 未执行时，Ho-GTAO 应明确报告缺少输入并降级白色 AO，不得读取上一帧全局纹理。
