# 组合内容与应用，分发游戏

## 无 SDK 合并内容与运行包

发行 Editor 的自包含 CLI 提供 `compose`，`Tools/compose.ps1` 和 `Tools/compose.sh` 转发同一组参数。它们通过相邻 CLI 工作，无需源码仓库或 dotnet SDK；脚本需保留在发行包中的原位置。PowerShell 入口支持 Windows PowerShell 5.1 与 PowerShell 7，sh 入口可由 Git Bash 调用。

```powershell
./Tools/compose.ps1 --runtime 'GalNet-Sample.zip' --content 'MyGame.galpak' --output 'MyGame.zip'
# 也可直接调用 CLI
./GalNet.Editor.Headless.exe compose --runtime 'Sample目录' --content '导出的pak目录' --output 'MyGame.zip'
```

接受带布局元数据的纯 `win-x64` Sample ZIP/目录或 `linux-x64` Sample tar.gz/目录，以及完整 v4 galpak/内容目录；Windows 输出新 ZIP，Linux 输出新 tar.gz。已有输出、已有游戏内容的运行包、损坏或未声明的文件、越界路径、软/硬链接及特殊设备条目、缺少必要运行程序集均拒绝；契约 DLL 字节不同不会单独导致拒绝。输入不被修改，最终清单重建为 `Sample-Game`，包含内容 projectId/buildId 与所有发行文件 hash。内容目录中显式部署的 I18n JSON 与 ResourcePatches PAK 随包复制；这些覆盖内容仍由运行时执行语义校验。

## 视频播放格式

在编辑器的「项目设置 → 打包配置 → 视频播放格式」手动选择档位，再导出内容并合包。旧项目默认「完整兼容」。合包不会自动更换选择：

| 选项 | 检查和输出 |
| --- | --- |
| 无视频 | 检查已打包资源中没有视频，发行物不包含原生 LibVLC。 |
| 基础 | MP4/H.264，音轨为空或 AAC-LC；使用基础原生载荷。 |
| 扩展 | MP4/H.264 或 HEVC + AAC；WebM/MKV 的 H.264 + AAC/Opus、VP8 + Vorbis、VP9 + Vorbis/Opus、AV1 + Opus；AVI/MPEG-4 Part 2 + MP3/PCM。音轨也可为空。 |
| 完整兼容 | 保留运行包的完整 LibVLC，沿用原有兼容范围。 |

精简档只接受已识别的一个视频轨及最多一个单声道或立体声音轨，不接受字幕和其他轨道。检查进一步限定视频编码配置和像素格式，并拒绝已识别的隔行视频；未声明扫描方式时只抽查开头的帧，不能保证后续没有隔行画面，应使用逐行视频。不支持、无法识别或检查失败的文件会在合包时报出，作者可转换素材或手动选择完整兼容；检查不验证视频全长是否损坏。格式名称相同并不保证任意编码参数都支持。网络视频、额外字幕、运行后加入的外部媒体不在检查范围，作者需自行选择覆盖这些用途的档位。

目前精简档检查的视频像素格式为 8 位 `yuv420p`：H.264 Baseline/Constrained Baseline/Main/High、HEVC Main、VP8/VP9 profile 0、AV1 profile 0 和 MPEG-4 Simple；AAC 限 LC。音轨可省略，存在时最多两个声道。检测不到这些参数时会拒绝，而不是按扩展名推测。

无视频、基础、扩展支持 `win-x64` 和 `linux-x64` 运行包；基础和扩展的内容含视频时，需在 Windows 或 Linux x64 运行带可信探测器的合包工具进行检查。新 Linux 模板将 VLC 与完整版本依赖放在独立目录，合包按选档替换；宿主库须放在该目录之外，不能依靠 VLC 目录中碰巧存在的库。旧模板仍保守保留混放的其他原生库。Linux 的宿主还依赖系统 glibc、libgcc、libstdc++、fontconfig、ICU、X11 图形库及图形显示栈和音频服务；精简视频使用系统 ALSA。Ubuntu 24.04/WSLg 上已验证原生解码、鉴赏播放和四档样例发行物的启动退出；最小 Ubuntu 24.04.5 环境补充上述运行库后也验证了启动退出和精简档解码。WSLg 补充 PulseAudio 客户端、ALSA 桥接及测试进程专用配置后，用户确认剧情 BGM、鉴赏音频和视频声音可听见；这些桥接配置尚未自动集成。原生桌面图形和音频设备尚待验证，自定义宿主的额外依赖须自行提供。基础和扩展需要包含对应版本载荷的 Sample 模板和随合包工具提供的探测器；旧运行包缺少载荷时会报错。内容目录中有资源补丁时，这三个档位会拒绝合包；之后另行安装的补丁不会被提前检查。发行物只保留选中的原生载荷及其许可资料，完整兼容和无视频不保留两套备用载荷。公开分发前应遵守所附第三方许可和源码提供要求。

