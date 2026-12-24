# 跨平台后端接入

## 可选 Live2D 后端

需要 Live2D 的 Avalonia 宿主可以引用 `GalNet.Live2D.CSharp`，通过 `AvaloniaGamePresentationOptions.CreateLive2DBackend` 注册 `CSharpLive2DBackend(coreLibraryPath)`。工厂在 UI 线程运行，创建的后端由 presentation 拥有，可通过 `AvaloniaGamePresentation.Live2D` 获取。宿主需自行提供兼容 Cubism 5 R1 的 `Live2DCubismCore.dll`；该项目没有打包 Core。调用方也可以注册自己的 `ILive2DBackend`。未设置工厂时 `Live2D` 为 null；不引用该可选项目的应用不会获得 C# Live2D、OpenTK 或 Cubism Core 依赖。GameApp 模板可通过 `EnableLive2D=true` 和 `Live2DCorePath` 在 Windows x64 构建时注册默认后端并将 Core 复制到应用输出；两个属性须同时传给还原与发布。

例如，在游戏的 `AvaloniaGameHostOptions` 配置中引用该后端项目并设置：

```csharp
Presentation = new AvaloniaGamePresentationOptions
{
    CreateLive2DBackend = _ => new CSharpLive2DBackend(coreLibraryPath)
}
```

`coreLibraryPath` 应指向游戏自行部署的兼容 Core 动态库。使用其他后端时，让工厂返回该后端的 `ILive2DBackend` 实现即可。

配置后，`AvaloniaGamePresentation.Live2DPresenter` 负责从资源集合创建模型、将帧送入场景，并在图层隐藏或替换时释放模型和文件租约。将它传给 `AddBuiltinImplementationsWithLive2D` 的 `live2DPresenter` 参数；示例宿主已完成此连接。未配置后端时不注册 Live2D 命令，运行时记录警告并跳过；恢复的 Live2D 图层不会显示。`Failed` 事件报告渲染线程的不可恢复错误。

`live2d.show` 使用模型资源 ID 和图层句柄创建模型；`live2d.expression` 选择表情，`live2d.motion` 使用动作组和从零开始的索引播放动作，`live2d.hide` 或 `layer.hide` 隐藏模型。位置、层级和透明度可通过图层及动画命令控制。存档保留模型、图层状态和表情，读取后动作从待机重新开始；首版不提供 Live2D effect。

模型以 `.model3.json` 为入口，引用文件和各自的 `.meta` 需要位于项目资源目录内。导入单个模型文件时会同时复制其引用文件，也可以导入完整模型目录；编辑器会为这些资源建立身份。重新运行会读取项目中已有资源的更新；发布包需要重新构建 PAK。新增依赖文件需通过编辑器导入以生成元数据。

该后端已在 Windows x64 以 Haru 模型验证两个实例、表情、动作、取消、PAK、图层合成和读档恢复。其他平台及长期运行尚未验证。

## 配置、构建与边界

默认 `galnet.project` section 版本为 2，使用 `audioBuses` / `audioTracks[].busId`。旧 section v1 被明确拒绝，需更新字段和版本；SEffect 旧 `trackId` 改为 `targetId`，旧 EQ 参数 `attenuationDb` 删除。音频轨道/效果状态表版本为 2，并新增 `builtin.audio.channels`，旧档不能混用。

Windows 开发构建需要 Visual Studio C++ Build Tools；源码固定 miniaudio 0.11.23，构建按目标 RID 选择 x64/ARM64 工具链，在 `obj/native/<rid>/` 生成并复制 `galnet_miniaudio.dll`，发布目录也包含它。ARM64 需要安装对应 C++ 工具；脚本按目标架构检查编译器、头文件和静态运行库，并显式选择版本最高的完整 MSVC 工具集，允许 ARM64 与 x64 使用不同的并存版本。其他系统通过 `native/CMakeLists.txt` 构建，并由 `GalNetMiniaudioNativePath` 传入匹配目标的动态库；Android/iOS 的包内原生库归宿主平台项目部署，不能仅依赖普通 Content 复制。当前实机验证 Windows x64，Windows ARM64 已验证原生库交叉编译、PE 架构和导出接口。内置解码支持 WAV/MP3/Ogg Vorbis/FLAC，其他格式明确报错；当前不提供 Send、跨 Bus 路由或 Sidechain。构建示例和验收边界见[跨平台后端接入](media-and-platform-backends.md)。

原生 ABI 当前为 3：路径统一为 UTF-8，Windows 内部转换为宽字符；设备回调使用静态 `UnmanagedCallersOnly` 入口和显式上下文，导入使用 `LibraryImport`；解码器支持 PCM 帧跳转。托管适配器和原生库必须一起更新，ABI 检查会拒绝不匹配版本；旧库缺少版本入口时同样不能运行。

