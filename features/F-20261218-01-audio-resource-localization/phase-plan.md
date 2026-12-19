# 实现阶段

## Phase 1 — Catalog、校验与发行格式（verified）

实现 Core 数据结构与解析、I18n/catalog 作者文件验证、开发项目加载、localization.pak 编译/读取及资源引用校验。

退出条件：有效/无效 catalog、旧包兼容和导出往返测试通过，项目校验能报告坏引用。

证据：Core 160 项、Storage 50 项、Editor.Shared 705 项通过；Integration 的 GameLocalizationLoadingTests 与 PackedDocumentTests 共 25 项通过，覆盖非空 audio-assets 映射打包、安装加载与资源引用校验。

## Phase 2 — 播放解析（verified）

将当前文化、locale 父链、项目默认文化及基础资源 fallback 接入 Avalonia 音频材料化边界，保持其它消费者与播放中资源不变。

退出条件：验证选定资源 ID、租约释放、切换语言只影响后续加载。

证据：Presentation 279 项通过，覆盖剧情材料化解析和 Gallery 按当前文化切换已预载变体资源路径。

## Phase 3 — Editor 表格与扫描（verified）

提供音频映射编辑、资源筛选/选择、文件名和目录扫描预览，以及只补空单元格的应用操作，全部通过既有项目历史。

退出条件：真实控件映射编辑可撤销/重做，扫描冲突提示并且重扫不覆盖手工项。

证据：Editor 413 项通过，Editor.Shared 705 项通过；Editor 构建通过。新增服务测试覆盖单元格编辑撤销重做、扫描只补空格并保留手动映射，以及扫描变更的撤销重做。

## Phase 4 — 文档与完整回归（verified with environment limitation）

同步 content localization、Editor 使用手册及 feature 总结，运行跨层回归并核对原工作树改动仍保留。

退出条件：所有所需测试通过，已知缺口和失败证据记录于总结。

证据：内容规范、编辑器资源手册和本总结已同步。两个 Ursa 菜单测试修正后定向通过；Integration 本地化/打包定向测试 25 项通过。Integration 全量仍在 GnuTLS 随机数初始化时测试宿主崩溃，本次中止前 293 项通过且未报告用例失败。邻近的截图、调试和游戏手柄测试单独运行均通过，触发项仍未确定。工作树原有改动保留。
