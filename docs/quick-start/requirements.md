# 环境要求

先确定你是“运行已有发行包”，还是“从仓库源码开发”。两条路径的依赖不同。

## 运行发行包

自包含桌面包只需要对应的操作系统和架构；完整解压并保留 `lib/`、`docs/` 和应用入口的相对位置。framework-dependent 包还需要安装匹配的 .NET 10 Runtime，但不需要 SDK。

## 从源码开发

仓库以 [`global.json`](../../global.json) 要求 .NET SDK `10.0.401` 或同一 `10.0.4xx` feature band 的更新补丁版本。首次还原需要访问 NuGet，Avalonia BuildServices 需要可写的用户缓存。

构建仓库自带的 GameTestCase 还需要 Python 3.11 或更新版本，用于首次下载并校验 Live2D Haru 示例模型。

从仓库根目录检查 SDK：

```powershell
dotnet --version
```

应显示 `10.0.401` 或更高的 `10.0.4xx` 补丁版本。第一次只想运行桌面 Sample 时，不需要先安装 Android、iOS 或 Browser workload。

## 什么时候需要额外工具链？

| 目标 | 额外前提 |
| --- | --- |
| Windows 原生音频 | Visual Studio C++ Build Tools、Windows SDK 和目标架构工具链 |
| Linux/macOS 原生后端 | 对应平台的原生库和工具链，见[后端接入](../manual/extensions/media-and-platform-backends.md) |
| Android/iOS/Browser | 对应 .NET workload、平台 SDK、原生依赖和签名配置；桌面成功不等于实机验收 |

下一步：[运行 Sample](run-sample.md)、[使用 Headless](headless.md) 或[首次源码构建](build-from-source.md)。平台边界见[平台支持与验证范围](../manual/sample/platform-support.md)。