后端构造工厂为 `AvaloniaGamePresentationOptions.CreateAudioHost(assets, files)`。新适配器的所有权交给呈现会话，借用的 materializer 仍由宿主拥有。默认后端在后台解码至每实例两秒 PCM 有界缓冲，设备回调不读文件、不等待 Runtime 锁、不发布终态订阅；终态与文件释放在后台完成。源耗尽导致的缓冲不足填静音，不能据此宣称任意存储/设备条件下绝无断音。

设备不可用时保留 PCM 效果目录和逻辑能力，避免设备状态使可移植存档的效果校验失效；实际 Start 通过 Failed 终态降级。

`PcmAudioPlaybackHost.SupportsOutputSuspension` 表示输出实现是否支持可选的 `IAudioOutputLifecycle`。宿主可在控制线程调用 `SuspendOutput()` / `ResumeOutput()`；不得从设备渲染回调调用。暂停等待设备回调结束，不改变剧情 voice 的 Pause、gain、位置或 DSP 状态；解码仍可在有界缓冲范围内预读。Miniaudio 暂停时释放设备，恢复时重新选择默认设备，失败可重试；不自动监听系统音频焦点、路由或应用事件。宿主应先处理系统音频会话，再通知后端，并单独协调剧情推进。输出暂停不等于 Engine 停止，也不生成系统终止后的恢复点。

本页覆盖引擎后端，不创建 Avalonia Android/iOS App 模板。Core/Runtime 的执行和存档逻辑、PAK 格式、PCM 混音/DSP 继续共享；平台宿主选择资源入口、媒体实现和原生库部署。普通目录中的存档/变量/进度继续使用现有 .NET 文件实现，由宿主传入沙盒可写目录，不再包装一套 File API。

后端 Windows/Linux/macOS 矩阵保留在 `Backend portability` workflow，通过 `workflow_dispatch` 手动运行；勾选 `native_aot` 才额外执行 Windows/Linux 的 Headless AOT 验收。PR 默认仅运行一个 Windows job 的完整普通测试，避免重复后端矩阵进入日常检查。CI 与发布操作见 [本地 CI 与发布](../publishing/engine-release.md)。

## 从包内流读取 PAK

```csharp
var provider = new PakStreamProvider(
    new Dictionary<string, Func<Stream>>
    {
        ["assets"] = () => OpenPackagedResource("Assets/assets.pak")
    }, resourceTypes);
using var assets = new AssetManager([provider]);
await using var files = new AssetFileMaterializer(assets, applicationCacheDirectory);
```

`OpenPackagedResource` 是宿主提供的普通委托，可调用 Avalonia AssetLoader、Android AssetManager 或其他资源 API。每次返回独立、位于 PAK 起点的新可读流；provider 负责关闭流，不要求流可寻址，也不枚举包内目录。此入口沿用当前 Archive 的全量内存加载，不是大 PAK 的随机访问或流式解压方案。媒体实体化始终来自 AssetManager acquire 的字节，并保留文件租约。

Graph/settings/I18n 的默认 `InstalledGameContentProvider` 仍读取展开后的安装目录。可将已验证游戏内容安装到应用私有目录再使用该实现；直接从应用包读取这些内容需实现现有 `IGameContentProvider`。新增 PAK 流入口不表示整个安装内容加载器已变成流接口。

## 构建原生音频

### 当前 WSLg 候选的手动运行

已生成本地 Linux Developer 候选及其工作区依赖时，在 WSL 中运行：

```bash
cd /mnt/g/program/GalDotNet
bash scripts/samples/run-wsl-sample.sh
# 只检查候选、显示环境和渲染驱动，不启动游戏
bash scripts/samples/run-wsl-sample.sh --check
```

该入口默认使用 `out/cross-platform-p3b-current/linux-developer`、工作区解压的 VLC 依赖及原有 `manual-profile`，不是正式 Linux 安装器，也不编译应用。在有 `/dev/dxg` 且调用者未指定 `GALLIUM_DRIVER` 时，仅为子进程选择 `d3d12`；当前 WSL 主机不指定该选项会使用 llvmpipe 软件渲染，显式指定后 `glxinfo -B` 确认 Intel UHD / Accelerated: yes。启动时打印驱动信息；此项说明图形驱动选择，不代替游戏实际帧耗时或 blur 效果验收。调用者可通过 `GALLIUM_DRIVER=llvmpipe` 做软件渲染对照。

