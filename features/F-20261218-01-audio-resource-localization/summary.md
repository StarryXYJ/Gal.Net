# 通用资源本地化实现总结

## 实现内容

- 通用 `ResourceAssetLocalizationCatalog` 以基础资源 ID 为身份记录语言变体，并按当前文化、父文化、项目默认文化回退，最终返回基础资源。
- 项目加载、项目检查和安装内容加载校验基础/变体资源存在、默认语言一致且资源类型相同。引用的变体纳入发行打包根。
- 项目路径与 localization.pak 文档统一为 `I18n/catalog/resource-assets.json` 和 `resource-assets.json`。发行包要求该文档，旧 `audio-assets.json` 不再读取。
- Editor 的通用资源本地化表格支持任意资源 ID、按资源类型限制候选，提供搜索、单元格编辑、扫描预览与只补空单元格应用，并复用项目撤销/重做。
- Avalonia 在资源句柄和文件材料化入口按语言解析逻辑 ID，覆盖图片、音频、视频等类型。新获取操作读取当前文化，已有句柄与播放租约保持原资源。
- 同步资源规范、Editor 手册和本 feature 设计/验证记录。

## 验证

- `GalNet.Core.Tests`：160 项通过。
- `GalNet.Editor.Shared.Tests`：705 项通过。
- `GalNet.Editor.Tests`：413 项通过。
- `LocalizationReferenceIndex` 的 Editor.Shared 目录测试与 `project.validate` 路径覆盖 catalog 的严格结构检查。
- `GalNet.Storage.FileSystem.Tests`：50 项通过。
- `GalNet.Presentation.Tests`：280 项通过，覆盖通用资源句柄及文件/Gallery 解析。
- Integration 定向测试 `GameLocalizationLoadingTests` 与 `PackedDocumentTests`：25 项通过，包含非空通用资源映射的发行、安装和读取往返。
- `GalNet.Editor` 构建通过，0 错误。
- `git diff --check` 通过。

## 完整回归限制

本轮未运行完整 Integration 全量集合。已运行 `GameLocalizationLoadingTests` 与 `PackedDocumentTests` 定向集合通过；Presentation 全量 280 项通过，其中若干依赖外部媒体/视频样本的用例按原测试配置跳过。

Editor 服务级用例验证单元格编辑撤销/重做，扫描只补空单元格且保留手动映射，并覆盖扫描写入的撤销/重做。Presentation 增加通用资源句柄语言选择测试。Resource catalog 测试覆盖同类型映射接受、跨类型拒绝和缺失资源拒绝。

## 保留事项

开始工作前工作树中 `GameTestCase/Graph/groups/audio.rawgalgroup`、`weather.rawgalgroup`、`GameTestCase/settings.json` 及 Browser/iOS `packages.lock.json` 已存在用户改动，均已保留。
