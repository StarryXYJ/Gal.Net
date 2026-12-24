# 实现阶段

## Phase 1 — 通用 catalog、校验与发行格式（verified）

将资源本地化 catalog、项目作者路径和 localization.pak 文档统一为 `resource-assets.json`。验证所有 ID 存在、同一映射资源类型一致，并将映射引用纳入打包根。不读取旧 `audio-assets.json`，新发行包要求通用文档。

证据：Core 160 项、Storage 50 项、Editor.Shared 705 项、Integration 的 GameLocalizationLoadingTests 与 PackedDocumentTests 25 项通过。

## Phase 2 — 资源加载解析（verified）

在 Avalonia 宿主的资源句柄和文件材料化入口解析逻辑 ID。图片、音频、视频及其他资源类型共用文化回退逻辑；已开始使用的 handle/lease 不被替换。

证据：Presentation 全量 280 项通过，覆盖通用资源句柄、文件租约和 Gallery 语言变体选择。

## Phase 3 — Editor 通用表格与扫描（verified）

将音频专用面板及服务迁移为资源本地化面板及服务。表格读取任意资源，单元格仅提供同类型候选；扫描按资源类型分组并保留只补空单元格、历史撤销/重做行为。

证据：Editor 413 项和 Editor.Shared 705 项通过；面板/AXAML 编译成功。

## Phase 4 — 文档、样例与回归（verified）

同步资源规范和 Editor 手册，更新项目测试样例与历史记录，并保留本地既有工作区变更。

证据：Localization/packed-document Integration 定向 25 项通过。旧音频 catalog、服务、面板和材质化器标识已从源码与项目样例移除。完整 Integration 测试尚未运行。
