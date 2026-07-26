# V-Hot

V-Hot 是一套面向 **Unity 6** 热更新项目的自动化交付工具。它通过官方 Unity Pipeline 串联 **VContainer、HybridCLR、YooAsset 与 UniTask**，并由配套的 Codex Skill 编排从架构设计到补丁构建的完整过程。

## 项目目的

Unity 热更新工程往往需要同时处理依赖安装、AOT/Hotfix 程序集边界、依赖注入生命周期、热更新 DLL、AOT 补充元数据和资源补丁。V-Hot 将这些相互依赖的步骤收敛为一条可执行、可校验、可追踪的交付流程：

```text
需求与架构契约 → 依赖与代码 → 测试 → HybridCLR 构建 → YooAsset 补丁 → 验收
```

V-Hot 不是新的热更新运行时，也不会重新实现 VContainer、HybridCLR 或 YooAsset。它专注于这些框架之间的工程化集成、流程编排和交付验证。

## 核心能力

- 生成 AOT、Hotfix、Shared 程序集和 VContainer Scope 基础架构；
- 配置 UniTask 集成与 HybridCLR 本地环境；
- 校验程序集引用、依赖注入生命周期和运行时代码边界；
- 构建并分发 HybridCLR 热更新 DLL 与 AOT 元数据；
- 执行 YooAsset 增量补丁构建并收集 Manifest、Hash 和构建报告；
- 通过异步任务状态追踪耗时操作，避免阻塞 Unity Editor 主线程。

## 工作方式

V-Hot 采用三层协作结构：

1. `skill/v-hot`：Codex Skill，负责需求分析、阶段编排、门禁和失败恢复；
2. Unity CLI / Unity Pipeline：负责包管理、重新编译、测试、Console 和 Player Build 等通用能力；
3. `upm/com.cydione.v-hot`：Unity UPM 包，只提供 VContainer、HybridCLR 和 YooAsset 相关领域扩展。

仓库中的 `tools` 目录提供 Skill 本地安装和仓库静态校验脚本。UPM、Skill 与工具彼此独立，不依赖父目录结构运行。

## 兼容性

- Unity `6000.0+`；
- Unity Pipeline `com.unity.pipeline` `0.4.0-exp.1`；
- UniTask `2.5.x+`；
- VContainer `1.15.x+`；
- HybridCLR `6.x+`；
- YooAsset `2.1.x` 或 `2.2.x+`；
- 可选消息方案：MessagePipe `1.8.x+` 或 R3 `1.x+`。

除 Unity Pipeline 外，其余框架应根据目标 Unity 项目的实际需求安装。

## 快速开始

在 Unity Package Manager 中选择 **Install package from Git URL**，安装 V-Hot UPM：

```text
https://github.com/cyDione/V-Hot.git?path=/upm/com.cydione.v-hot#v0.1.0
```

随后让 Codex 从仓库 `cyDione/V-Hot` 的 `skill/v-hot` 路径安装 `v0.1.0`。本地开发也可以运行：

```powershell
.\tools\install-v-hot-skill.ps1
```

安装后，即可在 Codex 中使用 `$v-hot` 编排 Unity 热更新交付任务。

## 许可证

本项目基于 [Apache License 2.0](LICENSE) 开源。
