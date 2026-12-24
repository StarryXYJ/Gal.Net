# 设计

## 数据与加载

作者 catalog 保存逻辑资源 ID、文化代码到同类型变体资源 ID 的显式映射，路径为 `I18n/catalog/resource-assets.json`。catalog 加入开发项目加载、项目校验和 localization.pak 的独立 `resource-assets.json` 文档，不混入文本词典。发行包必须包含该文档，不读取旧 `audio-assets.json`。

默认文化资源 ID 是逻辑行身份及最终回退来源。映射中的其他文化 ID 必须指向同类型的已加载资源。加载后 `GameLocalizationContent` 暴露不可变目录。

## 运行时

Avalonia 宿主在 `IAssetManager` 和 `IAssetFileMaterializer` 入口按当前文化解析逻辑 ID，覆盖句柄资源及音频/视频文件资源。Gallery 资源解析器预载 catalog 中声明的全部变体，并在每次解析资源路径时根据当前文化选择租约。缓存和租约仍由现有 manager/materializer 所有。已创建的句柄和已开始的播放保持原资源，新获取操作读取当前文化。

## Editor

在现有本地化面板中提供通用资源表格。每行对应已导入的默认语言资源，各可用语言列只允许选择同类型资源。作者编辑通过 `LocalizationDocumentStore` 和 `LocalizationEditOperation` 写入 catalog，复用项目历史与保存语义。

扫描覆盖所有资源类型。文件名最后一个扩展名前的 `.<culture>` 为首选标记，locale 目录为次选标记；两种规则都以资源类型和规范化相对路径去除 locale 后的逻辑名分组。默认语言版本作为行锚点。匹配不唯一、重复或缺默认锚点时列出待处理诊断，不自动应用。应用只补充缺失行/空单元格，永不覆盖现存单元格。

## 验证

Core 测试 locale fallback 与同类型约束；Storage 测试 catalog 作者/打包读取与验证；Editor.Shared 测试严格 JSON；Editor 测试表格编辑撤销重做和跨资源类型扫描；Presentation 测试句柄和文件材料化按当前文化解析。