自定义候选、依赖或测试 profile 时，分别设置 `GALNET_WSL_SAMPLE_ROOT`、`GALNET_WSL_NATIVE_ROOT`、`GALNET_WSL_PROFILE` 的绝对路径。所有驱动选择仅作用于此次运行，不修改 shell 配置或系统驱动。

桌面 CMake 构建示例（在所需架构的编译器环境执行）：

```sh
cmake -S src/Infrastructure/GalNet.Media.Miniaudio/native -B out/native -DCMAKE_BUILD_TYPE=Release
cmake --build out/native --config Release
cmake --install out/native --config Release --prefix out/native/install
```

产物为 Windows 的 `galnet_miniaudio.dll`、Linux 的 `libgalnet_miniaudio.so`、macOS 的 `libgalnet_miniaudio.dylib`。Windows 默认托管构建也可自动调用 MSVC，按目标 RID 选择 win-x64/win-arm64，原生输出按 RID 隔离。脚本从已发现的 VS 实例中选择目标架构的编译器、头文件和静态运行库齐全的最高版本工具集，并用 `-vcvars_ver` 显式初始化；不要求默认最新工具集也安装该架构。自备动态库时传入绝对路径：

```sh
dotnet build path/to/Host.csproj -p:GalNetMiniaudioNativePath=/absolute/path/libgalnet_miniaudio.so
```

自备路径只关闭默认自动原生编译，并把该动态库复制到普通构建/发布输出；库的 CPU 架构和系统 ABI 必须与目标一致。Miniaudio 原生 ABI 为 3，托管和原生部分应同时更新。构建禁用 null 音频设备，无法打开真实设备时按初始化失败报告。

Android 使用 NDK CMake 工具链，例如：

```sh
cmake -S src/Infrastructure/GalNet.Media.Miniaudio/native -B out/native-android \
  -DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
  -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-23 -DCMAKE_BUILD_TYPE=Release
cmake --build out/native-android
```

平台宿主将生成的 `.so` 声明为对应 ABI 的 `AndroidNativeLibrary`；普通 Content 复制不替代 APK 内原生库打包。系统音频焦点和路由事件仍由宿主接入。

iOS 在有 Xcode 的 macOS 上构建静态库，设备与模拟器分别构建：

```sh
cmake -S src/Infrastructure/GalNet.Media.Miniaudio/native -B out/native-ios \
  -DCMAKE_SYSTEM_NAME=iOS -DCMAKE_OSX_SYSROOT=iphoneos -DCMAKE_OSX_ARCHITECTURES=arm64 \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=15.0 -DGALNET_MINIAUDIO_STATIC=ON -DCMAKE_BUILD_TYPE=Release
cmake --build out/native-ios --config Release
```

宿主用 `NativeReference` 链接生成的 `.a`，选择 `Kind=Static`、`ForceLoad=true` 并带上 CoreFoundation/CoreAudio/AudioToolbox frameworks；构建托管适配器时传入全局属性 `GalNetMiniaudioStaticLink=true`，使导入绑定 `__Internal`。动态和静态托管变体应使用独立输出目录。宿主负责 AVAudioSession 策略，先激活系统音频会话再恢复设备。这些移动端命令是接入路径，当前 Windows 验证环境未执行其编译、签名和实机播放。

## 系统中断与视频替换

`PcmAudioPlaybackHost` 可通过 `SupportsOutputSuspension` 检查能力，在控制线程调用 `SuspendOutput` / `ResumeOutput`。Miniaudio 暂停会关闭设备并等待回调结束，恢复重新打开当前默认设备；保留源、租约、剧情 Pause 和 DSP，失败可重试。后台读取只继续到有界 PCM 缓冲填满。宿主负责将系统中断/路由事件映射到这些调用，并另外处理剧情暂停与恢复点；后端不会调用终态 `Engine.StopAsync`。

剧情视频可通过 `AvaloniaGamePresentationOptions.CreateVideoPresenter` 提供任意 `IVideoPresenter`，返回实例由呈现会话拥有并优先异步释放。该 presenter 需要将画面接入宿主场景组合，不能仅创建一个脱离图层的播放器。默认仍为 LibVLC CPU 像素输出，不宣称已经支持移动端硬件解码与零拷贝。需要继续用 LibVLC 时，可用 `LibVlcRuntime(() => CreatePlatformLibVlc())` 完成平台初始化并创建实例；运行时拥有返回值，工厂失败保留 InitializationError。Gallery 视频仍使用默认 LibVLC 服务和控件，不会随剧情视频工厂一起替换；音乐鉴赏由 `AvaloniaPlayerHost` 注入独立 miniaudio 预览后端。

