# L-20261030-20-sample-release-contract-source

状态：历史证据；契约身份校验已于 2026-12-04 取消。

- 状态：confirmed
- 来源：features/F-20261029-05-cross-platform-applications/release-integration-20261030.md

## 现象与根因

新发行矩阵的带游戏包在严格契约校验处失败。Editor 的 DefaultContracts/GalNet.Project.Contracts.dll 来自 GalNet.Editor.DefaultContracts；CrossPlatform Sample 的同名程序集来自 GalNet.Sample.Contracts。Core/Builtins 一致不代表项目契约字节也一致。

## 当前做法

导出游戏时仍使用目标 Sample 的契约 DLL 作为 Entry 注册来源，不能以 Editor 默认项目契约替代目标 Sample 的作者注册。契约仅用于导出期间读取 schema；galpak 不记录 DLL 哈希，发布与合包不比较内容和 App 的契约身份。暂存源目录保留真实项目名：CLI 目前以源目录名作为导出 projectId，通用 game-source 名称会改变绑定身份。

## 验证

本地 Windows SelfContained/FrameworkDependent 原始发布均复现了默认项目契约与 Sample 项目契约 hash 不同；当时打包门禁拒绝该组合。该门禁已移除，历史结果不代表当前发行要求。适用于跨平台 Sample/其他宿主带内容发行。

历史补充：模式常量只能作用于玩家宿主/显式 GalNetPlayerAssembly，不能通过根 targets 改变 Core 等共享依赖的编译常量；此前这会触发契约哈希门禁。模式常量范围仍须保持隔离，旧的契约哈希门禁已经移除。
