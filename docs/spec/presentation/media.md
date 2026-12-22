# 媒体后端契约

## Live2D 后端

`ILive2DBackend` 和 `ILive2DModel` 位于 Presentation.Abstractions。宿主自行选择实现并管理其生命周期，`LoadAsync` 接收本地 model3.json 路径，模型支持表情与动作控制。帧回调由后端线程调用，像素为从上到下的预乘 RGBA；接收方可以保留帧数组。后端用 `Failed` 报告不可恢复的渲染失败，宿主负责线程切换。完成模型释放后不再回调该模型；后端释放等待所有模型与渲染线程结束。

Avalonia 的 `Live2DFrameSource` 将这些帧复制到 `SceneFrameSource`，宿主按现有动态帧方式通知 `SceneLayerItem`。`GalNet.Live2D.CSharp` 是单独引用的 Windows 后端，使用社区 C# Cubism 渲染器和外部提供的 Cubism 5 R1 兼容 Core。该实现要求在 Avalonia UI 线程创建，一个进程同时使用一个实例，模型和 OpenGL 资源由其渲染线程串行持有。Core 动态库在进程内保持加载，后续实例使用同一个库路径。

`AvaloniaLive2DPresenter` 将模型和文件集合租约绑定到场景帧源：隐藏、替换和重置会触发清理，异步加载结束后仅能移除自己的图层。Live2D 状态作为可选字段保存在普通 Layer 中，恢复时先建立模型和表情，再恢复图层动画；动作进度不持久化。首版不提供 Live2D effect。

当前契约面向宿主显式组合与本地模型文件。剧情指令、存档恢复、模型资源导入及 PAK 内模型依赖的加载尚未接入。

## 对象职责

- 播放实例：资源、内容 gain、`fadeIn` / `fadeOut`、`loopCount`（0 为持续重复）和 `completion`（丢弃或重新入队）。替换时默认采用旧实例自己的淡出；显式 `audio.stop.fadeOut` 可覆盖。自然结尾淡出需要解码器提供时长。
- Track：`maxVoices`、有界队列/溢出规则、`playbackOrder`（Sequential/Random）、`repeat`（None/One/All）、轨道音量和效果、`busId`。随机选择状态随存档恢复。失败、显式停止不会按自然结束重新入队。
- Bus：真实汇总所属 Track，再执行一次共享效果链和整组音量。轨道不指定 Bus 时直接进入 Master。

顺序为实例包络/gain → Track 汇总/有序 SEffect/音量 → Bus 汇总/有序 SEffect/音量 → Master 音量和限幅。Bus 效果不会复制到每个 Track 或实例。空输入仍处理效果尾音；停止音源不会清空房间混响。读档/reset 会清空旧 DSP 缓冲，不保存精确播放游标、包络时钟或尾音。

## 音频显示名称

`AudioPlayOptions.announceName` 为默认关闭的播放提示开关，传入 `AudioPlayRequest.AnnounceName`；资源名称来自 `AssetMeta.DisplayNameKey`。运行时只为新执行且显式启用提示的逻辑播放保留瞬时提示资格。排队不会提前触发，只有匹配当前 voice/generation 的后端 Started 才产生 `BuiltinAudioModule.PlaybackStarted`，每个逻辑播放最多一次。失败、过期回调、循环、恢复和追赶不重新授予资格；该资格不进入存档。

事件在音频/状态锁外串行派发，隔离观察者异常；观察者负责切换 UI 线程。Started 事件携带资源身份，宿主在 UI 线程按当前语言解析资源名称；未命名资源不显示。默认 Avalonia 宿主将曲名交给通用 TextCardHost，默认位置 BottomLeft、样式 music；应用在 PlayerView 定义 TextCardTheme.music，左右位置决定默认滑动方向，同位置替换。入场/退场默认各 0.8 秒，AudioAnnouncementDuration（默认 3 秒）包含入场与停留，不包含退场。提示开关不改变读档、循环或追赶的抑制规则；鉴赏试听和场景回放不弹曲名提示。


默认 PCM 效果库还包括 Delay、立体声平衡、峰值 EQ、软失真、位深/降采样与左右联动 Compressor。AudioDuckingState 保存路由规则，瞬时压低包络由 PCM 混音器根据实际开始且未暂停/结束的源声部计算，叠加在剧情/玩家音量上；重置清空。Timeline 音频参数与控制事件由 BuiltinAudioModule 复用 AudioRuntime 执行，设备回调不处理剧情 Entry。