## 桌面 VLC 配置与会话所有权

剧情视频、Gallery 视频播放/缩略图和 Editor 音频预览通过 `GalNet.Media.LibVlc.LibVlcFactory` 创建会话。组合根可以在 `AddAvaloniaGameView` / `AddEditorServices` 前注册自己的 singleton factory；默认注册使用 TryAdd，不覆盖宿主选择。工厂只集中原生初始化和加载配置，每个调用方仍释放自己的 LibVLC/MediaPlayer，Gallery 与剧情播放器不互相接管。直接使用 `AddAvaloniaGameView` 的自定义宿主若需要音乐鉴赏，须注入 `IGalleryAudioBackend`；`AvaloniaPlayerHost` 默认注册 miniaudio 实现。

```csharp
services.AddSingleton(new LibVlcFactory(new LibVlcOptions
{
    NativeLibraryDirectory = absoluteNativeDirectory,
    PluginDirectory = Path.Combine(absoluteNativeDirectory, "plugins")
}));
```

显式路径必须绝对化；私有目录和 UseSystemLibraries 二选一。Windows 默认使用托管入口目录下的 libvlc/<RID>，不依赖工作目录。缺库、缺插件目录或初始化错误包含 RID、配置路径与原始原因，不自动改用已安装 VLC。工厂暴露 NativeVersion / InitializationError；LibVlcRuntime 保留初始化失败以供宿主报告。

原生库加载和 VLC_PLUGIN_PATH 为进程级配置，首次初始化受锁保护；后续会话必须使用相同配置，禁止运行中切换另一套库/插件。插件目录保留至进程结束，因为 VLC 可能延迟加载插件。剧情像素输出继续使用 --avcodec-hw=none。

Linux 默认使用系统 loader；LibVLCSharp 的 Core.Initialize(directory) 参数不支持 Linux，显式私有目录会报错。私有 Linux 候选通过进程启动前的 LD_LIBRARY_PATH 加载包内 native、native/vlc 和托管程序目录，不能靠传入 Core.Initialize 路径实现私有部署。启动入口与打包步骤见 [发行打包](../publishing/engine-release.md)。Ubuntu 24.04.3 / WSLg 已验证独立解包后的 Editor/Sample 窗口、正常退出及包内 VLC/FFmpeg 真实视频帧；Gallery/缩略图、完整调试和原生 Linux 桌面仍待验收。媒体来源/版权随包记录，公开再分发前还需源码可用性及许可审查。macOS 原生部署/.app 与移动绑定仍未实测，不声明三平台完整可用。

## AOT 与验证范围

静态音频回调和源生成 P/Invoke 已消除该原生边界的动态委托 thunk；Core/Runtime、内置契约、Assets 和文件持久化的玩家 JSON 路径也已接入源生成元数据。状态数组、自定义资源、配置和字段 schema 均提供显式注册入口，普通 JIT 保留反射兼容路径。现有 Headless Sample 用标准 PublishAot 选项完成 Windows x64 原生发布并运行自检，确认动态代码/反射 JSON 均关闭；最终 ILLink/ILC 警告作为错误处理。操作和验收范围见 [NativeAOT 发布与扩展契约](../publishing/native-aot.md)。

桌面自检覆盖引擎和文件后端，不代表 Avalonia/Skia、LibVLC、原生设备或 Editor/CLI 作者编译器全部支持 AOT。移动端最终发布闭包、原生打包和实机生命周期仍需对应环境验收。不要用全局关闭裁剪或吞掉 IL 警告作为支持证据。

本轮本地证据：资源测试 76 项、音频普通测试 26 项、真实 Windows x64 设备测试 2 项、视频工厂/失败清理测试 5 项及架构测试 52 项通过；CMake 动态库在 Windows x64 构建成功。Core/Runtime 的 AOT/裁剪分析构建通过但仍报告 IL2026/IL3050 等警告。补装 ARM64 MSVC 14.44 后，Windows ARM64 原生库交叉编译通过，确认 PE Machine 为 `0xAA64` 且 8 个原生 ABI 导出齐全；`GalNet.Media.Miniaudio` 的 Release / `-r win-arm64` 托管及原生组合构建也通过，0 错误。并验证 x64 仍选用完整的 MSVC 14.51，PE Machine 为 `0x8664`。Windows ARM64 尚未做实机运行验收。`.github/workflows/backend-portability.yml` 增加 Windows/Linux/macOS 的资源、原生解码和 CMake 验证任务，远端任务尚未在本地执行。Android/iOS 原生打包、系统中断、移动 GPU/Shader 和移动宿主 AOT 发布验收仍待对应环境完成。
