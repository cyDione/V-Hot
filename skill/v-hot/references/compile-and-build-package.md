# HybridCLR and YooAsset builds

## HybridCLR

1. Call `vhot_build_hybridclr`.
2. Poll `vhot_job_status` with `job_name=hybridclr_build`.
3. Require `result.success=true`.
4. Verify hot-update DLL `.bytes`, AOT metadata `.bytes`, and missing-metadata validation results.
5. Inspect Unity error logs.

## YooAsset

1. Continue only after HybridCLR succeeds.
2. Call `vhot_build_yooasset`.
3. Poll `vhot_job_status` with `job_name=yooasset_build`.
4. Verify the manifest, manifest hash, output directory, and build report.
5. Inspect Unity error logs.

Use official Unity Pipeline build commands for the final Player build. Stop immediately when either domain stage fails.
