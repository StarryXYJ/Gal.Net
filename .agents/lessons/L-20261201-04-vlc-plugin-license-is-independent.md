# VLC 插件许可不能由 FFmpeg 配置推断

状态：confirmed

Windows 精简 VLC 实验中 FFmpeg 配置未启用 GPL，但候选闭包额外包含的 `libmono_plugin.dll` 对应的 `mono.c` 明确使用 GPL v2 或以后版本，`libdeinterlace_plugin.dll` 引用的 `yadif.h` 及 `yadif_template.h` 也为 GPL；`codec/opus_header.c` 则使用带二进制再分发声明的 Xiph 许可。FFmpeg 的 configure 输出不能代表 VLC 每个插件及其静态依赖的许可。

准备分发前应核对每个实际打包插件的源文件、链接依赖、许可文本及对应源码和再链接义务，删除插件后仍需用目标媒体和音频输出实际验证；不得只凭 `--disable-gpl` 宣称整个闭包为 LGPL。来源：[LibVLC 档位实验](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)。
