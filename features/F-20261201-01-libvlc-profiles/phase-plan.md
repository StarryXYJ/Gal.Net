# 实现阶段

## Linux 与 Android（in-progress）

- 沿用现有四档和所选档位校验，分析 Linux 私有 native 闭包与 Android APK/ABI 载荷，分别建立可重建构建与来源校验；不静默回退。
- 用户指定复用现有环境：Ubuntu 26.04、Windows Android NDK r30，Android 16 arm64 真机已连接。Linux 24.04 二进制兼容、Android 目标 ABI、APK 16 KB 页对齐与实际播放需各自证据；不得把当前环境外的支持写成已验证。 后续用户授权准备 Ubuntu 24.04 和 Linux 版 NDK，当前设备暂交还用户，继续不依赖设备的工作。
- Linux none 合包初步移除 VLC 核心与插件并保留其他 native，3 项针对性测试通过；尚未确认无视频宿主及其他媒体依赖闭包。Ubuntu 26.04 上源码编译基础实验闭包 27 个文件共 4,102,576 字节，合成 MP4/H.264/AAC 经内存回调播放到结束（44 帧、144,384 个音频样本），存在缺少 sout-deinterlace-mode 选项的诊断；未验证真实声卡。该构建的 avcodec 插件引用 GLIBC_2.43，不能用于 Ubuntu 24.04；依赖、许可证、正式载荷和完整游戏路径仍未验收。Android 基线首次用 Windows PowerShell 5 调用发布脚本，因缺少 Path.GetRelativePath 在导出后失败；改用 PowerShell 7 重跑。
- 用户授权后安装 Ubuntu 24.04.5 和 Linux NDK；Android 官方脚本要求 NDK 27/28，改用经 Google 校验的 r28c。Linux 24.04 基础版源码编译成功，安装后提取闭包在同一系统播放合成 MP4/H.264/AAC 到结束（44 帧、144,384 音频样本）；构建目录闭包 4,102,400 字节，最高 GLIBC_2.38，依赖宿主 ALSA，产生缺少 sout-deinterlace-mode 诊断。尚未完成实际游戏和 24.04 最小运行环境测试，扩展版及 Android 源码构建进行中。
- Linux 两套候选载荷现接入所选档位、固定 SHA-256 及资源检查，未自动切换；Windows 主机 64 项发行回归通过，Ubuntu 24.04 主机 17 项真实格式检查通过。安装后扩展闭包 12 个合成素材取得非零帧及 PCM 并到结束（约 12.80 MiB），基础重建脚本独立重建并播放通过。Linux 工具的轨道探测与 Windows 对 12 个素材一致；扩展版重建脚本及重建 FFprobe 已对 12 份素材复验通过；最终许可义务仍待核对。因 APT 工作目录在 Windows 挂载上 fchmod 失败，经用户允许改用 Ubuntu 文件系统临时工作目录，完整发行验证进行中。
- Linux 四档自包含 Sample 发行在 Ubuntu 24.04/WSLg 启动并正常退出，均未依赖外置 .NET；基础/扩展闭包各通过两项真实鉴赏测试（暂停、跳转、恢复和释放）。测试内容为简化样例，未验证真实声卡听感或原生桌面。四档 tar.gz 分别 207,207,536、208,974,585、212,473,096、212,948,907 字节，展开分别 497,511,583、501,793,846、511,060,387、512,893,915 字节；保留其他媒体闭包导致节省有限。系统加载模式曾清除启动脚本的插件路径，现已修复并实测；Linux 基础和扩展版还分别通过三项真实 AvaloniaVideoPresenter 红、绿、蓝合成 MP4 像素回归，均在容差内；独立原生探针也验证 BGRA 中心像素。见相关 lesson。
- Android arm64 基础实验由官方 libvlcjni 固定提交、NDK r28c、精简 FFmpeg 及模块白名单构建，libvlc.so 为 2,797,520 字节，ELF LOAD 段 16 KB，对比官方 full 包的 338 个 libvlc_ 导出均存在；未验证设备播放、完整许可证及发行集成。扩展实验 libvlc.so 为 5,702,768 字节，LOAD 段 16 KB，同样具有完整包的 338 个 libvlc_ 导出；基础和扩展离线 APK 分别 73,006,027 和 74,131,582 字节，均核对载荷与所有 ELF/ZIP 16 KB 对齐。APK 使用实验 MSBuild target 替换原库，不代表正式选档接入，也未进行设备播放。另用实验 target 排除 libvlc 构建 APK，确认 130 个剩余 arm64 ELF 和 ZIP 对齐；该包仍含视频素材，仅验证打包机制，不是无视频档功能验收。
- 已将桌面合包的档位读取和资源检查复用于 `video-check`，可验证实际 galpak 或内容目录，检查后清理临时工作目录；Windows 发行组合回归 70 项通过、Linux 内容与格式检查 23 项通过；CLI 实测 none/basic 目录与 full galpak、结果文件创建，以及拒绝覆盖和写入内容目录。此命令尚未接入 Android 普通发布入口，也不等于 Android 选档已完成。
- Android arm64 基础实验在真实剧情和鉴赏播放有动态画面及非零音频，但用户指出紫红色偏色；同一设备同一鉴赏视频的官方完整库画面颜色正常，已复现精简库偏蓝，故不能视为通过。更换视频颜色转换模块的候选已构建，设备断开，待重连对照验证；已构建独立 FFmpeg swscale 颜色探针以进一步区分转换与呈现。真实输出链和完整 LGPL 静态链接义务仍未验收。Android x86_64 基础/扩展实验库已链接、338 个 libvlc_ 导出与官方包一致，对应 APK 均通过 ELF 与 ZIP 的 16 KB 对齐和载荷身份检查，未验证播放。
- Android arm64 完整档基线使用 Windows NDK r30 与 PowerShell 7 发布；独立 ID APK 的所有 ELF LOAD 段和 zipalign 16 KB 检查通过，设备 Android 16 安装并启动，进入样例剧情，日志显示加载 libvlc.so。剧情已推进经过视频段，但没有采集到足够证明帧和声音的证据，不能记为播放验收。APK 92,036,043 字节；未覆盖 16 KB 页设备、精简档或其他 ABI。首次尝试独立 ID 发布因增量复用旧 manifest 导致安装拒绝，获用户同意清理构建输出后重建，aapt 核对真实 ID 并安装成功。

