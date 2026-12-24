# P0 Steam 接入调查

调查日期：2026-12-24。以下是公开资料与仓库静态检查结果；没有初始化真实 Steam SDK，也没有验证最终发行权限或成就解锁。

## C# 绑定候选

首选调查对象是 [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET)，而非已经确定采用的依赖：其仓库许可为 MIT，许可文本要求随复制或大部分使用保留版权及许可声明；这是绑定的许可，不能推导 Valve 原生 SDK 的许可。GitHub API 显示截至调查日，最新 release 为 [2025.165.0](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2025.165.0)，说明其针对 Steamworks SDK 1.65，并提供非 Unity 的 standalone 压缩包。

直接检查 [NuGet 版本索引](https://api.nuget.org/v3-flatcontainer/steamworks.net/index.json)及 `Steamworks.NET` 2024.8.0 nupkg：该源公开的最高版本为 2024.8.0，包说明使用 SDK 1.60；包内有 netstandard2.1 的托管程序集及平台特定托管程序集，没有原生 Steam API 二进制。这不是最新 GitHub release；不能假设 NuGet 自动提供对应版本的原生库，亦不能把 MIT 许可套用于 Valve 文件。未下载或引入任何 SDK 到仓库。

Valve 的 [SDK 页面](https://partner.steamgames.com/doc/sdk)将 `redistributable_bin` 描述为 Steamworks API 可再分发二进制；[API 概览](https://partner.steamgames.com/doc/sdk/api)要求随游戏提供对应原生库。仅凭这些公开页面尚不能判定 GalNet 作为引擎发行方能否在自己的公开模板或运行包中预分发这些文件；需要核对实际 SDK 协议和使用者/发行者的授权关系。不能在权限未确认时把 SDK 文件纳入仓库或公开发行物。另需选择并固定可复现的绑定版本和获得原生库的受许可来源。

## 启动与回调

Valve 文档要求成功执行 `SteamAPI_Init` 后才能使用接口；`SteamAPI_RunCallbacks` 应经常调用，建议至少每秒一次，回调在调用该函数的线程执行，退出时调用 `SteamAPI_Shutdown`。开发用 `steam_appid.txt` 可提供 App ID，但官方说明不应随正式构建分发。[Steamworks.NET 安装说明](https://steamworks.github.io/installation/)建议在初始化渲染器之前调用 `SteamAPI.Init()`；这是一条集成指引，尚未在本项目中实测违反它的实际影响。

当前桌面入口的 `Program.Main` 在 `StartWithClassicDesktopLifetime` 前只确定内容目录与 profile；配置需要后续内容加载。设计中原先建议在配置读取后初始化，与绑定的早期初始化指引存在时序风险。需先验证如何在建立渲染器前可靠取得必要的 App ID 和启用信息，并与最终游戏内容配置一致；开发内容、发行游戏、调试启动以及多次 scope 重建需分别考虑。不能直接宣称后加载时初始化满足 Overlay 要求。

Valve 将 `SteamAPI_RestartAppIfNecessary` 描述为可选但推荐，调用为 true 时要求尽快退出并由 Steam 重启进程；其是否启用涉及现有“Steam 不可用仍继续游戏”行为，不能默认强制重启。独立设计并验证正式启动策略。

## 成就提交

据 [ISteamUserStats 文档](https://partner.steamgames.com/doc/api/ISteamUserStats)，`SetAchievement` 修改本地状态，`StoreStats` 用于提交和触发 Overlay 通知；它可能限频，文档建议普通调用间隔以分钟计，但成就解锁后可尽快调用。不能将每次调用立即返回 `true` 等同于持久化完成；应按具体回调结果区分请求与确认，并合并或退避重试。文档中 `RequestCurrentStats` 标为 deprecated，并同时保留旧的先请求再等待说明；具体所选绑定和 SDK 版本的初始状态语义须验证，不机械照搬旧说明。

已识别账号的持久化重试需要在 SDK 可观察结果、账号切换、成功回调关联、限频、磁盘失败及进程退出之间保持一致；真实离线/服务端行为还没有验证。用户确认账号完全不可识别时不补发，只记录诊断。

## 仓库接线检查

- `DefaultProjectConfiguration.Schema` 明确列出已选 section；新增 Steam section 需要同时检查 Editor、CLI 和目标应用契约来源，而不是只新增 DTO。
- 应用模板 `Directory.Build.props` 已为调试条件引用选择不同锁文件；Steam 条件依赖需要规划并验证锁图组合。
- `GameDistributionComposer` 在准备内容前验证运行包清单的版本、路径、哈希及未声明文件；后续可在现有严格验证边界增加明确的能力声明及内容匹配，而不是仅查文件名。
- 当前 compose 只支持 `win-x64`/`linux-x64`；源码完整导出与预构建合包需分别验证，不能由单一路径的成功推导另一条路径可用。

## 尚未关闭的 P0 项

1. 确认 Valve 原生 SDK 对 GalNet 发行、模板和游戏开发者的许可边界及可复现来源，最终选定绑定版本。
2. 验证渲染器前启动路径、App ID 来源及发布配置一致性，确定是否支持/启用 Steam 重启。
3. 核对与绑定版本匹配的账号、统计和回调语义；真实 Steam 账号和两平台环境仍需实际验收。
