# 实现阶段

## P0：可行性与基线（in-progress）

- 固定 Windows x64 版本，分析实际插件闭包、宿主初始化与打包资源报告；验证媒体探测方案。
- 用现有样例量化完整载荷，实验精简组合和真实播放，记录支持格式、失败情况及体积。
- 退出条件：有可信探测方案和可复现的插件/真实播放证据；未达成则不引入不可靠的生产精简。
- 初步证据：既有 Windows 完整 LibVLC 通过原生媒体解析识别 GameTestCase 两个 MP4 的视频轨为 h264、音轨为 mp4a；这只证明轨道探测可用，不证明容器识别、资源包访问、裁剪后播放或覆盖其他格式。当前环境 PATH 未发现 ffprobe。
- 历史样例 Windows ZIP 的展开总量约 253 MiB，其中 LibVLC 约 100.9 MiB；codec/libavcodec_plugin.dll 单文件约 16.53 MiB，包含多种能力，无法假定按单个编码独立删除。
- 2026-12-01 编码插件试验：从现有 win-x64 LibVLC 副本排除 `codec/libx26410b_plugin.dll` 与 `codec/libtwolame_plugin.dll`，其余插件保留。两文件合计 2,124,080 字节（2.03 MiB），原 ZIP 条目压缩后合计 949,706 字节（0.91 MiB），不是重新打包后的实际整包测量。独立 LibVLC 回调探针分别对 `niko.mp4` 与 `niko-preview.mp4` 取得至少 5 帧非零图像与非零 PCM；完整插件版本也出现相同转换器/解码停止日志，不能证明精简导致。探针没有验收完整游戏宿主、播放至结束、暂停/seek 或其他格式；没有改变正式发布流程。P0 仍未完成。
- 用户要求仅实验自编译 Windows LibVLC，目标 MP4/H.264/AAC，不接入项目。现有 Windows PATH 未发现所需构建工具；现有 Ubuntu 26.04.1 有 gcc/g++/make，但未发现 MinGW、autoconf、automake、pkg-config 等构建工具。需要补充工具链；尚未构建或验证，等待确定环境处理方式。
- 后续按用户同意复用 Ubuntu，安装 MinGW 和 autotools 等工具，额外系统占用 apt 预估约 840 MB。官方 VLC 3.0.23 源码下载后通过官方 SHA-256 校验；contrib 的 FFmpeg 4.4.5 临时修改为 disable-everything，仅启用 H.264/AAC 解码器及相应 parser、MOV demuxer、file protocol，关闭网络、编码、GPL 和 GN​​Uv3 选项。FFmpeg 配置输出确认两个解码器及无编码器，但不代表整个最终闭包完成许可证审计。VLC 默认构建选项中其他模块仍被编译，实验闭包通过实际加载日志挑选。
- Windows x64 测试闭包：20 个 DLL 合计 4,110,516 字节（3.92 MiB），ZIP 1,764,235 字节（1.68 MiB）；含可替换的 LibVLC/libvlccore 及 18 个插件，已 strip，未包含许可证、游戏、.NET 和其他可能需要的依赖。现有完整 VLC 目录约 100.9 MiB；不能将差额当成已实现的发行节省。
- 独立 LibVLC 回调探针在 `niko.mp4`、`niko-preview.mp4` 均取得至少 5 帧非零图像及非零 PCM，并检测暂停状态、跳至中间位置和恢复播放。最小集合输出缺失配置选项错误（marquee、logo、均衡器、字幕、deinterlace 等），停止时有与完整对照相似的解码器日志；未验真实音频设备、真实玩家/Gallery、缩略图、播放到结束、其他码流、许可证、系统兼容及全部依赖。不得作为可发布包或宣称全功能可用。源码、构建日志和探针位于 output/vlc-custom-build/，未接入项目。P0 保持进行中。

## P1：需求配置与检测（planned）

- 确定发布入口，建立无视频、基础、扩展、完整四档；覆盖最终资源和未知情况。
- 测试旧调用兼容、检测错误、档位约束和安全处理；明确数据契约。
- 退出条件：不依赖实际删插件即可验证全部配置和决策行为。

## P2：发行组合与宿主（planned）

- 将已验证的 Windows 插件闭包接入 compose；无视频模式处理宿主生命周期，重新生成并验证发行清单。
- 测试完整/无视频/基础/扩展、文件一致性和不支持的 RID；实际启动、视频解码和体积对比。
- 退出条件：每个实际支持的组合都有端到端证据，未知情况不会静默破坏功能。

## P3：审查与收尾（planned）

- 审查范围和回归；同步已验证的发布文档，记录限制、实测数据和后续平台。
- 退出条件：已知阻塞项明确，不将未经验证的能力标记为完成。

## 2026-12-01 基础格式实际应用验证

- 用户明确只测试实验版，不接入；扩展档目标组合见 feature.md。本轮复制测试二进制及开发者发行物到 output，替换副本的 LibVLC；此操作使发行清单与副本不匹配，副本只供测试。
- `VideoGalleryCanPauseSeekResumeAndReleaseBothSampleVideos` 显式集成测试使用实验库，两项通过：两条视频的播放状态、暂停、seek、恢复和释放；这是 Avalonia Headless 集成测试，不代表真机音画主观验收。
- 开发者发行样例使用独立 profile 启动，观察到初始化日志和窗口，并正常退出，退出码 0；先前正式 Player 用例因为不接受 `--profile` 失败，开发者包上的既有测试因窗口标题 `App.Title` 与旧硬编码标题不一致而失败。后者在失败前已通过初始化和私有 LibVLC 加载检查；独立 smoke 按进程窗口完成退出。
- 独立剧情 presenter 探针从打包内容读取视频，使用项目实际 AvaloniaVideoPresenter，收到 1280×738 帧，执行跳过并检查场景图层清理；使用即时测试调度器，不等同于完整剧情界面的图形验收。首次独立探针因临时程序未查找到 Skia DLL 失败，仅为探针进程补充原生搜索路径后通过。
- 不承诺实际扬声器声音、自然播完、真实 GPU 合成、缩略图、异常路径和其他设备；缺失插件选项诊断仍存在。完整发布、跨平台和许可证仍未验收。测试产物和 trx 位于 output/vlc-custom-build/。

## 2026-12-01 补充实际功能检查

- 用项目 `GalleryThumbnailService` 从打包视频生成 PNG，获得 659,824 字节的缩略图；剧情帧/跳过/清理探针再次通过。该检查没有验证 GPU 展示。
- `MusicGalleryRetainsEachTrackPositionAndCanStartBySeeking` 两项在精简版失败：MP3 音乐时长为 0；同一测试复制环境切换回完整 LibVLC 后两项通过。`GalleryMediaService` 的音乐鉴赏播放及时长探测使用 LibVLC，而不是剧情音频使用的 miniaudio；最小版目前破坏已有功能，不能用于正式发布。见 [lesson](../../.agents/lessons/L-20261201-02-gallery-audio-uses-libvlc.md)。
- 原先将独立音频与 LibVLC 完全分开是错误判断；后续必须考虑已有音频鉴赏支持的 WAV/MP3/Ogg Vorbis/FLAC，具体依实际素材、后端和测试确定，不能把未经验证的补充方案写作已支持。