## 扩展版与选择（in-progress）

- 后续审查发现 VLC 去隔行插件包含 GPL 的 YADIF 代码，现从基础与扩展载荷中移除并更新固定 hash；检查拒绝已识别的隔行画面，扫描方式未知时抽查开头帧，不能保证后续画面。移除后原生回调 12 个素材及实际剧情播放器 6 个素材仍通过；鉴赏音频/视频 4 个集成用例通过，但产生缺失 `sout-deinterlace-mode` 选项的诊断。许可已整理基础文本和源码来源，完整再链接义务仍待核对。
- 实现进展：Windows 模板携带按 SHA-256 固定的基础和扩展载荷，合包工具携带独立探测器；合包检查选定档位后只安装所选载荷，完整/无视频移除备用包。已检测容器、轨道、编码配置、像素格式和声道，拒绝未知格式、字幕、附加轨及未检查资源补丁；不自动切档。资源目录和最终发行清单均经既有校验，输入不被修改。非 Windows x64 目标保持明确拒绝，基础/扩展的探测需 Windows x64 主机。
- Windows 自包含 Sample 真正执行四档内容导出和合包均成功，移除 GPL 去隔行模块后 ZIP 分别为 56,600,684、58,766,098、62,233,983、193,767,448 字节；展开分别为 126,029,157、130,743,781、140,030,058、419,190,701 字节。完整样例运行包携带 x64/x86/ARM64 三套 LibVLC，不能把此差值作为只含 x64 的标准对照；精简包原生 VLC 分别为 0、4,540,563、13,870,439 字节。四个发行物启动并出现窗口，关闭请求后均正常退出，退出码 0。产物位于 output/vlc-expanded/e2e/run4/；游戏内新增格式及真实音频设备的更广泛验收未完成。
- 发行组合回归 59 项通过，含真实 MP4、HEVC、VP9、AV1、AVI、静音 MP4、10 位 H.264/AV1、隔行 H.264 和 5.1 AAC 用例，验证选档、拒绝、载荷篡改、输入保留与清单；Editor 选择测试 1 项、Core 旧项目默认测试 1 项通过。基础版和扩展版源码重建后均实际播放通过；扩展版重建闭包与分发版插件集合一致，12 份素材完成音画回调及播放到结束。探测器也从源码重建，对 15 份素材的轨道信息与分发版一致。基础版运行中的旧版重建脚本仍复制了去隔行模块，测试前将其移出；当前脚本已移除。最终分发的完整许可及源码再链接义务尚需复核。
- 使用两套当前精简 VLC，真实 `GalleryMediaService` 的缩略图、播放画面和释放检查：扩展版 10 种代表组合及基础版 MP4/H.264/AAC 共 11 项通过。首次运行因共享项目还原图不一致导致依赖缺失，经用户授权执行 locked restore 后串行重跑通过；与内容 PAK 的合包检查分别验证，没有宣称这些 Gallery 用例从最终游戏包加载素材。
- 用户确认：模板附基础和扩展两套载荷，完整档沿用原有载荷；仅检查手动选择的档位，不自动选择或切换。Windows x64 扩展档以原生库和插件展开不超过 20 MiB 为预算，增加常见格式的范围必须以实测和许可核对确定。
- 首轮扩容实验启用 HEVC、AV1、MPEG-4 Part 2、MP3、PCM 及 AVI/MPEG-TS/Ogg 解析，实验闭包 32 个 DLL 合计 12,208,159 字节（约 11.64 MiB）。3 秒合成 MP4/HEVC/AAC、AVI/MPEG-4/MP3、AVI/MPEG-4/PCM 取得非零画面和音频并播放至结束。WebM/AV1/Opus 音频有数据但视频零帧，日志提示硬件 AV1 解码不可用；配置列出 av1 不代表软件解码可用，不计为支持，见 [lesson](../../.agents/lessons/L-20261201-03-av1-decoder-config-is-not-playback.md)。MPEG-TS/Ogg 及其他组合未验，不可据配置宣称支持；许可证和实际游戏路径仍待验证。
- 随后用 VLC contrib 构建 dav1d 1.5.1 并链接 VLC 独立插件；同一 WebM/AV1/Opus 探针得到 45 帧及 144,960 个 48 kHz 音频样本并到结束，闭包 33 DLL 合计 14,058,171 字节（13.41 MiB）。FFmpeg AV1 硬解失败日志仍出现，需处理并回归；该实验不代表其他 AV1 参数、性能或正式发行已验收。
- 将 FFmpeg 自带 AV1 解码器从实验闭包移除、保留 dav1d 后，AV1 硬解失败日志不再出现；十份合成素材均取得非零画面和音频并播放至结束。AV1 仍记录 avformat 的 `threads` / `lowres` 未知选项及显示置顶错误；其余素材亦有显示置顶错误。当前 33 DLL 共 14,039,739 字节（13.39 MiB），ZIP 5,610,714 字节；这些仅是测试载荷，不含许可证和其他运行依赖。
- 新增 HEVC/AAC 和 AV1/Opus 的双声道合成素材，均取得非零帧、PCM 并播放到结束；探针没有分别断言左右声道或主观听感。
- 逐项查看部分 VLC 插件源文件时发现 mono 混音插件为 GPL v2 或以后版本，FFmpeg 的禁 GPL 设置不能代表它；将该插件移出实验闭包后，上述 12 个单/双声道素材在回调探针仍取得非零画面和 PCM 并到结束。当前实验为 32 DLL、14,011,811 字节，ZIP 5,597,552 字节；未覆盖实际音频设备/声道混音及完整许可闭包。详见 [lesson](../../.agents/lessons/L-20261201-04-vlc-plugin-license-is-independent.md)。
- 将上述实验闭包放入现有集成测试二进制副本后，`VideoGalleryCanPauseSeekResumeAndReleaseBothSampleVideos` 的两个样例 MP4 用例通过；该 Headless 集成覆盖实际鉴赏播放状态、暂停、跳转、恢复和释放，不涵盖新增格式的游戏内验收。
- 同一实验闭包下，音乐鉴赏 `MusicGalleryRetainsEachTrackPositionAndCanStartBySeeking` 两例通过，覆盖各自进度保留与先跳转后播放。
- 用实际 `AvaloniaVideoPresenter` 和即时测试调度器，为 6 个新增 MPEG-4/MP3、MPEG-4/PCM、HEVC/AAC、AV1/Opus 单/双声道素材分别取得画面、跳过并检查图层清理；素材路径通过测试文件提供器直接注入，没有覆盖完整资源打包、真实 GPU、声音设备或自然播完。日志仍有显示置顶错误，AV1 还有上述两个选项警告。
- 初期试编译的 Windows x64 FFprobe 在十份前述素材上均取得音视频编码和容器族；输出将 Matroska/WebM 和 MOV/MP4 等归为同一 demuxer 名称。现已通过容器标识与轨道检查接入，并固定工具/依赖 hash 和 30 秒超时；格式参数覆盖仍以具体测试和能力声明为限。
- 使用既有 Ubuntu 工具链重新构建 Windows 扩展播放闭包，逐一实际验证 MP4/H.264/AAC、WebM/VP9/Opus 或 Vorbis、WebM/VP8/Vorbis、MKV/H.264/AAC 或 Opus，记录插件、许可证来源及体积。
- 项目设置提供四档，旧项目默认完整；导出与合包有明确验证和可用载荷来源，不把实验目录当成正式依赖。覆盖非 Windows、无视频/未知、旧项目与动态媒体边界。
- 每个阶段以端到端发布、播放器与相关测试为退出条件；缺少可交付载荷或验收时不宣称接入完成。
- Windows x64 实验：FFmpeg 内置 Opus 解码器不能启动，增加使用 libopus 的 VLC 插件后，六个 3 秒合成素材均取得非零视频帧和 PCM 并进入结束状态：MP4/H.264/AAC、WebM/VP9/Opus、WebM/VP9/Vorbis、WebM/VP8/Vorbis、MKV/H.264/AAC、MKV/H.264/Opus。每个产生 39–44 帧和约 14.4 万个 48 kHz 音频样本；探针观察到显示置顶错误，未证明逐帧完整或扬声器听感。32 个实验 DLL 合计 9,723,423 字节，ZIP 4,085,528 字节，不含许可证、游戏和其他运行依赖，不能视为发行尺寸。构建及素材在 output/vlc-expanded/；仍需验暂停/跳转、实际 GalNet 路径、立体声、许可证和可复现交付。
- 独立原生探针对上述六个素材检查暂停状态并跳至中点，位置读数均为中点且随后检测到播放状态；未检查跳转后画面和声音的连续性，也不代替 GalNet 集成验收。
- 项目设置已保存四档，旧项目默认 full。Windows 合包的 none 路径检查已声明本体与剧情 PAK 的实际资源类型；发现视频或无法检查的资源补丁则拒绝，检查通过后只从发行暂存副本移除原生 LibVLC。最初 none 的 5 项针对性测试及 40 项发行回归通过；其后已扩展到上述四档路径和 50 项发行回归。
- 无视频原生启动初探：从现有 Windows 开发者样例副本移除 libvlc 目录后，启动进程并在 10 秒后观察到窗口；尝试正常关闭后 10 秒未退出，结束了本次专用 smoke 进程。此副本不是 none 合包产物，也未验证游戏会话、退出清理或视觉内容，不作为无视频发行验收。

