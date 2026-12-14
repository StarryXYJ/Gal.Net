# 实现与验证

新项目的契约来源为显式 DLL、App、默认契约，按此顺序解析。显式 DLL 连同实际托管依赖复制到项目 Contracts；默认或 App 通过 project-contract.json 引用，App 缺少契约时显示提示并使用默认。GUI 和 Headless 创建支持发行目录/入口、已构建工程及平台映射模板。GameTestCase 显式使用其原有 Sample 自定义契约。工程来源当前读取 Debug 已构建输出，未构建时回退，不自动构建；重新构建后需重新打开项目。

桌面完整导出按显式契约或本次 App 发布契约编译作者内容，App 无项目契约时使用默认并提示。独立合包与 Android 不再将 DLL 字节差异当成不兼容；仍检查必要运行程序集及发行内容完整性。调试启动不再要求 App 和 Editor 的 DLL 哈希相等，会话内契约变化仍需要重启。

Windows .NET 10 Debug：来源/创建针对性测试、87 项发行组合测试、GUI 创建导出 12 项、真实 SDK 小型 App 合包 1 项、调试解析与内容更新各 2 项通过；GameTestCase 语义验证成功。AOT MSBuild 探针核对缺少项目契约可通过、缺少 Builtins 失败，AOT/IL 回退模拟测试通过。Headless locked restore 通过。

本轮未执行真实 Android、Linux、Native AOT 发行或真实图形调试；不能据此推断其运行结果。合包不能从已编译内容或契约 DLL 静态证明所有自定义运行实现，实际 App 仍需运行验证。独立 GameApp 模板为后续工作，先前未完成的模板工作区文件未纳入本 feature 提交。

## 2026-12-04 发布边界修订

用户确认契约 DLL 的唯一特别用途是 Editor 导出内容时加载 Entry 注册。galpak 不输出 `contractFiles`，契约哈希不参与 `buildId`；旧 `contractFiles` 字段也不保留反序列化兼容。内容合包、桌面/Android 发布及发行资产封存不再比较契约身份，也不再生成单独的 Sample 契约 ZIP。IL/R2R DLL 留在普通 `lib/` 依赖目录；Native AOT 发布不带 sidecar，只有构建内容时才将 ILC 输入复制到临时 Editor 工作目录。已更新发布脚本、CI 说明和当前契约边界文档；本轮未运行测试或构建。

当前规范：[项目文件](../../docs/spec/content/file-formats.md)、[条目](../../docs/spec/runtime/entries.md)、[调试](../../docs/spec/editor/debugging.md)；操作：[项目与工作区](../../docs/manual/editor/projects-and-workspace.md)、[发行](../../docs/manual/publishing/game-distribution.md)。
