# 阶段计划

## P1：锁定默认值与 Desktop 中间路径（in-progress）

测量现有锁图及配置，修改最少的 MSBuild 属性；覆盖 locked 拒绝依赖变化、显式解锁、Benchmark/AOT 例外、Windows/Linux 宿主路径与现有模板。不得覆盖并行 Android 锁文件。

普通还原默认锁定；本地显式 `--force-evaluate`、显式 `RestoreLockedMode=false`、Benchmark 临时锁和 AOT 原有显式配置保留。Windows 和 Ubuntu 各 3 项真实 CLI 测试通过，覆盖已存在锁图变更拒绝、显式更新、新项目首份锁文件与属性/路径；同目标 Windows/WSL 的 assets 分别包含各自宿主的 NuGet 路径。CI 已接入相同检查，macOS 运行结果待 CI 验证。

## P2：发行验证和文档（in-progress）

在可用宿主使用同一 RID 进行 locked restore/build，核对 contracts、运行与 Git 差异；验证 Android 正式路径不受影响。只有有完整证据才标记通过，其他情况单独记录。

Windows 和 Ubuntu 使用同一 `linux-x64` 锁图分别真实发布 Sample；Ubuntu 同宿主路径改动前后三份契约 SHA-256 相同，Headless 与 Sample 的 Core/Builtins 也一致。Windows `win-x64` 的 Sample 与 Editor 真实发布成功，Editor DefaultContracts 三份文件与其构建产物一致，Sample 三份契约与改动前相同。Windows 与 Ubuntu 构建的契约字节不同，不能据此声称跨宿主契约可互换。Linux 新产物在 WSLg 进入会话，既有自动退出脚本两次因 X11 BadWindow 未能完成退出验证，不能记为完整启动退出通过。Android 已检查 MSBuild 锁定属性和锁文件选择，实际 Android 构建由并行任务验证；macOS 未验。并行 Android 的 NoGameDebugging 锁文件差异未覆盖或提交。
