# 音乐鉴赏也依赖 LibVLC

状态：superseded（音乐鉴赏已迁移至 miniaudio；本记录保留迁移前的回归证据）

迁移前，GalNet 默认剧情音频由 miniaudio 解码，但 `GalleryMediaService` 的音乐鉴赏播放和时长探测使用 LibVLC，因此不能直接移除 LibVLC 中音乐鉴赏使用的解码器。

Windows x64 自编译 LibVLC 实验仅保留 H.264/AAC 时，`MusicGalleryRetainsEachTrackPositionAndCanStartBySeeking` 两项因 MP3 时长为 0 失败；同一测试二进制替换回完整 LibVLC 后两项通过。视频鉴赏测试通过不能覆盖音乐鉴赏。来源 [feature 实验记录](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)，测试 TRX 分别为 output/vlc-custom-build/test-results/music-gallery.trx 和 music-baseline.trx。

现已改为宿主提供的 miniaudio 预览后端；精简发布前仍须覆盖音乐鉴赏的素材格式、时长探测、播放及跳转，不得静默移除原有支持。
