# Scripts

仓库脚本按用途分类：

- `contracts/`：构建项目 Contracts，并为 Editor 准备 Entry 注册来源。
- `samples/`：运行 Headless 与 CrossPlatform Sample。
- `distribution/`：发行 Editor 附带的合包、源码构建合包与游戏绑定入口。
- `performance/`：启动 benchmark、trace 分析和 native profile。
- `maintenance/`：仓库代码量统计等维护工具。
- `docs/`：正式文档导航、链接校验、完整 Wiki 生成与回归测试。
- `ci/`：本地与 Actions 共用的 restore、format、build、test 入口。
- `release/`：聚合 NuGet、Editor/Sample 应用归档、独立消费和分发验收、产物索引与单独上传。

本地构建与测试见[开发验证](../docs/manual/development/build-and-test.md)，Release 见[引擎发布](../docs/manual/publishing/engine-release.md)，文档整理与 Wiki 生成见[文档维护](../docs/manual/development/documentation.md)。GitHub Release 由正式版本 tag 与主分支归属共同控制，手动 workflow_dispatch 仅构建候选。应用统一使用 CrossPlatform 发布矩阵，旧桌面 Sample 专属发布工具已退役；Editor 启动性能工具继续保留。
