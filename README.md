# V-Hot

V-Hot provides two independent deliverables:

- `upm/com.cydione.v-hot`: Unity Pipeline extensions for VContainer, HybridCLR, YooAsset, and hot-update validation.
- `skill/v-hot`: a Codex Skill that orchestrates the delivery workflow through official Unity Pipeline and V-Hot commands.

## Install the Unity package

In Unity Package Manager, select **Install package from Git URL** and enter:

```text
https://github.com/cyDione/V-Hot.git?path=/upm/com.cydione.v-hot#v0.1.0
```

Or add it to the Unity project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.cydione.v-hot": "https://github.com/cyDione/V-Hot.git?path=/upm/com.cydione.v-hot#v0.1.0"
  }
}
```

## Install the Codex Skill

Ask Codex to install the Skill from repository `cyDione/V-Hot`, path `skill/v-hot`, ref `v0.1.0`.

Using the bundled Codex skill installer directly:

```powershell
py "$env:USERPROFILE\.codex\skills\.system\skill-installer\scripts\install-skill-from-github.py" `
  --repo cyDione/V-Hot `
  --path skill/v-hot `
  --ref v0.1.0
```

For local development:

```powershell
.\tools\install-v-hot-skill.ps1
```

Start a new Codex task after installation if the Skill list is cached.

## Validate the repository

```powershell
.\tools\validate-v-hot.ps1 `
  -PackageRoot .\upm\com.cydione.v-hot `
  -SkillRoot .\skill\v-hot
```

The UPM and Skill communicate through the six public `vhot_*` Pipeline commands. Neither deliverable contains the other.
