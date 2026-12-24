# Steam 托管包不等于完整 SDK 发行载荷

状态：candidate

## 现象与证据

2026-12-24 检查 NuGet `Steamworks.NET` 2024.8.0 原始包，包含 netstandard2.1 托管程序集和平台特定托管程序集，没有 Steam 原生 API 二进制；该包说明针对 SDK 1.60，而 GitHub 最新 standalone release 2025.165.0 面向 SDK 1.65。Valve 的 API 文档要求随游戏提供对应原生库。

## 原因与正确做法

绑定及原生 Steam SDK 是不同交付物，绑定的 MIT 许可证不能自动证明 Valve 原生库的分发权限。选择版本时分别验证托管/原生文件、架构、依赖和实际许可证；不要仅凭 NuGet 引用或绑定许可宣称最终包完整或有权公开分发。保持版本和内容证据，并在正式目标环境验证原生加载。

适用范围：GalNet 及其他使用该绑定的 .NET 桌面发行。来源：[Steam 研究记录](../../features/F-20261224-01-steam-integration/p0-research.md)、[Valve API 概览](https://partner.steamgames.com/doc/sdk/api)。
