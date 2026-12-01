# FFmpeg 解码器配置不等于可播放

状态：candidate

Windows x64 的 VLC 3.0.23 实验载荷中，FFmpeg 4.4.5 配置输出包含 `av1` 解码器，但在禁用硬件解码的 LibVLC 回调探针播放合成 WebM/AV1/Opus 时，音频有数据、视频帧为零，日志提示平台不支持硬件 AV1 解码及 pixel format 失败；媒体进入 ended 也不能证明成功播放。当前实验未启用独立 AV1 软件解码库，具体替代方案尚未验证。

判断格式支持应对代表素材检查非零画面、音频及播放生命周期，不能只看 configure 的 decoder 列表或结束状态；软件和硬件路径应分别验收。来源：[LibVLC 档位实验](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)，实验源码和素材位于 output/vlc-expanded/。
