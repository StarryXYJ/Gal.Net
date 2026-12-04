# Linux 私有 VLC 插件路径须跨初始化保留

状态：confirmed

## 现象与根因

Linux 发行启动脚本在启动进程前设置 `VLC_PLUGIN_PATH`，而使用系统加载模式的 `LibVlcFactory` 没有显式 PluginDirectory。旧初始化代码将环境变量设为 null，清除了启动脚本指定的私有路径，可能让 LibVLC 找不到所选插件或使用系统插件。

## 正确做法

系统加载模式未显式指定插件目录时保留现有环境变量；显式指定目录时才覆盖。用真实宿主和插件载荷验证，独立原生探针设置环境变量成功不能证明托管初始化保留该变量。

## 范围和来源

Linux 私有 VLC 发行和使用系统加载模式的宿主；来源：[LibVLC 视频档位](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)。
