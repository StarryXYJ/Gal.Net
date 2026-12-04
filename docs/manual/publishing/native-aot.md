# NativeAOT 发布与扩展契约

## AOT 当前状态

Editor 仅发布 R2R。CrossPlatform Player 已在 Windows x64 的一次试编译中通过将最终 ILLink/ILC 警告视为错误的 NativeAOT 链接，并完成基础档 VLC 测试内容的窗口启动和日志初探；该试编译包含工作区中其他尚未提交的 AOT 准备改动，完整功能与正式发行流程尚未验收。`-SampleMode Aot/Both` 仍会明确失败，不回退为 R2R。可复现试编译：

```powershell
# 旧 Sample 的专属 AOT 探针已退役；当前 CrossPlatform 尚未完成桌面 NativeAOT 验收。
```

该诊断构建最终 ILLink/ILC 警告按错误处理。Player 使用仅排除未使用的 EnumSelector、Ursa NumericUpDown 和 RangeSlider 模板的 Ursa 主题索引；调整 Ursa 版本时需检查主题资源及 AOT 链接。Headless 的 AOT 自检仍见下文，不能据此宣称完整桌面玩家已支持。

Windows x64 的 GameTestCase 基础视频档测试已通过 NativeAOT 发布和基础视频格式检查；解压后启动观察到窗口、14 个立绘与 22 个特效资源预加载。此次使用独立构建中间目录避免并发构建冲突，CLI 使用原生编译输入中的契约 DLL 读取 Entry 注册并导出内容；这些 DLL 不作为 AOT 发布包的 sidecar，也不写入内容身份清单。截图、完整剧情、视频实际播放、存读档和正常退出尚未在该包验收；不能据此宣称正式发行已完成。

NativeAOT 是可执行宿主的发布选项，不需要独立 AOT 项目。当前复用 `GalNet.Sample.Headless` 验证引擎后端；普通构建仍使用 JIT。SDK 在 NativeAOT 发布时默认关闭反射 JSON。

## 发布与自检

安装目标平台 NativeAOT 工具链后运行：

```powershell
./scripts/test-native-aot.ps1 -RuntimeIdentifier win-x64
```

脚本用标准 `-p:PublishAot=true` 发布现有 Headless Sample，在 `.galnet/native-aot-acceptance/<rid>` 隔离恢复和编译产物，然后执行 `--aot-self-test --expect-aot`。单独发布的核心命令为：

```powershell
dotnet publish src/Samples/GalNet.Sample.Headless/GalNet.Sample.Headless.csproj -c Release -r win-x64 -p:PublishAot=true
```

仓库默认锁定依赖；RID 和 AOT 编译器会改变恢复图。日常验收优先使用脚本，它将该恢复图与普通开发的 lock 文件隔离。源码生成器是运行在编译器里的 netstandard 工具，其项目显式忽略玩家的 AOT、SelfContained 和 RID 属性。

成功输出 `AOT_ACCEPTANCE_OK dynamicCode=False reflectionJson=False`。自检覆盖 Graph/编译后 Group 加载、剧情推进、NCalc 解释求值、自定义状态恢复、内置指令和状态、生成字段 codec/递归 schema、配置、资源 metadata/未知字段、PAK acquire、文件存档、玩家变量与已读进度。脚本将最终链接的 ILLink/ILC 警告视为错误；库源码分析仍可能报告未进入玩家闭包的作者工具或显式反射回退路径。

## 自定义 DTO 的 JSON 元数据

现有 `GalNet.SchemaGenerator` 继续生成字段读写、默认值和 schema。复杂 DTO 的 JSON 元数据使用 .NET 的 `System.Text.Json` 源生成器；两个生成器职责不同。请在真实源文件中声明 context，不能期待一个生成器消费另一个生成器在同一轮产生的类型声明。

```csharp
[assembly: FieldSchemaJsonContext(typeof(ProjectJsonContext))]

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ProjectOptions))]
[JsonSerializable(typeof(ProjectSettings))]
[JsonSerializable(typeof(ProjectState[]))]
[JsonSerializable(typeof(ProjectMeta))]
internal partial class ProjectJsonContext : JsonSerializerContext;
```

根类型要包含运行时需要的 DTO 和状态数组；嵌套类型由 JSON 生成器跟踪。枚举采用实际 wire 约定，字段上的 converter 继续生效。程序集标记让字段生成器将 resolver 注入 `ValueDescriptor`，同时生成 CLR/JSON 成员身份和延迟子 schema 委托；递归类型不会在 schema 初始化时无限展开。手写描述可通过 `jsonOptions`、`WithMember` 和 `WithSchemaProvider` 显式提供相同信息。