Android Sample 在绑定 `GalNetGamePackage` 的普通构建和发布中也读取实际 galpak 并检查所选档位：无视频移除 LibVLC，基础和扩展按 `android-arm64` / `android-x64` 安装经哈希校验的原生库，完整档保留官方库；不自动更换档位。精简档遇到其他 ABI、缺失或损坏的载荷会报错。构建时需要可信的 GalNet Headless 工具和随其提供的对应平台视频探测器；仓库内默认使用 `src/Editor/GalNet.Editor.Headless/bin/Release/net10.0/GalNet.Editor.Headless.dll`，可先以 Release 构建 Headless。仓库外的 Sample 模板通过 `-p:GalNetVideoCheckTool=<可信 Headless 可执行文件或 DLL 的绝对路径>` 指定已发布的工具，不能使用游戏包提供的程序。

Android arm64 已验证四档 APK 切换时游戏包和原生库的哈希、无视频样例进入游戏界面、基础与扩展的三色输出以及实际视频画面。扩展版的 10 组代表格式还在设备原生探针中输出了画面和非零音频样本；这些探针不代表实际扬声器听感、视频全长或所有编码参数均已验收。Android x64 已验证打包及二进制结构，尚未验证设备播放。精简库的来源与重建入口见随包的 `video-profile-notices/SOURCES.md`；公开分发前仍需核对全部第三方许可及静态链接的重新链接义务。

Android 编译方式提供 `IL`、`MonoAOT` 和 `AOT`（Native AOT）；Android 不提供桌面 `R2R`。独立发布脚本通过 `-Compilation` 选择，默认保留 `MonoAOT`；编辑器完整导出也提供选择。Native AOT 在当前 .NET Android SDK 中仍是实验性功能，本机 NDK r30 的链接冲突尚待处理；选择它不会自动回退为 Mono AOT。本轮新接入的完整导出还需在一致的还原状态下完成端到端验证。

最小 Ubuntu 24.04.5 验证环境除系统自带的 glibc、libgcc、libstdc++、ICU 外，显式安装了 `libasound2t64 libfontconfig1 libx11-6 libice6 libsm6 libxext6 libxrender1 libxrandr2 libxcursor1 libxfixes3 libxi6 libxkbcommon0 libx11-xcb1 libxcb1 libgl1` 及其发行版依赖；WSLg 提供显示服务。此列表是本次验证的环境，不保证其他桌面或自定义宿主的依赖相同。.NET 可选 LTTng 跟踪未验证。

```sh
./Tools/compose.sh --runtime 'GalNet-Sample-linux-x64.tar.gz' --content 'MyGame.galpak' --output 'MyGame.tar.gz'
```

Linux tar 可包含一个顶层应用目录，也可直接使用应用根；输出包含以输出文件名命名的顶层目录，并保留执行权限与空目录。普通文件/目录只接受 rwx 权限，拒绝 setuid/setgid/sticky。Linux 入口须为 x64 ELF，或以 `#!/bin/sh` 开头、由发行清单 nativeEntryPoint 指向包内 x64 ELF 的启动脚本；两者都须有用户执行位。Linux 目录输入需要 Unix 宿主才能读取实际权限；在 Windows 合并 Linux 包时使用 tar.gz 输入，避免猜测执行位。

应用发布生成 `docs/application-layout.json`（schemaVersion 1），记录 runtimeIdentifier、entryPoint、managedDirectory、contractsDirectory、contentDirectory。所有位置相对发行根，内容不得与程序/契约/清单位置重叠。Sample 从此布局定位默认 pak，与工作目录无关。部署方式与开发能力继续由 release-manifest.json 的 selfContained/sampleFlavor 声明。

