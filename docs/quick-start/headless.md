# 使用 Headless

GalNet 有两个不同的 Headless 程序：

- `GalNet.Sample.Headless` 是终端玩家。它加载已经编译的游戏内容，让你在没有 Avalonia 窗口时推进剧情、测试变量和存档。
- `GalNet.Editor.Headless` 是项目工具 CLI。它负责查看、校验、编译、导出内容，也可以执行项目文件操作。

Headless 不展示完整页面，也不能代替桌面/移动设备的输入、字体、音视频和窗口验收。

## 最短路径：编译并运行 GameTestCase

在仓库根目录执行：

```powershell
python scripts/ci/live2d_demo.py
pwsh -NoProfile -File scripts/samples/run-headless-sample.ps1
```

脚本会部署 `Sample.Contracts`、编译 `GameTestCase` 到 `GameTestCase/Output/`，再启动终端玩家。默认玩家数据位于 `GameTestCase/.galnet/headless/`。

常用参数：

```powershell
# 指定内容项目和输出目录
pwsh -NoProfile -File scripts/samples/run-headless-sample.ps1 `
  -Project C:/work/MyGame -BuildOutput C:/work/MyGame/Output

# 使用独立玩家档案
pwsh -NoProfile -File scripts/samples/run-headless-sample.ps1 `
  -Profile C:/temp/galnet-headless

# 复用已经编译的内容；确认契约和源码没有变化
pwsh -NoProfile -File scripts/samples/run-headless-sample.ps1 `
  -SkipBuild -BuildOutput C:/work/MyGame/Output
```

`-LoadSlot <n>` 和 `-SaveSlot <n>` 可以在启动时指定读档或保存槽。自定义项目不会自动获得 `GameTestCase` 的契约；先部署与播放器匹配的项目契约，再使用 `-SkipBuild`。

## 直接运行已经编译的内容

不使用脚本时，先用 CLI 编译，再启动终端玩家：

```powershell
dotnet run --project src/Editor/GalNet.Editor.Headless -- build GameTestCase --output output/sample-build
dotnet run --project src/Samples/GalNet.Sample.Headless -- output/sample-build --profile output/headless-profile
```

若项目契约尚未部署，先运行项目自己的契约构建脚本。`Output/`、`Contracts/` 和 profile 都是生成状态，不要提交到项目源码。

## 用 CLI 检查项目

先查看当前构建支持的命令：

```powershell
dotnet run --project src/Editor/GalNet.Editor.Headless -- help
dotnet run --project src/Editor/GalNet.Editor.Headless -- help --json
dotnet run --project src/Editor/GalNet.Editor.Headless -- help --search group --json
```

常用的检查顺序是：

```powershell
# 不修改项目，检查当前作者文件
dotnet run --project src/Editor/GalNet.Editor.Headless -- validate MyGame

# 只检查结构，不加载项目契约
dotnet run --project src/Editor/GalNet.Editor.Headless -- validate MyGame --structure-only

# 编译可运行内容
dotnet run --project src/Editor/GalNet.Editor.Headless -- build MyGame --output output/my-game

# 导出完整 galpak
dotnet run --project src/Editor/GalNet.Editor.Headless -- export MyGame --output output/MyGame.galpak
```

查询项目时可以使用 `project info`、`graph nodes`、`group entries`、`files`、`references` 和 `schema list`。这些查询的完整参数以 `help --json` 为准；静态引用分析可能返回 `complete=false`，不能据此证明自定义代码或表达式没有引用。

## 自动化和 JSON 输出

`help --json` 用于生成工具集成所需的命令和输入 schema。普通操作输出协议版本 1 的 JSON，包含 `operationId`、`success`、`data` 和 `diagnostics`；失败返回非零退出码。需要批量修改项目时使用 `execute <project> <json-file|->`，先用 dry-run 检查，再发布文件。

更完整的命令边界、契约要求和发布命令见[项目工具 CLI](../manual/development/cli.md)；外部创作和热重载见[外部工具创作](../manual/editor/external-tools.md)。
