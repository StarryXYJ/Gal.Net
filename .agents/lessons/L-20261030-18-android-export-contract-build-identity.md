---
status: revised
date: 2026-12-04
feature: F-20261204-01-app-contract-alignment
---

# Android 内容导出使用目标契约注册

状态：当前规则已于 2026-12-04 修订；下方构建身份失败是旧流程的历史记录。

## 当前规则

Android GameTestCase 内容导出需加载目标 Android 工程生成的 `GalNet.Project.Contracts.dll`，以读取该 App 的 Entry 注册。CI 将该 DLL 及 Core/Builtins 依赖复制到临时作者项目；这些 DLL 不进入 galpak，也不与最终 APK 做身份或哈希比较。Native AOT APK 不携带契约 sidecar。

Android 锁图规则仍然有效：提交的锁文件包含双 ABI，先不带 RID 执行 locked restore；构建/发布时才指定目标 ABI。源码生成程序集若要用于读取目标 App 的注册，应从目标 Android 工程的同一次构建获取，而不是任意用旧 DLL 替代。

## 现象

Android ARM64 preview 先成功构建出三份运行时契约，却在 Headless CLI 导出临时 GameTestCase 时被严格契约加载拒绝：先是 `GalNet.Core` 程序集版本不同，统一版本后仍报告 `GalNet.Contracts.Builtins` 字节不同。

## 历史根因

内容导出会在工具自身加载的 Core/Contracts.Builtins 与项目 `Contracts/` 中的 DLL 之间执行严格字节校验。Android 发布使用 preview `Version` 和 `ContinuousIntegrationBuild=true`；Headless 默认构建没有这些属性。`Contracts.Builtins` 含源生成输入，因此即使程序集名称和版本相同，构建属性差异也会改变最终 DLL 字节。

## 历史处理方式

- 先以提交的锁图执行 Android `--locked-mode` restore；不要用单 ABI RID 覆盖该双 ABI restore 图。
- 构建 Android 契约后，使用相同的 preview `Version` 与 `ContinuousIntegrationBuild=true` 构建导出 Headless。
- 将刚构建的 Android Core、Contracts.Builtins、Project.Contracts 复制到临时作者项目，再由该 Headless 导出完整 galpak。
- 导出器返回的 `packagePath` 是唯一可信的 galpak 路径；不要依赖项目目录名推断文件名。

## 当前禁止做法

- 不要把契约哈希清单重新加入内容包或要求其匹配 APK；需要读取目标 Entry 注册时不要改用无关项目的 DLL。
- 不要用 `RestoreLockedMode=false`、`--force-evaluate` 或修改锁文件来绕过单 ABI preview 的 restore 失败。

## 发现与证据

`out/local-ci-preview-20261030/android-arm64-final8/android-publish.json`：SDK 10.0.401、locked restore、三份契约逐字节匹配、ARM64 Mono AOT 114 个程序集及 APK/ELF 16 KB 对齐全部通过。

