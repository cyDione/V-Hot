---
name: v-hot
description: Orchestrate complete Unity hot-update delivery with VContainer, HybridCLR, YooAsset, UniTask, and the V-Hot Unity Pipeline extension. Use when Codex needs to analyze AOT/Hotfix boundaries, install framework dependencies, generate or validate architecture, run offline and Unity tests, or build HybridCLR DLL and YooAsset patch artifacts.
---

# V-Hot

Deliver Unity hot-update work in gated stages. Prefer the Unity MCP tools exposed in the current task. If they are unavailable, invoke the same Pipeline command through `scripts/invoke-unity-command.ps1`.

## Load only the current stage

- Read `references/analyze-and-contract.md` for requirements, MVP scope, or AOT/Hotfix architecture.
- Read `references/manage-dependencies.md` for UPM packages and HybridCLR installation.
- Read `references/generate-code-and-scope.md` for Plain C#, UniTask, messaging, or VContainer implementation.
- Read `references/run-offline-tests.md` for dotnet, EditMode, or PlayMode tests.
- Read `references/compile-and-build-package.md` for HybridCLR and YooAsset builds.
- Read `references/interfaces.md` before constructing a V-Hot command.
- Read `references/governance.md` when deciding whether a capability belongs in the Skill, V-Hot, or Unity Pipeline.
- Read `references/validation.md` before final acceptance.

## Enforce stage gates

1. Confirm the architecture contract before generating project code.
2. Wait for `package_status` and `recompile_status` before entering the next stage.
3. Poll long-running work with `vhot_job_status`; do not synchronously block the Unity Editor main thread.
4. After each Unity stage, call `get_console_logs` with `severity=error` and `limit=200`.
5. Require both the Pipeline envelope and the nested domain result to report success.
6. Stop on unresolved Error, Exception, or Assert entries and rerun only the failed stage.

Do not start a custom HTTP listener, read private editor settings, maintain a duplicate OpenAPI schema, or treat analysis-only work as a Unity command.
