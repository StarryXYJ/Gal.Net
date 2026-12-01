# VLC 3.0 与 MinGW 同步库链接

状态：candidate

在 Ubuntu 26.04 的 x86_64-w64-mingw32 工具链交叉编译 VLC 3.0.23 时，libvlccore 链接出现 WaitOnAddress、WakeByAddressAll/Single 未定义。工具链的 `libsynchronization.a` 提供这些导入；实验通过 `make LIBS=-lsynchronization` 越过 libvlccore 链接。该参数只在实验编译验证，尚未构成完整构建和运行验收。

不要修改项目源代码或绕过平台验证来消除错误；先确认工具链的导入库和目标版本。来源：[LibVLC 精简实验](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)，日志位于 output/vlc-custom-build/。
