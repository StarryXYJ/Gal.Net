# 音乐鉴赏也依赖 LibVLC

状态：confirmed

GalNet 默认剧情音频由 miniaudio 解码，但 `GalleryMediaService` 的音乐鉴赏播放和时长探测使用 LibVLC，不可据此认为 LibVLC 中所有独立音频解码器都可删除。

Windows x64 自编译 LibVLC 实验仅保留 H.264/AAC 时，`MusicGalleryRetainsEachTrackPositionAndCanStartBySeeking` 两项因 MP3 时长为 0 失败；同一测试二进制替换回完整 LibVLC 后两项通过。视频鉴赏测试通过不能覆盖音乐鉴赏。来源 [feature 实验记录](../../features/F-20261201-01-libvlc-profiles/phase-plan.md)，测试 TRX 分别为 output/vlc-custom-build/test-results/music-gallery.trx 和 music-baseline.trx。

精简发布前必须覆盖音乐鉴赏的素材格式、时长探测、播放及跳转；若改用其他后端，应先设计并验证行为，不得静默移除原有支持。
