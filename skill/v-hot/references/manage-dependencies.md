# Dependencies and environment

1. Call `package_list` and check whether `com.cydione.v-hot` is installed.
2. If V-Hot is absent and the user authorizes package changes, install:

   `https://github.com/cyDione/V-Hot.git?path=/upm/com.cydione.v-hot#v0.1.0`

3. Install missing framework packages one at a time through official `package_add`, passing `confirm=true` and `wait=false`.
4. Poll `package_status`; after a domain reload, poll `recompile_status`.
5. Use `package_resolve` for manifest or lock-file drift.
6. Call `vhot_configure_environment` with `run_hybridclr_installer=true`.
7. Poll `vhot_job_status` with `job_name=hybridclr_installer`.
8. Call `get_console_logs` with `severity=error` and `limit=200`.

Framework identifiers:

- UniTask: `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`
- VContainer: `https://github.com/hadashiA/VContainer.git?path=VContainer/Assets/VContainer`
- HybridCLR: `https://github.com/focus-creative-games/hybridclr_unity.git`
- YooAsset: `https://github.com/tuyoogame/YooAsset.git?path=Assets/YooAsset`

Do not implement another package manager or modify dynamic transport ports.
