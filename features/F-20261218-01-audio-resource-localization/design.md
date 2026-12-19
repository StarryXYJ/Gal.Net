# 设计

## 数据与加载

作者 catalog 保存逻辑音频资源 ID、文化代码到变体资源 ID 的显式映射，路径为 `I18n/catalog/audio-assets.json`。catalog 加入开发项目加载、项目校验和 localization.pak 的独立 `audio-assets.json` 文档，不混入文本词典。旧包缺少该文档时视为空映射。

默认文化资源 ID 是逻辑行身份及最终回退来源。映射中的其他文化 ID 必须指向同一资源类型 `audio` 的已加载资源。加载后 `GameLocalizationContent` 暴露不可变目录。

## 运行时

Avalonia 宿主在剧情音频 host 使用的 `IAssetFileMaterializer` 外包一层轻量解析器。解析器读取 `CultureService.CurrentCulture`，把逻辑 ID 映射为当前文化或父文化、项目默认文化或默认资源 ID，再委托原 materializer。Gallery 资源解析器预载 catalog 中声明的音频变体，并在每次解析 Gallery 资源路径时根据当前文化选择租约；视频继续使用原 materializer。缓存和租约由现有 materializer 所有。

## Editor

在现有本地化面板中提供独立音频资源表格。每行对应已导入的默认语言音频资源，各可用语言列选择音频资源。作者编辑通过 `LocalizationDocumentStore` 和 `LocalizationEditOperation` 写入 catalog，复用项目历史与保存语义。

扫描仅处理音频资源路径。文件名最后一个扩展名前的 `.<culture>` 为首选标记，locale 目录为次选标记；两种规则都以规范化相对路径去除 locale 后的逻辑名分组。默认语言版本作为行锚点。匹配不唯一、重复或缺默认锚点时列出待处理诊断，不自动应用。应用只补充缺失行/空单元格，永不覆盖现存单元格。

## 验证

Core 测试 locale fallback；Storage 测试 catalog 作者/打包读取与验证；Editor.Shared 测试严格 JSON；Editor 测试表格编辑撤销重做和扫描补空行为；Presentation 测试剧情材料化与 Gallery 路径使用变体并在切换文化后仅影响后续播放。