## 音乐鉴赏 miniaudio 迁移（verified）

- 补充原生解码跳转及托管接口；鉴赏音频采用有界流式读取和独立生命周期，保留进度、切歌、暂停及异常/取消清理。
- 验证 WAV、MP3、Ogg Vorbis、FLAC 的时长、跳转和结束；以精简 VLC 运行既有音乐和视频鉴赏测试，记录真实设备限制。
- 独立于四档发布设计，未验证不得标为完成。
- Windows x64：音频测试 50 项通过（含 WAV/MP3/Ogg Vorbis/FLAC 跳转、结束、暂停、停止及失败恢复），另 2 项显式真实设备播放及设备暂停/恢复检查通过；鉴赏集成 5 项通过，精简 LibVLC 下音乐/视频鉴赏 4 项通过，无 LibVLC 下音乐鉴赏 2 项通过；呈现层 273 项、架构检查 56 项通过。没有主观听感验收；移动平台与 Linux 原生设备未验证。
- 解码器 ABI 提升为 3，需要重新构建并部署所有平台的 miniaudio 原生库。原有四档选择、自编译 VLC 正式接入和许可证审计仍未完成；本阶段未声明整个 feature 完成。
- 构建冲突：误并行运行两个共享 obj 的测试，导致 CS2012 文件占用；经用户同意后串行重跑通过，没有创建隔离构建目录。

