# Offline and Unity tests

## Plain C#

Run the test project directly:

```powershell
dotnet test --no-restore
```

Record the exit code and passed, failed, and skipped counts. Stop if the suite is not fully successful.

## Unity Test Framework

1. Call `run_tests` with `mode=editor` or `mode=playmode`.
2. Poll `test_status` for asynchronous runs.
3. Call `get_console_logs` with `severity=error` and `limit=200`.

Return failures to the implementation stage and rerun only the affected tests plus Console acceptance.
