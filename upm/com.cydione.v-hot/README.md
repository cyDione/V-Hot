# V-Hot

V-Hot 是 Unity Pipeline 的热更新工作流扩展，用于统一 VContainer 架构配置、HybridCLR 热更新构建、YooAsset 内容补丁构建与工程校验。

它的目的不是替代 VContainer、HybridCLR、YooAsset 或 UniTask，而是将这些框架的工程接入和交付步骤转换为可执行、可校验、可追踪的 Pipeline 命令。

## 主要能力

- 配置框架环境与 HybridCLR Installer；
- 生成并配置 AOT/Hotfix asmdef 和 VContainer/UniTask 架构模板；
- 校验程序集依赖边界、VContainer 生命周期及禁止使用的 Editor API；
- 构建 HybridCLR 热更新 DLL 和 AOT 补充元数据；
- 执行 YooAsset 增量补丁构建；
- 查询耗时任务的执行状态与结果。

## 安装

在 Unity Package Manager 中使用以下 Git URL：

```text
https://github.com/cyDione/V-Hot.git?path=/upm/com.cydione.v-hot#v0.1.0
```

## 环境要求

- Unity `6000.0` 或更高版本；
- `com.unity.pipeline` `0.4.0-exp.1`；
- UniTask `2.5.x+`；
- VContainer `1.15.x+`；
- HybridCLR `6.x+`；
- YooAsset `2.1.x` 或 `2.2.x+`。

除 Unity Pipeline 外，其余框架应根据目标项目的实际需求安装。

完整的项目介绍与 Codex Skill 安装方式请参阅[仓库根目录 README](../../README.md)。

本包基于 [Apache License 2.0](LICENSE.md) 开源。
