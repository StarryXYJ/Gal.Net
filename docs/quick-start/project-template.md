# 项目模板与推荐流程

GalNet 项目分成两层：**内容项目**保存剧情和资源，**应用项目**提供玩家界面、平台入口和发布配置。模板只解决应用项目，不会替你生成游戏内容。

## 先选择正确的起点

| 你的目标 | 推荐起点 |
| --- | --- |
| 学习 Editor、写剧情 | 仓库自带 `GameTestCase` 或一个空内容项目 |
| 给现有内容换一个玩家应用 | `Templates/GameApp` |
| 修改 Sample 与模板共用的页面和组合 | `Templates/GameApp/src/GameApp/GalNet.GameApp/GalNet.GameApp/` |
| 修改引擎、Editor 或 CLI | 仓库源码和[首次源码构建](build-from-source.md) |

不要把 `GameTestCase/Output/` 当成项目模板：它是编译产物，不是作者源文件。

## 方式一：从源码复制 GameApp

在仓库根目录执行，输出目录必须不存在：

```powershell
python scripts/samples/export-template.py --output C:/work/MyGame
cd C:/work/MyGame
```

然后配置能取得同一版本 GalNet 包的 NuGet 源，并使用同一版本还原和构建：

```powershell
dotnet restore src/GameApp/GalNet.GameApp/GalNet.GameApp.Desktop `
  -p:GalNetPackageVersion=<version>
dotnet build src/GameApp/GalNet.GameApp/GalNet.GameApp.Desktop `
  -p:GalNetPackageVersion=<version> --no-restore
```

### 默认字体

Sample 和 `Templates/GameApp` 都自带 Noto Sans CJK SC 的 Regular、Bold 两个字重，并在四个平台入口统一调用 `WithDefaultFonts()`。它会先注册 Avalonia 自带的 Inter，再把内置 CJK 字体放在中文回退链的第一位；这样 Browser 不依赖浏览器或操作系统是否提供中文字体，Android 也不会因为系统字体映射差异出现缺字。

两个 OTF 文件合计约 33.4 MB（未压缩，最终包体积取决于平台打包和压缩方式）。字体放在应用项目自己的 `Assets/Fonts` 下，不会因为引用 `GalNet.Avalonia` 而进入核心包。

如果要换成自己的字体，请同时移除或替换应用项目中的 `Assets/Fonts` 字体文件，并把平台入口的 `.WithDefaultFonts()` 换成自定义的 `FontManagerOptions` 注册。只删除字体文件而保留 `WithDefaultFonts()` 会导致运行时找不到资源；Noto 字体随资源附带的 `NotoSansCJK-LICENSE.txt` 也应随替换一起处理。

复制脚本会写入 `template-manifest.json`，记录来源提交、工作区是否有未提交改动和文件哈希。保留模板目录层级；不要复制引擎 C# 源码，也不要把生成的 `bin/`、`obj/` 或 lock 文件带入模板交付。

## 方式二：使用 dotnet new 模板包

如果已经取得与引擎版本匹配的 `GalNet.Templates` 包：

```powershell
dotnet new install GalNet.Templates
dotnet new galnet-game -n MyGame --title "我的游戏" -o MyGame
```

模板包只生成应用源码和平台工程，不包含游戏内容。生成后仍需配置包源、取得对应版本的 GalNet 包，并按生成项目 README 选择平台工具链。

## 接入内容项目

应用默认从同级 `pak/` 加载内容。内容项目仍由 Editor 或 Headless CLI 管理：

1. 用目标应用构建出的契约创建或打开内容项目。
2. 用 [使用 Headless](headless.md) 校验、编译和导出 `.galpak`。
3. 将最终内容放入应用的 `pak/`，或按[游戏分发](../manual/publishing/game-distribution.md)合包。
4. 先在 Headless 验证剧情逻辑，再在 Desktop 验证页面、输入、音视频、存档和正常退出。

应用契约、项目契约和默认契约不是同一个东西；只要契约来源发生变化，就重新打开项目，让 Editor 重新读取 Entry 注册并重新导出内容。不要只凭程序集版本号推断 Entry schema 相同。

## 推荐开发流程

1. 先写一段只有文本和一张图的内容，保持内容项目和应用项目分开。
2. 每次修改后先 `validate`，再 `build`；自动化任务使用 Headless，人工体验使用 Desktop。
3. 内容闭环稳定后，再加入翻译、音频、视频和资源补丁。
4. 最后定制应用页面、主题、平台生命周期和发布模式；平台工程存在不等于该平台已经验收。
5. 发布前重新导出内容，使用目标应用的契约和视频档位，测试新游戏、存档、读档、更新内容和正常退出。

## 常见误区

- 不要打开或提交 `Output/` 来代替 `Graph/` 和 `Graph/groups/*.rawgalgroup`。
- 不要把 Editor 默认契约和玩家应用契约混用。
- 不要在内容变化后继续使用 `-SkipBuild` 的旧输出。
- 不要把模板生成成功、桌面构建成功或 APK 打包成功写成完整平台支持。

应用页面和宿主的高级定制见[定制跨平台 Sample](../manual/extensions/customize-sample.md)；项目文件格式见[项目与发布格式](../spec/content/file-formats.md)。
