# Android 增量打包切换输入时可能复用旧载荷

状态：confirmed

## 现象与原因

同一 Android 构建目录依次发布不同 galpak 和 LibVLC 档位时，SDK 的增量目标按文件时间戳判断，较旧的新输入可能不触发 APK 和资源重建。构建期已选择扩展档，实际 APK 仍包含基础版库及上一份游戏包。

## 正确做法

使用正式发布入口刷新由 Android SDK 生成的游戏资源副本和中间 APK，再依次发布多个档位；对最终 APK 内游戏包与原生库分别核对哈希。也要检查无视频档没有 VLC、完整档回到官方库，不能只断言 MSBuild 选择结果。

## 范围和来源

Android APK 视频档位及绑定游戏包，见 [LibVLC feature](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)。该处理依赖当前 .NET Android SDK 的增量目标，升级 SDK 后应重新验证。
