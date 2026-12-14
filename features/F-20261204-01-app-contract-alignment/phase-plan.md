# 阶段计划

## P1 基础契约加载（verified）
取消共享基础契约的字节和程序集版本相等门槛，以宿主共享类型加载项目契约。Windows .NET 10 Debug 的 ProjectSchemaContextTests 13 项通过，包含字节不同、版本不同的可加载契约、缺失依赖、无效入口和重复条目。此阶段没有证明任意不同版本的行为兼容。

## P2 App 契约驱动导出（in-progress）
处理 App 发布、契约获取、内容编译的顺序和会话快照，避免只删除哈希检查。桌面 Headless 已先发布应用再使用其契约导出，Windows Debug 针对性四项通过（含项目契约缺失和目标条目缺失）。GUI 接线已完成 Windows Debug 编译、面板/导出/取消测试，额外验证 App 契约字节不同仍按 App 导出；使用真实 SDK 发布一个独立小型测试 App 并合包通过（不代表真实游戏运行）；创建项目切换 App 时自动契约随之切换，手动指定仍优先，9 项创建项目测试通过。创建时直接选择 App 工程、已打开项目的持久同步、Android 顺序、预导出内容和真实 SDK 端到端尚未完成。

## P3 文档及提交（planned）
同步实际行为，记录未覆盖范围，按阶段提交。

## P2b 来源引用与回退（verified：Windows）

保存并解析显式 DLL、App 和默认来源，保留旧项目；缺失 App 契约给出提示并回退，显式 DLL 时跳过 App 契约检查。分别支持已发布 App、工程和模板映射，并处理项目 scope 生命周期与 Headless。针对同一 Windows 版本验证默认、App、显式覆盖、缺失回退、重新打开和实际导出。旧的复制同步方向被 2026-12-04 用户决定替代。

来源解析基础方法已覆盖显式 DLL 优先、缺失 App 时带提示回退和显式 DLL 缺失报错；Windows Debug 的 ProjectSchemaContextTests 16 项通过。此方法尚未接入项目创建或打开，工程/模板构建和用户界面提示仍待实现。

项目加载已可读取 `project-contract.json` 中的外部来源，不要求项目持有 DLL；无该文件的旧项目继续读取 Contracts。Windows Debug 18 项契约加载测试通过，覆盖外部引用和缺失 App 提示回退；创建入口尚不生成引用配置，提示尚未接入界面。

2026-12-04 用户修订已接入创建：显式 DLL 复制到 Contracts，默认和 App 使用 `project-contract.json` 记录来源。已发布 App、已构建的 csproj 或模板映射可解析；无可用 App 契约时 GUI 提示并使用默认。Windows Debug 契约/创建 27 项、GUI 创建及导出 10 项通过，Headless locked restore 通过；App 工程只定位已有 Debug 输出，尚未自动构建或验证源码变化。还需检查完整导出对显式 DLL 优先级、Android、已有内容与真实 App 工程端到端。

桌面完整导出已按显式 DLL 优先：GUI/Headless 使用显式契约编译并不因 App DLL 字节不同拒绝；未显式指定时沿用本次 App 契约。IL/R2R 发布若没有项目契约则使用默认契约并返回警告；针对性 Headless 4 项、GUI 创建与导出 11 项通过。跳过字节比较不证明自定义运行实现兼容，Android、AOT 缺失契约及已导出内容的兼容性仍待处理。

Headless 创建默认项目也改为引用工具自带契约，不复制 DLL；显式 --contracts 仍复制，Windows Debug 的创建回归 8 项通过。

Android 的打包路径不再将契约字节差异视为不兼容，仍检查运行所需 Core/Builtins 是有效程序集以及 APK 绑定内容；缺少单独项目契约不再单凭此项阻塞。5 项模拟测试通过，含不同字节继续和无效依赖失败；未运行真实 Android 构建或设备，无法据此宣称运行时实现兼容。

独立 compose 不再按 DLL 字节判定不兼容，仍检查发行文件完整性与必要程序集；Windows Debug DistributionComposeTests 87 项通过。已导出内容缺少作者语义，独立合包无法证明 App 具备所有运行实现。

AOT 发布目标允许无项目契约，仍要求唯一 Core/Builtins；MSBuild 探针验证两个输入成功、缺少 Builtins 失败，IL/AOT 模拟导出回退 2 项通过。未执行真实 Native AOT 发行或设备运行。

Headless `project create --app` 支持已发布 App、已构建工程与映射模板；`--contracts` 可直接指定 DLL，优先于 App，并只复制显式契约。2 项真实 CLI 测试通过，覆盖工程引用、缺失回退警告及显式优先。

外部调试启动不再按 App 与编辑器契约 DLL 哈希拒绝连接，保留编辑器会话内契约变化的重启检查；启动解析及异常进程 2 项、调试内容更新 2 项通过。真实 UI 调试会话未在本轮复验。

未指定来源且项目无本地契约 DLL 时直接使用默认；显式指定缺失 DLL 不回退，空 Contracts 目录也不阻止默认加载。3 项针对性测试通过。

最终 Windows 验证：GUI 创建/导出 12 项通过；真实 SDK 小型 App 发行合包 1 项通过；原始 GameTestCase 完整语义验证通过。实际 Android、Linux、Native AOT 及真实图形调试未复验；详见 summary。

## P2c 内容与发布不携带契约身份（implemented; verification not run）

按 2026-12-04 用户确认，galpak 不再输出 `contractFiles` 或把契约哈希纳入 `buildId`；旧 `contractFiles` 字段不提供读取兼容。合包、桌面/Android 发布和 Release 资产不再比较内容与应用契约身份，也不生成独立 Sample 契约 ZIP。IL/R2R DLL 留在 `lib/` 作为普通依赖；AOT 发布不带 sidecar，只有构建内容时临时导出 ILC 契约输入供 Editor 读取 Entry 注册。更新了 CI/Release 脚本、文档及 superseded lessons。静态 diff 检查通过；本轮未运行测试、构建或平台发布，因此未标记 verified。