## P0：可行性与基线（verified）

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

## P1：需求配置与检测（verified）

- 确定发布入口，建立无视频、基础、扩展、完整四档；覆盖最终资源和未知情况。
- 测试旧调用兼容、检测错误、档位约束和安全处理；明确数据契约。
- 退出条件：不依赖实际删插件即可验证全部配置和决策行为。

## P2：发行组合与宿主（in-progress）

- 用户在 Ubuntu 24.04/WSLg 上对真实 GameTestCase 的 Linux 基础档确认视频画面播放正常，画面问题视为已解决。该次运行的 VLC 日志反复报告 ALSA 默认音频设备无法打开，视频音频尚不能判定为通过；控件闪烁/跳动另行排查，不能归因于 VLC 或视作视频画面验收失败。
- 音频定位：Ubuntu 原环境缺少 `libpulse0`，WSLg 使用 PulseAudio 服务而默认 ALSA 声卡不可用。独立 Ubuntu 安装 `libpulse0` 后，实际 miniaudio 库成功创建设备并启动；用户确认听到了该库产生的三秒测试音。安装 `libasound2-plugins` 并为测试进程显式配置 ALSA PulseAudio 默认设备后，ALSA PCM 打开成功，但实际视频听感尚未确认。原 Ubuntu 中 `libpulse0` 和 `libasound2-plugins` 的安装也已完成；不能据此声称所有 Linux 音频设备或视频声音均已验证。
- 后续用户验收：原 Ubuntu 24.04/WSLg 在安装 PulseAudio 客户端、ALSA 插件并为测试进程指定 PulseAudio 默认设备后，用户确认视频、音乐鉴赏和音频章节的剧情 BGM 都有声音。案例开场没有配置 BGM，单独的音频章节从 `audio.play` 淡入；为便于验证，仅在 `output/` 的临时副本中把入口改至音频章节，未修改案例项目。真实 Linux 桌面及其他音频环境仍待验证。
- 相同 GameTestCase 默认 WSLg 图形路径中，用户报告对白、NVL、底部工具栏闪烁/跳动；以 `LIBGL_ALWAYS_SOFTWARE=true` 和 `GALLIUM_DRIVER=llvmpipe` 启动同一发行物并使用现有测试资料副本后，用户确认明显改善或消失。此对照提示与图形路径有关，不证明具体根因、其他 Linux GPU 或旧版本表现；不能因此默认所有 Linux 用户切换软件渲染。

