# 国际化

Editor 的成员值本地化标记、作者索引、角色表/speaker、默认语言正文/分支编辑与复制身份、多语言表格、语言管理和 JSON 交换见 [Editor 游戏本地化基础](../editor/localization.md)。普通表单填写开发语言原文，内部保存稳定 key；修改保留译文与复核指纹，复制生成独立 key。游戏本地化面板支持语言增序、开发语言缺译预览、单语言模板/运行文本导出及导入预览；完整项目校验和构建检查包内默认语言及角色，未能分析的自定义范围明确报告不完整。

## 两条边界

编辑器 UI 与游戏文本使用不同的边界。

- 编辑器 UI 使用 `IEditorLocalizationService`。它通过 DynamicLocalization 从 `GalNet.Editor/Localization` 的嵌入 JSON 资源加载 `zh-CN`、`en-US`、`ja-JP`、`ko-KR`，切换语言时发布 `CurrentCulture` 与 `Item[]` 通知。
- Avalonia Sample UI 使用 `DynamicLocalization.Core` 2.1.2 与 Sample 自有的 Avalonia 12 绑定适配层，从 Sample 程序集 `Localization/` 的嵌入 JSON 加载 `en-US`、`zh-CN`、`ja-JP` 与 `ko-KR`；`{loc:Localize ...}` 绑定读取同一 culture service。该 Sample UI 来源与游戏包 `I18n/` 内容仍是不同边界。
- Runtime 不依赖 DynamicLocalization 或某种 JSON 结构。宿主向 `GameEngine` 提供 `ITextResolver`；内置 dialogue、NVL 和分支选项在展示前调用它。未提供时使用 `PassthroughTextResolver`，即把 key 原样返回。

内置 `content` 与分支选项文本从 raw 开始就是 key；编译和复合展开原样传递。缺省、null、空串或纯空白文本引用按空内容处理，加载时不要求对应译文，GameTextResolver 返回空字符串；已定义 key 的空字符串译文也保持有效。非空 key 缺少默认语言译文仍在加载时报告错误。`speaker` 是人物 ID，空值或纯空白表示无说话人。宿主把 `CharacterCatalog` 传给 `AddBuiltins`、`AddBuiltinImplementations` 或 `AddBuiltinDialogue`；catalog 记录唯一 `Id` 和非空 `DisplayNameKey`，内置对话先查人物再解析姓名 key，未知人物 ID 抛出内容错误。自定义参数如何本地化由 implement 决定。

## 编辑器 UI

Editor 的语言偏好保存在编辑器设置 `UiLocale`，与项目游戏语言 `TargetLocale` 分离。启动恢复偏好，默认 `zh-CN`；locale 先匹配四种支持值，再匹配同语言的支持值（如 `en-GB` 使用 `en-US`），无效或不支持的值回退 `zh-CN`。查询缺少当前语言文案时使用中文资源；所有资源均缺失则显示 `[key]`，不静默显示空白。格式化使用当前 UI culture，作者名称和路径作为参数传入，不作为格式字符串或翻译键。

Editor 的 `LocalizeExtension` 对静态 key 显式绑定 `CurrentCulture`，再读取服务；动态 key 同时绑定属性路径与 culture，嵌套路径使用 `Path`。程序创建窗口使用相同服务的绑定，并在关闭时释放。已有页面、历史、状态和错误随语言更新，保留未提交草稿；语言切换不改变作者文档、dirty 或项目历史位置。

展示边界使用 `EditorText` 保存 key 与参数，在显示时翻译。历史保留原始描述，通过显式的内置描述映射提供动态文案；未知扩展描述原样显示。Shared 的已识别操作错误使用 `EditorOperationException` 携带稳定 code、参数和原始诊断，由 Editor 映射到 `Error.<code>`；Shared 不依赖 UI 翻译框架。未知异常显示本地化失败提示及原始技术细节。作者内容、技术 ID、路径及原始日志不翻译。

