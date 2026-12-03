# 稳定还原设计

NuGet locked restore 是依赖图不变的门禁；assets 缓存包含宿主路径，不能用锁文件本身隔离。常规模式默认启用 locked restore，本地明确传 `--force-evaluate` 或 `RestoreLockedMode=false` 才能更新锁文件；CI 仍默认锁定。现有 Benchmark 临时锁图与 AOT 专用还原路径按既有规则处理。保持命令行全局属性优先，避免破坏显式覆盖。

Desktop profile 的 `obj/publish/Desktop/<目标>/` 和 `bin/publish/Desktop/<目标>/` 根据 MSBuild 运行宿主增加目录层，锁文件名称仍由目标及模式决定。各项目继续使用自己的 bin/obj，其他构建路径不迁移；同宿主同目标的并发构建仍需串行。验证路径改变对项目引用、源生成器、严格契约身份、SDK restore/publish 和现有脚本的影响。