内容导出的 `contractFiles` 记录加载该项目 schema 时的完整契约闭包字节身份，并参与 buildId。重新导出前若所用来源的磁盘契约与已加载 catalog 不一致则拒绝，需重新加载项目；合包验证发行文件完整性和必要运行程序集，但不会因契约 DLL 字节不同而拒绝。普通编辑器默认契约和 Sample 契约并不相同，创作项目应使用目标运行包的契约。低层 API 手工构造且没有契约身份的 catalog 可以导出，但其内容不能用于严格合包。

Linux 本地候选归档见[引擎发布](engine-release.md)；macOS `compose` 与签名仍在后续阶段。旧候选中的 CLI 不自动更新，使用包含上述能力的新构建。

## 从应用源码构建并合包

`build-compose` 对显式选择的应用 `.csproj` 执行 SDK 检查、还原和自包含发布，再封装标准布局并调用相同的严格 `compose`。内容可使用 `--content` 提供已导出的游戏包或内容目录，也可使用 `--game-project` 指定已保存的游戏项目，构建后导出内容再合包；两者须且只能指定一个。工具不修改旧运行包。需要项目要求的 .NET SDK、原生工具及锁文件；`global.json` 在应用项目目录生效，`--sdk-version` 可额外要求解析结果精确匹配。

```powershell
./Tools/build-compose.ps1 --app-project 'src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Desktop/GalNet.Sample.CrossPlatform.Desktop.csproj' `
  --content '导出的pak目录' --runtime-id win-x64 --entry-point GalNet.Sample.CrossPlatform.Desktop.exe `
  --version 1.0.0 --configuration Release --publish-profile WindowsReadyToRun --output MyGame.zip
```

也可直接运行 `GalNet.Editor.Headless[.exe] build-compose ...` 或 `Tools/build-compose.sh`。目标可选 `win-x64`、`linux-x64`、`android-arm64`、`android-x64`；Android 一键导出尚需端到端验收。配置默认 Release，flavor 默认 Player，可传 `--sample-flavor Developer`。`--publish-profile` 是应用项目中已存在的 profile 名称，不接受路径。桌面 `--compilation` 可选 `IL`、`R2R`、`AOT`，Android 可选 `IL`、`MonoAOT`、`AOT`；默认 `IL`。桌面 AOT 隐含裁剪，最终链接警告视为错误，并使用临时还原图而不改日常锁文件。仅 Developer 启用调试工具。

`--app-project` 也可指向包含 `app-projects.json` 的应用模板目录；工具按 `--runtime-id` 查找明确声明的 `.csproj`，映射缺失或无效时失败。桌面需提供入口，Android 不使用该参数；输出须位于模板目录之外。桌面 `--game-project` 读取磁盘上已保存的项目，使用显式指定的契约，否则使用本次 App 发布契约或默认回退，不会更新或替换项目目录中的契约。GUI 桌面完整导出同样选择契约，内容在发布后捕获；无法加载所选契约或内容不符合该契约时失败。Android 目前仍使用项目现有契约。

`--msbuild-properties` 接受 JSON 对象，附加字符串、数字或布尔 MSBuild 属性；例如 `--msbuild-properties '{"ContinuousIntegrationBuild":true}'`。附加属性可覆盖一般默认值；构建模式、目标 RID、版本、配置、profile、调试 flavor 和严格 AOT 链接由对应 CLI 选项或既定要求控制，不能通过附加属性覆盖。按目标平台准备 AOT 原生工具链；不要从 Windows x64 的验证推断 Linux AOT 已验收。

应用发布输出必须包含显式 `--entry-point` 文件及 Core/Builtins；桌面源码导出在没有 Project.Contracts 时使用默认契约并提示（显式指定时使用该契约）。AOT 捕获原生编译实际使用的 Core/Builtins 及可选项目契约；项目契约缺失时同样使用选定或默认契约。IL/R2R 发布还需要自包含运行时；AOT 不依赖 CoreCLR，GalNet Player 的发布目标捕获原生编译器实际使用的 Core/Builtins 和可选项目契约并验证构建期间未变化，放入 `lib/contracts`。封装统一使用 `lib/docs/pak`；Windows 入口为 `lib/<apphost.exe>`，Linux 根目录的 sh 入口设置自己的 loader 路径并调用 `lib/<apphost>`。应用需按 application-layout.json 定位内容和可写用户目录，不能硬编码工作目录。不同布局的定制宿主需自行适配后使用预编译 compose，不猜测任意 csproj 的入口。

