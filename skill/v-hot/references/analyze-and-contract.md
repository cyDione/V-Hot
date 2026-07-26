# Requirements and architecture contract

Use this stage for requirement clarification, MVP decomposition, architecture confirmation, and AOT/Hotfix boundary decisions. Do not call Unity tools, generate files, or install packages during this stage.

Produce:

1. Functional scope and explicitly excluded behavior.
2. Non-functional constraints and the supported Unity/package version matrix.
3. At most three genuine blocking questions; otherwise state reasonable assumptions.
4. AOT, Hotfix, and Shared assembly boundaries with allowed dependency directions.
5. VContainer lifetime scopes and ownership.
6. Domain, application logic, and view/scope implementation tasks.
7. Executable tests and a definition of done.

Route to implementation only after the contract is confirmed.