扩展边界分别注册元数据：

```csharp
var stateOptions = JsonMetadata.CreateOptions(GameState.JsonOptions, ProjectJsonContext.Default);
var stateInfo = JsonMetadata.GetTypeInfo<ProjectState[]>(stateOptions);
states.Register<ProjectState>("project.state", item => item.Id, jsonTypeInfo: stateInfo);
// IPrimitiveModule 内也可用 registry.State(stateInfo, "project.state", item => item.Id)。

var section = new ConfigurationSection<ProjectSettings>("project.settings",
    ProjectSettings.Schema, jsonResolver: ProjectJsonContext.Default);

resources.Add<ProjectMeta>("project.data", ProjectJsonContext.Default, ".custom");
```

资源 DTO 需要公开无参构造函数；目录通过泛型工厂创建默认实例。`GameState.JsonOptions` 是冻结的存档设置，扩展应在其副本上组合 resolver，保持命名、未知字段拒绝和枚举约定一致。通用编码使用 `JsonCodec` 或接收 `JsonTypeInfo` 的框架重载；反射关闭且缺少元数据时明确报错。普通桌面 JIT 保留反射兼容入口。

结构表单为数组或字典新增自定义标量结构体时需要可静态调用的初始值工厂。生成字段 schema 时，可公开无参构造的非泛型结构体会获得工厂；手写描述或其他自定义结构体可在集合或元素的 `ValueDescriptor` 上调用 `WithInitialValueFactory(() => new MyValue())`。工厂应保持该类型原有的无参构造语义，并配合 JSON 源生成元数据。未配置工厂时，普通反射模式沿用原有动态创建；关闭反射的发布会明确报告缺少工厂。

## 验收边界

共享玩家本地化通过 `PlayerTextSource.Create(resolve, value, read)` 注册类型化来源：`resolve` 按 key 返回可通知属性变化的对象，`value` 是用于编译绑定的属性表达式，`read` 同步读取同一属性。宿主设置 `PlayerTextExtension.Source` 并在释放时恢复前一个来源；旧 `PlayerTextExtension.Resolve` 已移除，使用该入口的自定义宿主需要迁移。默认宿主仍使用 DynamicLocalization，GameView 不引用该库。类型化绑定本身不代表完整桌面 NativeAOT 已通过。

Sample 共享 UI 已完成一轮 AOT 准备：输入配置使用源生成 JSON 元数据，数值约束和共享表单 JSON 操作使用显式元数据，GamePage 内容绑定使用类型化 CompiledBinding；内置视觉效果按项目 shader 资源显式创建，不扫描程序集发现工厂。输入配置采用当前 wire 格式。这些改进不等于桌面或 iOS Sample 已支持 NativeAOT，也尚无量化性能或包体收益数据。

可独立验证这部分在 JSON 反射关闭时的行为：

```powershell
dotnet test test/GalNet.Presentation.Tests/GalNet.Presentation.Tests.csproj -c Release `
  --artifacts-path out/sample-aot-tests `
  -p:JsonSerializerIsReflectionEnabledByDefault=false `
  --filter FullyQualifiedName~SampleAotPreparationTests
```

上述筛选测试不代替普通完整回归；普通测试使用默认反射设置。桌面 NativeAOT 仍需针对 CrossPlatform 建立并通过严格最终链接验证，不压制 ILLink/ILC 警告；本轮实现及具体剩余阻塞见 [Sample AOT 准备记录](../../../features/F-20261027-04-tagged-release/sample-aot-preparation-20261028.md)。iOS 还需选择对应 .NET/Avalonia 发布路线，并在 Mac/Xcode 和真机上验证。

本地已验证 Windows x64 NativeAOT 的 Headless 引擎闭包；CI 配置覆盖 Windows/Linux。测试工程本身是否支持 NativeAOT 取决于 test runner，普通 `dotnet test` 不等于运行了 NativeAOT。

自检不验证 Avalonia/Skia 图形、LibVLC 视频、原生音频设备、动态加载项目程序集或 Editor/CLI 作者编译器。NativeAOT 玩家应在组合根静态引用项目契约。其他桌面 RID、Android/iOS 打包、系统媒体和移动端实机仍需在对应环境验证，不能由桌面自检推导已经支持。