Linux 另需 `--media-directory <准备好的目录>`，其中包含 native、licenses、media-manifest.json，格式来自 prepare-linux-media.py；`--miniaudio-native <目标动态库>` 可把已编译的音频库交给项目。Windows 构建 Linux 时必须提供目标库，不能使用 Windows native。示例使用 `--runtime-id linux-x64 --entry-point GalNet.Sample.CrossPlatform.Desktop --publish-profile Desktop --miniaudio-native libgalnet_miniaudio.so --media-directory linux-media --output MyGame.tar.gz`。媒体库核对 ELF x64，完整目标系统加载仍需 Linux 实跑。

使用 `--content` 时，合包无法重新校验作者数据与 App 契约的语义；契约或内容变化后应使用作者项目重新导出并测试。桌面 `--game-project` 在本次构建后使用显式指定的契约，否则使用 App 发布契约或默认回退。SDK、还原、发布分别保留 stdout/stderr 和退出码，日志目录随 JSON 结果返回；失败不发布最终游戏包，清理自有暂存目录，保留诊断日志。Ctrl+C 停止本次 SDK 进程树并返回 130，普通构建失败返回 5，参数错误返回 2。构建可能产生应用项目正常的 bin/obj 和原生编译缓存，不清除这些项目缓存。

契约字节可能因构建配置和源码路径上下文不同而变化。项目打开和编辑按来源引用默认或 App 契约；仅显式指定的 DLL 保存在项目 `Contracts/`。桌面一键导出优先使用显式契约，否则使用本次发布的 App 契约。已导出内容的独立合包不以 DLL 字节身份判断兼容，也不能重新验证作者数据，需通过实际运行验证。该流程只验证可加载契约和项目内容，不能证明自定义运行时代码的一切行为。

需要联调时，在 `scripts/ci/publish-applications.py` 使用 `--debug`；同时传入 `--bind-game` 可构建绑定 GameTestCase 的调试播放器。BoundDeveloper 接受调试启动参数，但仍校验加载内容的项目身份。正式发布的附件和编译方式见[引擎发布](engine-release.md)；其他模式可按需在本地构建。见 [应用发布矩阵](../../../scripts/ci/README-applications.md)。

完整版无需用户安装 .NET；系统 DLL、Avalonia/Skia/HarfBuzz 与 VLC 视频插件都是体积来源。R2R 保留 IL 并增加预编译代码，不能按 AOT 的体积预期评估。DLL 数量主要来自 VLC 插件，不能仅按扩展名删除；当前保留 x64 插件能力集合。Editor 与 CLI 先独立发布，再将字节一致的重名文件合并到同一目录，依赖冲突会明确失败，不覆盖另一程序的依赖。

应用封装会核对版本、源码 commit、完整文件哈希、部署方式与契约字节身份，最终使用 `cross-platform-release.py seal` 封存矩阵。具体参数见 [引擎发布](engine-release.md) 与 [应用发布矩阵](../../../scripts/ci/README-applications.md)。归档检查不能代替真实桌面/设备的启动、正常退出、存读档和音视频验收。

## 维护者构建绑定游戏

仓库内的 CrossPlatform Sample 可从现有游戏包构建：

```powershell
python scripts/ci/publish-applications.py --rid win-x64 --out output/game-raw --pak path/to/game.galpak
python scripts/release/cross-platform-release.py desktop --raw output/game-raw --out output/game-bundle --game-only
```

`--debug` 启用游戏调试；`--framework` 不包含 .NET 运行时。Linux 的 `--rid linux-x64` 封装还需 `--media` 指向准备好的私有媒体目录。脚本构建的是仓库 Sample 宿主，游戏包必须由该目标构建字节一致的契约导出；它会安装校验包、提取项目身份并核对契约，不能用它构建任意自定义宿主。Android 可运行 `pwsh scripts/ci/publish-android-sample.ps1 -Out output/android -Pak path/to/game.galpak`；省略 `-Pak` 时使用 GameTestCase。Android 构建还需要对应 workload 和 NDK，并校验目标契约。移动端调试暂未接通。
