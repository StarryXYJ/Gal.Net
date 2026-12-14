# ReadyToRun 与严格契约字节身份（历史）

状态：历史规则，已由 2026-12-04 发布边界决定取代。

旧发布流程曾因契约 DLL 使用严格二进制身份而排除 Core、Contracts.Builtins 和 Project.Contracts 的 R2R 转换，并要求发布字节与输入相同。R2R 确实会改变程序集字节；当前游戏发布不再把字节相等当作契约身份要求，IL/R2R 契约 DLL 与其他托管依赖一起发布和转换。不要恢复契约专属的 R2R 排除项或身份门禁。

WindowsReadyToRun 配置的 RID restore 隔离 bin/obj/lock 仍然有效，见 L-20261025-02。历史实验见 features/F-20261025-01-cpu-startup-benchmark/runtime-profile.md。