当前覆盖启动/新建项目、项目和编辑器设置、关闭提示、Graph/Inspector、分支操作、项目文件面板/文本页、复制粘贴与删除反馈、历史、保存恢复状态和相关错误。四语资源保持相同的 key 集合；分支历史按目标名称、粘贴历史按节点数量、文件历史按路径动态格式化。Group 类型选择器/搜索、顶部操作、批量历史、剪贴板菜单与动态错误反馈已接入，统一变量面板、草稿错误和声明历史已接入；Entry 类型/条件/参数历史及过期/冲突错误已本地化，未知类型/参数的作者保留提示支持四语；普通复杂值表单的增删重排、缺省/null/default/草稿恢复已接入四语；Timeline Dock 状态、创建、帧和值输入提示、对象来源/存在性、属性树、轨道创建、画布操作、时间编辑、关键帧错误、场景对象候选/过期提示和选择对象/添加属性重载/右键取消重载、关键帧菜单/精确输入弹窗、内联值曲线、切线模式和单位已接入四语；其余专属表单随相应创作工作区阶段继续接入；游戏预览另行实现。四语资源的 key、非空文本、格式语法和占位符一致性，以及真实控件切换和数值保存由 Editor 测试验证。

## 键与稳定性

Sample UI 按 DynamicLocalization 官方 Avalonia JSON demo 绑定 `LocalizedString.Value`；这些对象自行监听 `CultureChanged` 和 `ProvidersChanged`，因此直接更改 culture 也会刷新已有绑定。Sample 在退出时释放缓存的 `LocalizedString` 订阅。`Avalonia.GameView.MarkupExtensions.LocalizeExtension` 与 `PlayerTextExtension` 共用宿主提供的 `PlayerTextExtension.Resolve` observable text 入口，以 Avalonia 12 的 `ReflectionBinding` 绑定其 `Value` 属性，不依赖 Sample 服务或 DynamicLocalization。前者支持 `Key`/`StringFormat`，未配置解析器时回退 key；后者供共享页面指定英文回退。Editor 的扩展仍保留动态 `Path` 和语言变化绑定逻辑。

共享 Settings 页依赖通用 `IPlayerSettingsService.Categories`，按类型化设置项显示宿主提供的分类，不依赖语言专用服务。Sample 的语言、文字速度、播放间隔/已读限制、音量/静音和显示偏好写入 session 的 `PlayerVariableService`，使用 `player.galnet.settings.*` 命名空间，位于 profile 的 `player-variables.json`，不进入游戏存档。快速/自动间隔均保存为整数毫秒，旧浮点秒偏好回退默认值而不迁移。成功初始化 session 后恢复偏好；正常关闭等待已排队的保存并重试待保存项，失败向调用者传播；清空玩家数据同时删除这些偏好。名称、说明、单位、禁用原因和错误 key 使用共享动态本地化适配，原因同时提供 tooltip 和行内说明。

`I18nKey` 是点分隔键的轻量封装。推荐使用稳定的 Group/Branch ID，而不是可变的显示名称：

```csharp
I18nKey.ForEntry(groupId, rawEntryId, "content");
I18nKey.ForBranchOption(branchId, optionIndex, "text");
```

条目 helper 接收 raw ID（字符串或整数），生成如 `group.group-1.entry.3.content` 的键；分支 helper 生成 `branch-1.option_0.text`。未来 Editor 在生成 key 时使用 raw 阶段的 ID；保存后的 key 不随位置重排或组合展开改变。编译前后的整数 `Entry.Id` 表示所在阶段的顺序位置，无需为本地化新增 source ID 属性。翻译文件加载与回退由宿主提供。

## 项目设置

默认模板选择 Contracts.Builtins 的 `DefaultProjectOptions`，在 `galnet.project` 配置 section 保存默认语言 `TargetLocale` 与可用语言 `AvailableLocales`；核心内容文档不规定这些字段。Sample 通过 GameContentLoadOptions 的选择委托将开发语言传给加载器，本地化加载器只接收文化代码。`I18nLocale` 内置常用的 `zh-CN`、`zh-TW`、`en-US`、`ja-JP`、`ko-KR` 值。项目构建递归复制 `I18n/`；新发行导出将人物表写入 game.pak、内置文本写入 localization.pak，使用独立文档容器，不进入普通资源 provider。

## 包内游戏文本加载

开发项目使用 `GameLocalizationLoader` 读取以下作者布局：

文本和人物文件整体保留在本体特殊内容中，不随剧情 PAK 拆分。安装内容只对已安装的 Group 检查剧情文本引用；未安装的可选剧情不要求加载正文。资源覆盖包按 priority/hash 统一排序，没有语言匹配条件；文本覆盖仍使用下述独立 JSON 来源规则。

