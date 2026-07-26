param(
    [string]$Source = (Join-Path (Split-Path -Parent $PSScriptRoot) "skill\v-hot"),
    [string]$DestinationRoot = "$env:USERPROFILE\.codex\skills",
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$sourcePath = [System.IO.Path]::GetFullPath($Source).TrimEnd('\', '/')
$destinationPath = [System.IO.Path]::GetFullPath($DestinationRoot).TrimEnd('\', '/')
$targetPath = [System.IO.Path]::GetFullPath((Join-Path $destinationPath "v-hot")).TrimEnd('\', '/')
$allowedPrefix = $destinationPath + [System.IO.Path]::DirectorySeparatorChar

if (-not (Test-Path -LiteralPath (Join-Path $sourcePath "SKILL.md") -PathType Leaf)) {
    throw "V-Hot Skill source is invalid: $sourcePath"
}
if (-not $targetPath.StartsWith($allowedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to install outside the Skill destination: $targetPath"
}

New-Item -ItemType Directory -Force -Path $destinationPath | Out-Null
if (Test-Path -LiteralPath $targetPath) {
    if (-not $Force) {
        throw "Skill already exists: $targetPath. Pass -Force to replace it."
    }
    Remove-Item -LiteralPath $targetPath -Recurse -Force
}

Copy-Item -LiteralPath $sourcePath -Destination $targetPath -Recurse
if (Get-ChildItem -LiteralPath $targetPath -Recurse -File -Filter "*.meta" -ErrorAction SilentlyContinue) {
    throw "Installed Skill unexpectedly contains Unity .meta files."
}

Write-Output "Installed V-Hot Skill to $targetPath"