- 2026-12-03：新 Linux 运行包将 VLC 目录隔离并写版本标记；合包依标记替换，旧布局继续保守处理。源码发布和两条 Linux 发行打包入口均已调整。Windows 合包测试新增四档、未标记旧目录及未知标记版本覆盖；Ubuntu 24.04/Linux 打包脚本测试通过。现有模板转换成新布局、重建清单后由实际 compose 生成四档：压缩大小依次为 59,232,869 / 61,021,838 / 64,515,668 / 212,974,900 字节，解压大小为 137,605,497 / 141,888,252 / 151,154,841 / 512,910,707 字节。四档在现有 Ubuntu 24.04/WSLg 启动、进入会话和正常退出，基础、扩展、完整档的发行载荷分别通过 2 项既有视频鉴赏播放/暂停/跳转/恢复/释放测试。此模板由旧模板转换用于端到端验证，不能替代三个生产模板制作入口的全流程验收。
- 宿主 ELF 静态依赖检查发现运行时依赖 `libgcc_s.so.1`、`libstdc++.so.6`，Skia 依赖 `libfontconfig.so.1`；当前主机提供这些库，精简 VLC 使用主机 ALSA。静态检查不能发现全部运行时加载依赖；干净基线系统、真实 GPU/音频听感、完整格式与自定义宿主仍需验证，许可证/源码与重新链接义务仍待最终审查。不得将此阶段标为 verified。
- 干净系统后续验证：从 Ubuntu 官方 noble cloud rootfs 建立独立 Ubuntu 24.04.5 WSL 环境，校验上游 SHA-256。最小环境缺 fontconfig、ALSA；增加二者及 `libx11-6` 后启动因 Avalonia 动态加载的 `libICE.so.6` 缺失失败。补充 X11/GL 库后，四档真实 compose 发行包均在 WSLg 启动、进入会话并退出；基础档的三色与 MP4/H.264/AAC、扩展档三色与 12 份格式素材原生探针通过。静态扫描仍有 .NET 可选 LTTng provider 缺少 `liblttng-ust.so.0`，未验证系统跟踪。安装清单和日志见 `output/linux-clean-validation/` 与发布手册；真实 GPU、音频听感、自定义宿主和 LGPL 交付审查仍未验收。

