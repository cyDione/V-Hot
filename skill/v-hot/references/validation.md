# Validation

Accept a delivery only when:

- The Unity project resolves `com.cydione.v-hot` and all required framework packages.
- Exactly six unique `vhot_*` commands are discoverable.
- Architecture validation reports no AOT/Hotfix direction or VContainer lifetime errors.
- Plain C# tests and required Unity tests pass.
- Unity Console contains no Error, Exception, or Assert entries.
- HybridCLR produces hot-update DLL and required AOT metadata `.bytes`.
- YooAsset produces its manifest, manifest hash, output directory, and build report.
- The handoff records commands, nested results, and artifact paths.

Treat a successful transport envelope with a failed nested domain result as a failure.
