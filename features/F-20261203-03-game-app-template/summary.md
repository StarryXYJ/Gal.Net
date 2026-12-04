# 独立 GameApp 模板实现总结

独立维护 `Templates/GameApp`，发行脚本从该目录生成源码副本与 `dotnet new` 模板。模板包含 Desktop、Android、iOS、Browser 入口和统一导出的工程映射；保留普通玩家截图，Sample 独有的截图条目仍留在 Sample。默认项目契约作为单独的 `GalNet.DefaultProjectContracts` 包发行，避免与 Sample 自定义同名程序集混入同一个包。

模板生成时保留 C# 条件编译指令，同时允许模板名称替换。应用工程可作为游戏项目的契约来源；仅显式指定 DLL 时复制到 `Contracts/`，见 [契约来源总结](../F-20261204-01-app-contract-alignment/summary.md)。使用说明见 [定制手册](../../docs/manual/extensions/customize-sample.md)。

验证：本地 0.3.0-preview.99 发行包生成成功，确认默认契约位于独立包；安装模板并生成 MyGame，Windows Desktop 还原及 Debug 构建通过；生成结果保留启动参数条件分支。Headless 使用生成的 Desktop 工程创建项目、导出内容成功，未创建 `Contracts/`；桌面实例使用导出内容启动，窗口存活 8 秒后结束探针。解决方案和平台映射路径均检查存在。未进行 Android、iOS、Browser 构建或运行，也未对游戏完整交互做验收。
