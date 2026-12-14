# Git 构建元数据会改变契约二进制指纹（历史）

状态：历史证据。来源：F-20261021-03。

SourceRevisionId、InformationalVersion、SourceLink 及编译输入元数据会改变 DLL SHA256；曾有流程因此误将相同源码/注册实现视为不兼容。当前游戏内容和发布不以 DLL 哈希作为身份门禁，不需要通过稳定这些元数据来保住契约身份。不同版本是否能加载、Entry schema 与运行实现是否匹配，仍由实际加载和运行验证决定。

历史实验与修正见 feature 的 phase-contract-identity.md；不要将旧的 hash stabilization 规则用于当前游戏发布。
