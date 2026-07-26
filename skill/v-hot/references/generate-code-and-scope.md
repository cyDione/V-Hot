# Code and VContainer architecture

1. Inspect existing architecture files before changing them.
2. For a new project, call `vhot_setup_architecture`. Pass `confirm_overwrite=true` only when the user explicitly authorizes replacing existing files.
3. Implement in Domain, application logic, then view/scope order.
4. Prefer Plain C# domain code, constructor injection, UniTask for asynchronous Unity work, and MessagePipe or R3 for events.
5. Keep Hotfix assemblies free of `UnityEditor` APIs and keep AOT-to-Hotfix dependencies behind shared contracts.
6. Call `vhot_validate_architecture`.
7. Call official `recompile`, poll `recompile_status`, then inspect error logs.

Use official Pipeline file commands for ordinary project files; do not duplicate them in V-Hot.
