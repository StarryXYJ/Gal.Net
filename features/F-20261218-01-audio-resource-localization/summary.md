# 音频资源本地化实现总结

## 实现内容

- 新增严格解析的项目级音频本地化 catalog，默认语言音频 ID 作为行身份，映射文化版本到已导入音频 ID。
- 开发项目加载、项目检查和安装内容加载校验映射文化、资源存在性和 `audio` 类型。默认语言变化后旧基础语言会得到明确诊断。
- 发行时将 catalog 保存为 `localization.pak` 中的 `audio-assets.json`。映射引用的音频自动纳入打包根资源。缺少该文档的旧包继续按空映射加载。
- Editor 增加音频本地化表格、资源/路径/语言搜索、单元格资源选择与清除、失效引用显示，以及按文化文件名后缀优先、目录文化其次的扫描预览。扫描应用只添加映射或填补空单元格，并拒绝应用默认语言已改变的旧预览。
- Avalonia 剧情音频 host 在每次新文件获取时按当前文化、父文化、项目默认文化和基础资源解析。视频材料化和正在播放的文件不受文化切换影响。
- 同步 `docs/spec/content/localization.md` 和 `docs/manual/editor/resources.md`。

## 验证

- `GalNet.Core.Tests`：160 项通过。
- `GalNet.Editor.Shared.Tests`：705 项通过。
- `GalNet.Editor.Tests`：411 项通过。
- `GalNet.Storage.FileSystem.Tests`：50 项通过。
- `GalNet.Presentation.Tests`：278 项通过。
- Integration 定向测试 `GameLocalizationLoadingTests` 与 `PackedDocumentTests`：25 项通过，包含非空音频映射的发行、安装和读取往返。
- `GalNet.Editor` 构建通过，0 错误。
- `git diff --check` 通过。

Editor 的音频表格单元格编辑与扫描补空目前复用已测试的 LocalizationAuthoringService/Content history 文件操作路径，但本 feature 尚未增加专门验证这两种交互撤销/重做与重扫保留手工值的服务级用例。

Integration 全量测试程序集可编译，但完整运行期间测试宿主因 `Error in GnuTLS initialization: Failed to acquire random data` 崩溃，中止前显示 296 项通过、3 项失败。此次新增的定向 Integration 测试稳定通过。未将全量运行结果标记为通过。

## 保留事项

开始工作前工作树中 `GameTestCase/Graph/groups/audio.rawgalgroup`、`weather.rawgalgroup`、`GameTestCase/settings.json` 及 Browser/iOS `packages.lock.json` 已存在用户改动，均已保留。
