param(
    [string]$PackageRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) "upm\com.cydione.v-hot"),
    [string]$SkillRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) "skill\v-hot")
)

$ErrorActionPreference = "Stop"
$packagePath = [System.IO.Path]::GetFullPath($PackageRoot)
$skillPath = [System.IO.Path]::GetFullPath($SkillRoot)
$errors = [System.Collections.Generic.List[string]]::new()

function Add-ValidationError {
    param([string]$Message)
    $errors.Add($Message)
}

try {
    $manifestPath = Join-Path $packagePath "package.json"
    $manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestPath | ConvertFrom-Json
    if ($manifest.name -ne "com.cydione.v-hot") {
        Add-ValidationError "Unexpected UPM package name: $($manifest.name)"
    }
    if ($manifest.version -ne "0.1.0") {
        Add-ValidationError "Unexpected UPM package version: $($manifest.version)"
    }
    if ($manifest.displayName -ne "V-Hot") {
        Add-ValidationError "Unexpected UPM display name: $($manifest.displayName)"
    }
    if ($manifest.dependencies.'com.unity.pipeline' -ne "0.4.0-exp.1") {
        Add-ValidationError "V-Hot must depend on com.unity.pipeline 0.4.0-exp.1."
    }

    $skillFile = Join-Path $skillPath "SKILL.md"
    $skillText = Get-Content -Raw -Encoding UTF8 -LiteralPath $skillFile
    if ($skillText -notmatch '(?m)^name:\s+v-hot\s*$') {
        Add-ValidationError "Skill frontmatter name must be v-hot."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $skillPath "agents\openai.yaml") -PathType Leaf)) {
        Add-ValidationError "Skill agents/openai.yaml is missing."
    }
    if (Get-ChildItem -LiteralPath $skillPath -Recurse -File -Filter "*.meta" -ErrorAction SilentlyContinue) {
        Add-ValidationError "Skill contains Unity .meta files."
    }
    if (Get-ChildItem -LiteralPath $packagePath -Recurse -File -Filter "SKILL.md" -ErrorAction SilentlyContinue) {
        Add-ValidationError "UPM package contains a Codex Skill."
    }

    $commandFile = Join-Path $packagePath "Editor\Pipeline\VHotPipelineCommands.cs"
    $commandText = Get-Content -Raw -Encoding UTF8 -LiteralPath $commandFile
    $expectedCommands = @(
        "vhot_configure_environment",
        "vhot_setup_architecture",
        "vhot_validate_architecture",
        "vhot_build_hybridclr",
        "vhot_build_yooasset",
        "vhot_job_status"
    ) | Sort-Object
    $actualCommands = @(
        [regex]::Matches($commandText, '\[CliCommand\("(?<name>vhot_[^"]+)"') |
            ForEach-Object { $_.Groups["name"].Value } |
            Sort-Object
    )
    if (($actualCommands -join "|") -ne ($expectedCommands -join "|")) {
        Add-ValidationError "Unexpected V-Hot command set: $($actualCommands -join ', ')"
    }
    if ($actualCommands.Count -ne (@($actualCommands | Select-Object -Unique)).Count) {
        Add-ValidationError "Duplicate V-Hot command names were found."
    }

    $legacyTokens = @(
        ("com.ai." + "agent" + "-bridge"),
        ("AI." + "Agent" + "Bridge"),
        ("Agent" + "Bridge"),
        ("agent" + "_bridge"),
        ("unity-ai-" + "agent" + "-bridge")
    )
    $sourceFiles = Get-ChildItem -LiteralPath $packagePath, $skillPath -Recurse -File | Where-Object {
        $_.Extension -in @(".cs", ".json", ".asmdef", ".md", ".yaml", ".yml", ".ps1")
    }
    foreach ($file in $sourceFiles) {
        $text = Get-Content -Raw -Encoding UTF8 -LiteralPath $file.FullName
        foreach ($legacyToken in $legacyTokens) {
            if ($text.Contains($legacyToken)) {
                Add-ValidationError "Legacy identifier found: $($file.FullName)"
                break
            }
        }
    }

    foreach ($jsonFile in Get-ChildItem -LiteralPath $packagePath, $skillPath -Recurse -File -Filter "*.json") {
        try {
            Get-Content -Raw -Encoding UTF8 -LiteralPath $jsonFile.FullName | ConvertFrom-Json | Out-Null
        }
        catch {
            Add-ValidationError "Invalid JSON: $($jsonFile.FullName): $($_.Exception.Message)"
        }
    }
}
catch {
    Add-ValidationError $_.Exception.Message
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Error $_ }
    exit 1
}

Write-Output "V-Hot UPM and Skill validation passed."
