# 首次源码构建

本页面向要修改 GalNet 引擎、Editor 或工具的开发者。如果只是体验游戏或写剧情，请从[运行 Sample](run-sample.md)开始，不需要先构建整个仓库。

先满足[环境要求](requirements.md)，以下命令均在仓库根目录运行。

## 构建并启动 Editor

```powershell
dotnet restore src/Editor/GalNet.Editor/GalNet.Editor.csproj --locked-mode
dotnet build src/Editor/GalNet.Editor/GalNet.Editor.csproj --no-restore
dotnet run --project src/Editor/GalNet.Editor/GalNet.Editor.csproj --no-build
```

Editor 打开后可新建项目或打开已有项目。源码启动时会使用随当前构建提供的默认作者契约；要运行 Sample 内容，应改用与目标播放器匹配的项目契约。

## 构建并查看 CLI 帮助

```powershell
dotnet run --project src/Editor/GalNet.Editor.Headless -- help
dotnet run --project src/Editor/GalNet.Editor.Headless -- help --json
```

成功时返回当前构建的命令帮助。CLI 与 Editor 共享作者服务；完整命令和参数以 `help --json` 为准。需要终端运行和自动化示例时，继续阅读[使用 Headless](headless.md)。

桌面完整构建、测试和工作负载边界见[开发验证](../manual/development/build-and-test.md)。本页只给出首次构建路径，不代表已运行全部平台与媒体验收。
