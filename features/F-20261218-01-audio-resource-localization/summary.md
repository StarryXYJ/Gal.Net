# 音频资源本地化实现总结

## 实现内容

- 新增严格解析的项目级音频本地化 catalog，默认语言音频 ID 作为行身份，映射文化版本到已导入音频 ID。
- 开发项目加载、项目检查和安装内容加载校验映射文化、资源存在性和 `audio` 类型。默认语言变化后旧基础语言会得到明确诊断。
- 发行时将 catalog 保存为 `localization.pak` 中的 `audio-assets.json`。映射引用的音频自动纳入打包根资源。缺少该文档的旧包继续按空映射加载。
- Editor 增加音频本地化表格、资源/路径/语言搜索、单元格资源选择与清除、失效引用显示，以及按文化文件名后缀优先、目录文化其次的扫描预览。扫描应用只添加映射或填补空单元格，并拒绝应用默认语言已改变的旧预览。
- Avalonia 剧情播放和音乐鉴赏预览按当前文化、父文化、项目默认文化和基础资源解析。Gallery 预载目录内声明的音频变体，通过语言切换后的路径解析选择版本；正在播放的文件不受切换影响。
- 同步 `docs/spec/content/localization.md` 和 `docs/manual/editor/resources.md`。

## 验证

- `GalNet.Core.Tests`：160 项通过。
- `GalNet.Editor.Shared.Tests`：705 项通过。
- `GalNet.Editor.Tests`：413 项通过。
- `GalNet.Storage.FileSystem.Tests`：50 项通过。
- `GalNet.Presentation.Tests`：279 项通过。
- Integration 定向测试 `GameLocalizationLoadingTests` 与 `PackedDocumentTests`：25 项通过，包含非空音频映射的发行、安装和读取往返。
- `GalNet.Editor` 构建通过，0 错误。
- `git diff --check` 通过。

新增 Editor 服务级用例验证单元格编辑撤销/重做，扫描只补空单元格且保留手动映射，并覆盖扫描写入的撤销/重做。Gallery 变体解析增加了双语言路径选择测试。

Integration 全量测试中，两个 Ursa 菜单用例最初因测试把菜单 Separator 当成 MenuItem 而失败，已改为按本地化标题定位菜单项，两个定向用例通过。修复后全量运行不再显示用例失败，但测试宿主在 `Error in GnuTLS initialization: Failed to acquire random data` 时崩溃，中止前 293 项通过。相邻的截图、调试和游戏手柄测试分别单独运行通过，尚未定位导致宿主崩溃的测试或原生资源组合。日志保存在 `output/integration-full-rerun.log`。

## 保留事项

开始工作前工作树中 `GameTestCase/Graph/groups/audio.rawgalgroup`、`weather.rawgalgroup`、`GameTestCase/settings.json` 及 Browser/iOS `packages.lock.json` 已存在用户改动，均已保留。
