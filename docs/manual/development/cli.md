# 项目工具 CLI

`GalNet.Editor.Headless` 是 Editor 的命令行入口；`GalNet.Sample.Headless` 是终端玩家。第一次使用请先看[使用 Headless](../../quick-start/headless.md)，本页作为命令和边界参考。

## 查看当前命令

命令注册表会随构建变化，先从帮助开始：

```powershell
dotnet run --project src/Editor/GalNet.Editor.Headless -- help
dotnet run --project src/Editor/GalNet.Editor.Headless -- help --json
dotnet run --project src/Editor/GalNet.Editor.Headless -- help --search group --json
```

`help` 不需要作者项目或契约 DLL。发行版中的自包含 CLI 可以直接运行，无需安装 SDK。集成工具应读取 `help --json`，不要把帮助文本中的参数列表硬编码成长期契约。

## 常用任务

| 任务 | 示例 | 是否写项目 |
| --- | --- | --- |
| 查看导出包描述 | `game inspect <content-directory>` | 否 |
| 查询项目/Graph/Group | `project info`、`graph nodes`、`group entries` | 否 |
| 校验作者文件 | `validate <project>` | 否 |
| 只检查结构 | `validate <project> --structure-only` | 否 |
| 编译内容目录 | `build <project> --output <directory>` | 只写输出目录 |
| 导出完整包 | `export <project> --output <file.galpak>` | 只写输出文件 |
| 导出目录内容 | `export-directory <project> --output <new-directory>` | 只写新目录 |
| 批量修改项目 | `execute <project> <json-file|->` | 是，先 dry-run |
| 创建项目 | `project create <directory>` | 创建新目录 |

完整参数、必填字段和当前支持范围以 `help --json` 为准。项目创建、查询和编辑的详细说明也保留在 [Headless CLI README](../../../src/Editor/GalNet.Editor.Headless/README.md)。

## 一个可重复的内容流水线

```powershell
# 1. 使用目标播放器的契约
./scripts/contracts/build-project-contracts.ps1 `
  -ContractsProject ./src/Samples/GalNet.Sample.Contracts/GalNet.Sample.Contracts.csproj `
  -ProjectDirectory ./GameTestCase

# 2. 检查作者文件
dotnet run --project src/Editor/GalNet.Editor.Headless -- validate ./GameTestCase

# 3. 编译到独立输出目录
dotnet run --project src/Editor/GalNet.Editor.Headless -- build ./GameTestCase --output output/game-build

# 4. 运行终端玩家
dotnet run --project src/Samples/GalNet.Sample.Headless -- output/game-build --profile output/headless-profile
```

内容变更或契约变更后重新执行这条流水线。`-SkipBuild` 只适合明确知道输出仍匹配的场景。

## 校验边界

- 原始查询和 `--structure-only` 可以在缺少契约时读取部分作者文件，但不代表语义校验完成。
- 完整校验、schema 查询、Composite 编译和导出需要项目契约；工具不会把缺失契约静默替换成全局内置集合。
- `references` 是静态 JSON 引用候选；当结果的 `complete=false` 时，不能把空结果解释为没有引用。自定义 C#、表达式和不透明结构可能超出分析能力。
- `build`、`export` 和 `execute` 不会把作者目录、`Contracts/` 或链接路径当成安全的输出目标；失败会保留诊断，不应手工修改清单 hash 绕过检查。

## 输出协议和自动化

普通操作及错误输出协议版本 1 的 JSON，包含 `protocolVersion`、`operationId`、`success`、`data` 和 `diagnostics`；失败返回非零退出码。`execute` 的输入必须符合当前 operation schema，未知字段、缺少必填参数和不允许的 `null` 会被拒绝。项目文件批次应先使用 dry-run，再发布写入。

外部作者工具和热重载见[外部工具创作](../editor/external-tools.md)，内容导出见[游戏内容分包与资源补丁](../editor/content-packaging.md)，应用合包见[组合内容与应用，分发游戏](../publishing/game-distribution.md)。
