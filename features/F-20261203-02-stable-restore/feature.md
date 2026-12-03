# 稳定跨平台还原

状态：implementation

目标：参照 .NET/NuGet 的锁定还原和隔离中间输出做法，使常规构建不无意改写已跟踪锁图，并减少 Windows/WSL 在同一目标上的还原缓存冲突。依赖升级保留明确更新途径；不覆盖 Android 并行任务的锁文件。

范围：现有锁文件策略、桌面发布中间路径、相关测试和开发者说明。保留 Benchmark 和 AOT 的既有临时图；不迁移全部锁文件、不建立额外输出根目录、不改变支持的平台或包版本。

验收：普通 restore 不改动已有锁图；显式解锁允许维护；同一桌面目标的不同宿主不共用 assets 缓存；Windows/Linux 的真实 restore/build 与契约身份按实际证据验证，不把未覆盖模式标为完成。

参考：[NuGet 锁文件](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files)、[.NET 输出布局](https://learn.microsoft.com/en-us/dotnet/core/sdk/artifacts-output)、[既有还原图经验](../../.agents/lessons/L-20261029-16-source-build-restore-graphs.md)。
