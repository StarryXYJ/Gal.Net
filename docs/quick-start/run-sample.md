# 运行 Sample

这条路径会构建并运行仓库自带的 `GameTestCase`，不需要先创建项目。先完成[环境要求](requirements.md)，然后在仓库根目录打开 PowerShell。

## 1. 启动桌面 Sample

```powershell
python scripts/ci/live2d_demo.py
pwsh -NoProfile -File scripts/samples/run-cross-platform-sample.ps1
```

第一条命令下载官方 Haru 模型并校验 SDK，供 GameTestCase 编译使用；文件不提交 Git。第二条命令部署 Sample 契约、用 Headless CLI 编译内容、启动 Desktop Sample。首次启动会出现语言选择，然后进入标题页；玩家数据默认写入 `GameTestCase/.galnet/`。在 Windows x64 上，给第二条命令添加 `-Live2D` 可启用模型渲染；其他平台会跳过 Live2D 命令。

如果只想验证剧情逻辑、不需要窗口，改用[使用 Headless](headless.md)。

Sample 默认内置 Noto Sans CJK SC 的 Regular 和 Bold 字体，合计约 33.4 MB。字体会在 Desktop、Android、iOS 和 Browser 入口统一注册，因此中文显示不依赖目标设备或浏览器的系统字体；Browser 尤其不能假设英文之外的系统字体可用。

常用参数：

```powershell
# 使用另一个内容项目
pwsh -NoProfile -File scripts/samples/run-cross-platform-sample.ps1 -Project C:/work/MyGame

# 使用已经编译的内容，跳过契约部署和编译
pwsh -NoProfile -File scripts/samples/run-cross-platform-sample.ps1 -SkipBuild -BuildOutput C:/work/MyGame/Output

# 使用隔离的玩家档案
pwsh -NoProfile -File scripts/samples/run-cross-platform-sample.ps1 -Profile C:/temp/galnet-profile
```

`-SkipBuild` 只适用于内容和契约与当前播放器匹配的情况；它不会替你检查旧输出是否过期。

## 2. 使用发行包

如果 Release 提供匹配平台的整合 GameTestCase 包，完整解压后运行应用入口。纯 Sample 包没有游戏内容，需要先导出匹配契约的内容放到应用同级 `pak/`，或使用[游戏合包](../manual/publishing/game-distribution.md)。不要从压缩包内直接运行，也不要单独移动 EXE。

玩家发行版默认关闭内容路径参数和外部调试；开发版才能按其编译能力使用参数。详细说明见[启动与内容路径](../manual/sample/startup-and-content.md)。

## 常见问题

| 现象 | 先检查 |
| --- | --- |
| SDK 不匹配 | `global.json` 和 `dotnet --version` |
| 内容/契约错误 | 重新部署匹配契约并重新编译，不要修改清单 hash |
| 窗口报告内容缺失 | 是否使用整合包，或是否在应用根放置了 `pak/` |
| 原生音频构建失败 | 目标架构的 C++ 工具链或目标动态库 |

接下来：[创建自己的项目](first-project.md)，或阅读[Sample 使用手册](../manual/sample/README.md)。
