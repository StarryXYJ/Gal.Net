# 实现阶段

## Phase 1 — Catalog、校验与发行格式（verified）

实现 Core 数据结构与解析、I18n/catalog 作者文件验证、开发项目加载、localization.pak 编译/读取及资源引用校验。

退出条件：有效/无效 catalog、旧包兼容和导出往返测试通过，项目校验能报告坏引用。

证据：Core 160 项、Storage 50 项、Editor.Shared 705 项通过；Integration 的 GameLocalizationLoadingTests 与 PackedDocumentTests 共 25 项通过，覆盖非空 audio-assets 映射打包、安装加载与资源引用校验。

## Phase 2 — 播放解析（verified）

将当前文化、locale 父链、项目默认文化及基础资源 fallback 接入 Avalonia 音频材料化边界，保持其它消费者与播放中资源不变。

退出条件：验证选定资源 ID、租约释放、切换语言只影响后续加载。

证据：Presentation 278 项通过，包含 LocalizedAudioFileMaterializer 的语言解析测试。

## Phase 3 — Editor 表格与扫描（实现完成，部分验证）

提供音频映射编辑、资源筛选/选择、文件名和目录扫描预览，以及只补空单元格的应用操作，全部通过既有项目历史。

退出条件：真实控件映射编辑可撤销/重做，扫描冲突提示并且重扫不覆盖手工项。

证据：Editor 411 项通过，Editor.Shared 705 项通过；Editor 构建通过。新增 UI 通过项目级本地化 catalog 的既有可逆文件操作与 Content history 提交。文件名识别有定向测试；单元格编辑撤销/重做及扫描补空保留手工值尚无独立服务级自动化用例。

## Phase 4 — 文档与完整回归（verified with environment limitation）

同步 content localization、Editor 使用手册及 feature 总结，运行跨层回归并核对原工作树改动仍保留。

退出条件：所有所需测试通过，已知缺口和失败证据记录于总结。

证据：内容规范、编辑器资源手册和本总结已同步。跨层目标测试通过。Integration 全量运行在 GnuTLS 初始化时测试宿主崩溃，中止前 296 项通过、3 项失败；失败与本次目标定向测试无关，详见 summary.md。工作树原有改动保留。