- Linux 依赖清理实验：在 `output/vlc-linux-experiment/isolated-profile-experiment/` 从既有发行物复制三个临时副本，移除原 Ubuntu 媒体目录，基础/扩展仅放对应 VLC 核心及插件。none/basic/extended 文件展开大小分别为 137,683,095 / 141,965,358 / 151,231,899 字节；原先对应发行包为 497,511,583 / 501,793,846 / 511,060,387 字节。副本未重建发行清单，仅用于实验。
- Ubuntu 24.04/WSLg：三个副本均成功启动、进入会话、正常退出；基础/扩展各有 3 色原生画面探针通过，基础 MP4/H.264/AAC 与扩展 12 份格式素材原生播放探针通过；使用既有 Release 测试程序集和独立 VLC 载荷，视频鉴赏播放/暂停/跳转/恢复/释放各 2 项通过。各 VLC 文件 `ldd` 未报告缺失，但系统提供 glibc、ALSA 等，不能据此证明干净目标系统或动态加载闭包完整；无原生桌面 GPU 和音频听感验证。正式模板/发行逻辑、清单、许可证及跨系统依赖仍待完成。

- 将已验证的 Windows 插件闭包接入 compose；无视频模式处理宿主生命周期，重新生成并验证发行清单。
- 测试完整/无视频/基础/扩展、文件一致性和不支持的 RID；实际启动、视频解码和体积对比。
- 退出条件：每个实际支持的组合都有端到端证据，未知情况不会静默破坏功能。

## P3：审查与收尾（in-progress）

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

- Android arm64 扩展实验库在同一独立测试应用和鉴赏视频上实测：可播放且暂停按钮生效，但画面同样严重偏蓝；APK 的应用 ID、库 SHA-256 与 16 KB ZIP 对齐已核对。截图位于 output/vlc-linux-experiment/android-extended-gallery-device.png。基本档替换 i420_rgb 后仍偏蓝，独立 FFmpeg swscale 红色探针输出正确；根因仍未确认，不能认定扩展档通过。

- Android arm64 扩展库偏色定位：原生彩色探针复现 RV32 输出为 ARGB 字节顺序，红色帧为 255,254,0,0，而宿主按 BGRA 读取；调试日志显示 swscale I420 -> RV32 实际选择 argb。Android 固定 VLC 源码的 RGB32 与 FFmpeg 映射与 Linux 3.0.23 构建不同，在实验源码中改用 RGB32/BGR32 原生字节序映射后，红/绿/蓝输出分别为 BGRA 0,0,254,255 / 1,128,0,255 / 255,0,0,255，实际鉴赏视频颜色经用户确认正常。截图、探针与构建日志位于 output/vlc-linux-experiment/；当前仅为扩展 arm64 实验修正，基础档、其他 ABI、可复刻交付与完整播放验收仍待验证。

- Android arm64 基础实验使用 swscale 及与扩展相同的 RGB32 字节序映射修正后，红/绿/蓝回调分别为 BGRA 0,0,254,255 / 1,128,0,255 / 255,0,0,255；独立 Mono AOT 测试包的真实鉴赏视频画面正常。由已有测试包替换原生库并重新签名，116 个 AOT 程序集与内容保持字节一致，包名和 16 KB ZIP 对齐核验通过；APK 为 74,075,083 字节。手机系统显示总占用 348 MB，其中应用 187 MB、用户数据 161 MB（显示缓存 127 MB，属于数据统计，已有测试数据）。实验包位于 output/vlc-linux-experiment/android-basic-aot-fixed-signed.apk，不等于正式 Android 选档接入或完整格式验收。

