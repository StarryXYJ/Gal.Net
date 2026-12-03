# WSL 的 APT 临时目录需要 Linux 权限语义

状态：confirmed

## 现象与根因

Ubuntu 24.04 的 `prepare-linux-media.py` 将 APT 索引工作目录放在 `/mnt/d/.../output/` 时，`apt-get update` 报临时文件 `fchmod` 的 Operation not permitted。该 Windows 挂载目录未提供 APT 所需的权限语义；系统自身的 APT 目录正常。

## 正确做法

提前确认工作目录支持 Linux 文件权限。仓库约定要求附加输出放入 `output/`；遇到该限制时应先向用户说明并取得许可，再决定是否使用 Ubuntu 文件系统的临时工作目录，保留结果和日志在约定位置。不要静默更改挂载或复制 APT 缓存绕过冲突。

## 范围和来源

WSL 下运行 Linux 私有媒体准备脚本；来源：[LibVLC 视频档位](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)。