```text
I18n/catalog/characters.json      人物 metadata 数组
I18n/<culture>/**/*.json          平铺或嵌套对象，叶值必须是字符串
```

人物记录如 `{"id":"guide","displayNameKey":"character.guide.name"}`。文本文件按规范化相对路径的 ordinal 顺序递归加载；catalog 与 External 子树不作为内置文本源，递归枚举不跟随 reparse point，根和 catalog 路径拒绝链接。`GameContent.Localization` 提供 catalog 和 JSON 来源描述，Core/Runtime 不引用 DynamicLocalization。

新 content v3 安装目录从 game.pak 的 characters.json 读取人物，从 localization.pak 的 `texts/<culture>.json` 读取内置文本。每种文化一个平铺字典，由作者多文件按上述 ordinal 次序合并，后文件同名 key 覆盖前文件，空串译文保留。语言条目仍独立，整个语言包为一个物理文件；当前读取仍保留整包缓冲，不承诺按语言流式加载。作者源文件与目录不改变，作者 I18n/External 不进入导出。

加载时验证默认语言包含所有人物姓名、编译后的内置 dialogue/NVL content 和 choice 文本 key，并拒绝未知 speaker ID。无效包内 JSON 或默认语言缺 key 拒绝内容加载；自定义 entry 参数不作本地化推断。构建器只编译/复制，此检查发生在内容加载时。

中立宿主的 `GameLocalizationContent.CreateResolver` 将各 JSON 来源转为独立的文本查询，`AvaloniaPlayerLocalization` 用薄 provider 适配 DynamicLocalization；同 culture 内后文件覆盖前文件，独有 key 保留。查询顺序为当前语言 → 父语言链 → 游戏默认语言及其父语言 → key。Avalonia 使用同一个 CultureService 配置 UI 与游戏 resolver，切换设置影响后续展示文本，不重新翻译已有剧情历史。Headless 使用游戏默认语言。嵌入 UI、包内文本与外部来源在同一 adapter 中按 culture 优先查询，替换游戏保留嵌入 UI 的内容。

## 外部文本覆盖

启动时从安装目录读取 `pak/I18n/<culture>.json`，从开发项目读取 `I18n/External/<culture>.json`。每种语言使用一个文件，子目录不参与外置覆盖。同语言的查找优先级从低到高依次为嵌入 UI、包内游戏、外置 JSON。损坏 JSON、非字符串叶值、无效 culture 或不可读取的外部文件记入 `GameContent.Localization.Diagnostics` 并跳过，Sample 输出诊断；外部树不跟随 reparse point。默认语言完整性只检查包内文本，不能靠外部文件补齐。

外部新增语言自动进入 Sample 设置语言列表，显示 culture 的本地名称。外部来源不会修改人物 metadata，也不进入资源 provider。宿主可通过 `AvaloniaPlayerLocalization.AttachGame(content, additionalSources)` 或中立 `CreateResolver` 的 `additional` 参数提供更高优先级的自定义 JSON 来源；其加载方式由宿主自行实现。修改文件后重新启动生效，不提供文件监听热更新。

导出与安装器保留空 I18n 目录，galpak ZIP 显式保存该空目录。复用相同安装时保留用户文件。不同/损坏包仍拒绝覆盖既有目录，因此不会删除翻译；没有新增覆盖更新协议。新 galpak 不包含外置翻译，安装器拒绝将 I18n 子文件作为 v4 归档载荷。

## 首次启动

Avalonia Sample 在载入游戏内容和玩家变量后、显示标题和创建 Engine 前运行 `SampleStartupService`。`player.galnet.startup.launchCount` 缺失、无效或为零时显示语言选择页；预选已保存的可用语言，否则游戏默认语言，再否则首个可用语言，不自动采用 OS 语言。候选语言来自实际加载的内嵌/包内/外部来源，并以本地语言名称显示。

语言选择页采用 MVVM：DI 注册的 `LanguageSelectionViewModel` 管理语言列表、当前选择、确认/取消命令及取消等待，View 仅初始化并使用编译绑定，窗口只协调显示与隐藏。首次选择在开始等待时从 `CultureService.AvailableCultures` 读取一次；设置页在 session attach（游戏来源加载完成后）更新语言列表。两者不订阅 provider 变化来动态刷新选项，运行时新增来源的列表刷新由二次开发宿主自行实现；UI 文案仍照常响应语言和 provider 变化。