- 将 Android RV32 映射补丁和实验构建包装入口加入 VideoProfiles/Notices；包装入口自动应用或确认补丁，遇到不匹配的源码拒绝构建。LF、CRLF、重复执行及未知源码检查通过；使用包装入口成功重建 Android arm64 基础 swscale 实验库，红绿蓝原生回调分别为 BGRA 0,0,254,255 / 1,128,0,255 / 255,0,0,255。实验入口仍依赖未分发的实验脚本，尚不是完整可复刻流程或正式发布集成；基础档真实应用画面仍待复验。

- Android arm64 Native AOT 体积实验：用户同意 output 独立构建，单独还原避免共享中间状态。NDK r30 与 .NET Native AOT 自带 libunwind 在原生链接出现重复符号；实验链接禁用 NDK 默认 unwind，补入本机 Linux NDK r28c 中的两个 ARM64 unwind 对象，成功生成 APK，但该混合工具链只用于试验。独立应用 org.galnet.nativeaottest 的 APK 为 72,605,002 字节，含 65,775,344 字节 Native AOT 主库及同一 galpak 和已修正基础 VLC；6 个 ELF LOAD 与 ZIP 均通过 16 KB 对齐检查。首次启动前手机显示应用大小 174 MB、数据和缓存 0；用户确认游戏和视频正常，未完成完整回归。包内原生库压缩约 35.63 MB，解出约 93.3 MB；应用安装目录 du 为 162,215 KiB（含 APK 70,976 KiB 和 lib 91,235 KiB）。SDK 报 Android Native AOT 实验性 XA1040，AOT 分析及异常处理警告仍需调查，不代表正式支持。

- Android 正式构建入口：有 `GalNetGamePackage` 时由可信 Headless 校验实际内容并读取手选档位；none 排除官方 libvlc，basic/extended 对 arm64-v8a、x86_64 校验固定哈希并替换，full 保留官方库；缺少工具、载荷、未知 ABI 或校验失败报错。仓库外模板需显式传入可信 Headless 路径。普通 .NET Android 增量构建曾复用较旧输入导致 APK 内容与选择不符，现刷新 SDK 生成的游戏资源和中间包。连续 none/basic/extended/full 构建，逐项验证最终 APK 中游戏包及 VLC 的哈希、许可证文件和 ZIP 16 KB 对齐；所有 APK 的 ELF LOAD 段符合 16 KB。arm64 基础 Mono AOT APK（135 个 ELF）在真机鉴赏播放、暂停、跳转和恢复，画面正常；none APK 使用有等待节点且与宿主契约一致的测试内容进入游戏界面。x64 基础与扩展实际 APK 包含正确库，未进行 x64 运行测试。
- arm64 扩展库的 10 组 MP4、MKV、WebM、AVI 代表素材经设备原生探针输出画面；探针关闭音频，不能代表这些组合的音轨或全长通过。基础和扩展色彩三色探针通过。重建脚本从固定 libvlcjni/VLC 源码、profile 补丁及 NDK r28c 构建基础 arm64；初次未使用 release 时裸进程探针因 JVM 断言失败，补充 release 选项后重建并通过三色探针。扩展和 x64 全新重建、16 KB 页真机、所有格式音频与 LGPL 静态重新链接义务仍需验收。发行组合 78 项回归通过；缺少检查器、未知 ABI、无效内容均拒绝。模板导出包含 Android targets、四个载荷及源码补丁。
- Android arm64 扩展版补充设备原生音画回调：MP4/H.264/AAC、MP4/HEVC/AAC、MKV/H.264/AAC 或 Opus、WebM/VP8/Vorbis、VP9/Opus 或 Vorbis、AV1/Opus、AVI/MPEG-4/MP3 或 PCM 共 10 个素材均获得非零音频样本和至少 3 帧画面；不是扬声器听感或全长播放验收。日志位于 output/vlc-linux-experiment/android-extended-av-fixtures.log。
- 使用最终 `rebuild-android.sh` 在全新工作目录一次性完成基础 arm64 Release 构建；得到 2,797,648 字节 libvlc.so，并在同一 Android 设备红、绿、蓝回调分别得到 BGRA 0,0,254,255 / 1,128,0,255 / 255,0,0,255。构建日志与探针记录在 output/vlc-linux-experiment/android-rebuild-clean-release*.log；扩展和 x64 尚未全新重建。
