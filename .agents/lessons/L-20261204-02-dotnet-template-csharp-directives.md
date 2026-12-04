# dotnet 模板和 C# 条件编译

状态：confirmed

dotnet 模板引擎默认处理 C# 的 `#if`，未定义的符号可能使生成文件丢失分支。GameApp 模板中启动参数分支因此消失，实际启动时拒绝参数；生成文件和启动探针复现了问题。

在模板 staging 阶段用 `//-:cnd:noEmit` 和 `//+:cnd:noEmit` 包围带条件编译的 C# 文件，可保留编译器指令和名称替换。不要对需要名称替换的文件简单使用 `copyOnly`。应检查生成文件并运行实际消费者。来源：[GameApp](../../features/F-20261203-03-game-app-template/summary.md)。