确认后将所选 locale 与启动次数一起提交到 profile 的 `player-variables.json`，成功写盘才更新内存和 culture；每次成功启动加一，计数在 Int32 上限饱和。取消选择退出窗口；关闭窗口会取消等待；取消、内容加载失败或写盘失败不会提交启动次数。后续启动跳过选择页，恢复可用的已保存语言；已移除语言回退到游戏默认/首个可用语言。没有游戏目录的 bootstrap 启动不计数。

启动时玩家变量文件无法解析，Sample 使用系统语言显示模态选择：退出保留原文件，继续先将其重命名为同目录唯一的 `player-variables.json.corrupt-*.bak`，再以空玩家变量进入首次启动流程。存档槽和已读进度不受此操作影响；备份失败则停止启动，不覆盖原文件。

现有“清空游戏数据”会重置玩家变量并重启，因此下次再次显示首次选择。Sample 默认 profile 位于用户 `LocalApplicationData/GalNet/<project identity digest>/`，身份来自 game.pak 内的 projectId；与安装位置和 buildId 无关。开发目录无内容身份时使用绝对路径摘要，开发版可用 `--profile` 显式指定；用户主动共享 profile 时也会共享偏好。该流程只在 Sample 宿主实现，Headless 不显示首次选择页。设置切换不强制重启：UI 即时刷新，已显示的人物名、对话、选项和 NVL 历史保持原文，后续条目使用新语言。

资源语言变体使用显式的资源 ID catalog；文本仍由独立的 `ITextResolver` 处理。`AssetLocaleResolver` 保留为宿主选择的路径目录工具，不代表资源 i18n 的默认机制。

资源区域变体由项目级 `I18n/catalog/resource-assets.json` 显式映射。每项以基础资源 ID 为身份，`baseCulture` 记录基础版本语言，`variants` 保存其他文化到对应资源 ID 的映射。基础资源与变体必须存在且属于相同资源类型。安装包将该目录放入 `localization.pak` 的 `resource-assets.json`，并将映射引用的资源纳入打包根。运行时按当前文化、父文化、项目默认文化依次选择变体，最后回退基础资源。发行包必须包含该文档。

Editor 的“资源本地化”表格可以按资源 ID、路径和语言筛选并编辑单元格。扫描优先识别文件名中的 `.culture` 后缀，其次识别文化目录；默认语言版本作为行身份，并按资源类型分别分组。扫描预览会列出缺少默认版本或候选不唯一的文件组，应用只新增映射或填充空单元格。运行时按当前文化、父文化、项目默认文化解析，最后回退到基础资源；语言切换影响后续资源获取。

文化与来源覆盖算法由 `Runtime.I18n.GameTextResolver` 统一实现，仅接收 `LocalizedTextSource` 查询委托；Runtime 不依赖 DynamicLocalization 或 JSON 格式。GameHost 的文本源解析为字典，Storage 校验复用同一解析规则；Avalonia.GameHost 负责嵌入来源和 observable 文本适配。Headless 不依赖 DynamicLocalization，两个宿主消费同一 Runtime 查询规则。默认文化由加载器写入 GameLocalizationContent.DefaultCulture，查询不读取默认项目 DTO。

## 资源名称

任意资源可在 metadata 中保存可选 `displayNameKey`；编辑器显示与编辑项目开发语言文本，内部维护基于稳定资源身份的 key。资源 Inspector 与 i18n 的“资源名称”分类共享同一文本和项目历史；Group 名称引用来自 Graph 节点的作者 metadata，编译后随 group 资源保留。资源名称的引用索引包括未加入鉴赏的资源；内容加载检查包内开发语言名称，外置翻译不能补足缺失的作者名称。

鉴赏详情、卡片 tooltip 与音乐提示使用同一资源名称。Sample 将 `IPlayerLocalization` 注册为 `ITextResolver`，Gallery 通过该中立接口解析名称；名称不保存进独立鉴赏名字表。未解锁卡片不泄露真实名称。切换语言后重新进入鉴赏按当前语言解析；已显示的瞬时提示不重新翻译。
