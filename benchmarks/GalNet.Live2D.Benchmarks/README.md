# Live2D 性能基线

仅支持 Windows x64。基准使用本地准备的官方 Haru 模型和 Cubism Native 5-r.1 Core；模型与 DLL 不纳入仓库。运行前请遵守下载包中的许可条款。

在仓库根目录准备模型、项目契约和已安装的 GameTestCase，然后运行：

```powershell
python scripts/ci/live2d_demo.py
./scripts/contracts/build-project-contracts.ps1 -ContractsProject ./src/Samples/GalNet.Sample.Contracts/GalNet.Sample.Contracts.csproj -ProjectDirectory ./GameTestCase
dotnet run --project src/Editor/GalNet.Editor.Headless -- project export-directory GameTestCase --output output/live2d-benchmark-content
dotnet restore benchmarks/GalNet.Live2D.Benchmarks/GalNet.Live2D.Benchmarks.csproj --locked-mode -p:Configuration=Release
dotnet build benchmarks/GalNet.Live2D.Benchmarks/GalNet.Live2D.Benchmarks.csproj --no-restore -c Release --nologo -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project benchmarks/GalNet.Live2D.Benchmarks/GalNet.Live2D.Benchmarks.csproj -c Release --no-build --no-restore -- --verify
dotnet run --project benchmarks/GalNet.Live2D.Benchmarks/GalNet.Live2D.Benchmarks.csproj -c Release --no-build --no-restore -- --filter '*' --artifacts output/live2d-benchmark-baseline --exporters json markdown
```

导出目标应为新的空目录；若使用其他目录，通过环境变量 `GALNET_LIVE2D_CONTENT` 指向它。预检确认打包模型能显示非透明像素、交付 30 帧并清理。BenchmarkDotNet 会构建自己的子进程，报告保存在指定的 `output/` 目录；入口会对空结果、验证错误和失败报告返回非零退出码。

## 测量范围

- `ShowFirstVisibleFrame`：使用已安装游戏的 PAK、资源管理器和实际 presenter，新建模型并等待非透明帧。包含资源读取、校验、解压、模型加载和首帧拷贝；不含安装目录打开和后端初始化。测量前会预热，不是进程冷启动，也不测量 UI 线程阻塞或最终窗口合成。
- `DeliverThirtyFrames`：已加载模型的后端连续交付 30 帧所用时间除以 30，包含渲染、读回、线程调度与渲染循环的 20 ms 休眠；不含 presenter 的位图转换或画面合成。它是平均交付间隔，不是单帧 GPU 耗时或最高帧率。

两项均使用一个 512×512 Haru 模型。基准没有使用单线程分配统计，因为主要工作发生在其他线程。

## 本机基线（2026-12-24）

生产代码 `38babfcfe67c4d0c8a8b395cadc16d8083c628a7`，加本基准工程。Windows 11 24H2，Intel Core Ultra 7 265K，.NET SDK 10.0.401，.NET 10.0.12 x64，BenchmarkDotNet 0.15.8。机器有 NVIDIA GeForce RTX 5060 和 Intel Graphics，未确认 OpenGL 实际使用的显卡。每项一次 launch、三次 warmup、六次测量，不修改电源计划；文件缓存已预热。

| 项目 | 平均值 | 标准差 | 99.9% 置信区间半宽 |
| --- | ---: | ---: | ---: |
| 新建模型到首个可见帧 | 810.128 ms | 89.004 ms | 249.583 ms |
| 每帧交付间隔（30 帧平均） | 21.951 ms | 0.131 ms | 0.368 ms |

本次 PAK 为 36,033,112 字节，SHA-256 `1d39d95f9f078ab0cf6ca2151882c62e8a141daf00f3f66221e51eb5d3ae88da`；Core DLL SHA-256 `ba94f85875baa408d85e0deafc0e6c3dd5ba1792842f608738a127c35c7f157b`；处理后的模型 JSON SHA-256 `425a9d4f77cdcb1e80749a3d460dba28ee3be2d2646833e45b022268f0dcb3a5`。加载结果波动较大，适合作为本机对照，不代表所有机器的体验。
