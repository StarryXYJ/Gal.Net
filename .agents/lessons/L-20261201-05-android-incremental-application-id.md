# Android 增量发布需核对 APK 内应用 ID

状态：confirmed

## 现象与根因

同一 Android 项目的 Release/RID 输出在已发布 `org.galnet.sample` 后，仅用命令行切换 `ApplicationId` 再发布，生成的 APK 文件名变为新 ID，但 APK 的 manifest 仍是旧 ID。设备安装因此报告签名不匹配并拒绝更新。经 `aapt dump badging` 和生成的 AndroidManifest.xml 核实，旧清单被增量构建复用。

## 正确做法

需要切换 ID 时先按项目约定处理共享默认构建产物的冲突，再重新构建；安装前用 `aapt dump badging` 核对 APK 实际包名，不能凭文件名认定隔离。不得卸载或覆盖已有应用以绕开签名错误。

## 范围和来源

适用于使用共享 Android bin/obj 并切换 ApplicationId 的发布验证。来源：[LibVLC 视频档位](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)。
