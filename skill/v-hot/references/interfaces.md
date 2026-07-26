# Command interfaces

Use official Unity Pipeline commands for common operations:

- `package_list`, `package_add`, `package_status`, `package_resolve`
- `recompile`, `recompile_status`
- `run_tests`, `test_status`
- `get_console_logs`

Use these V-Hot domain commands:

- `vhot_configure_environment`
- `vhot_setup_architecture`
- `vhot_validate_architecture`
- `vhot_build_hybridclr`
- `vhot_build_yooasset`
- `vhot_job_status`

Long-running start commands return a queued result. Poll `vhot_job_status` and check both the outer Pipeline success value and the nested `result.success`.

When MCP tools are unavailable:

```powershell
scripts/invoke-unity-command.ps1 `
  -ProjectPath <unity-project> `
  -Command <command> `
  -ArgumentsJson '<json>'
```
