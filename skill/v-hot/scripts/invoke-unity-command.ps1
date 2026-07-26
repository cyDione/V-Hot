param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectPath,

    [Parameter(Mandatory = $true)]
    [string]$Command,

    [string]$ArgumentsJson = "{}",

    [ValidateRange(1, 86400)]
    [int]$TimeoutSeconds = 1800
)

$ErrorActionPreference = "Stop"
$resolvedProject = [System.IO.Path]::GetFullPath($ProjectPath)
if (-not (Test-Path -LiteralPath (Join-Path $resolvedProject "ProjectSettings\ProjectVersion.txt") -PathType Leaf)) {
    throw "Not a Unity project: $resolvedProject"
}

$allowedCustomCommands = @(
    "vhot_configure_environment",
    "vhot_setup_architecture",
    "vhot_validate_architecture",
    "vhot_build_hybridclr",
    "vhot_build_yooasset",
    "vhot_job_status"
)

$allowedOfficialCommands = @(
    "editor_status",
    "get_console_logs",
    "console",
    "package_list",
    "package_add",
    "package_status",
    "package_resolve",
    "recompile",
    "recompile_status",
    "run_tests",
    "test_status"
)

if ($Command -notin ($allowedCustomCommands + $allowedOfficialCommands)) {
    throw "Command is not allowed by the V-Hot Skill wrapper: $Command"
}

$arguments = $ArgumentsJson | ConvertFrom-Json
$cliArguments = @(
    "--json",
    "command",
    $Command,
    "--project-path",
    $resolvedProject,
    "--timeout",
    $TimeoutSeconds.ToString()
)
foreach ($property in $arguments.PSObject.Properties) {
    if ($null -eq $property.Value) {
        continue
    }

    $argumentName = if ($Command.StartsWith("vhot_")) {
        $property.Name
    }
    else {
        $property.Name.Replace("_", "-")
    }
    if ($property.Value -is [bool]) {
        $cliArguments += if ($property.Value) {
            "--$argumentName"
        }
        else {
            "--no-$argumentName"
        }
    }
    elseif ($property.Value -is [System.Array]) {
        $cliArguments += "--$argumentName"
        $cliArguments += ($property.Value | ConvertTo-Json -Compress)
    }
    else {
        $cliArguments += "--$argumentName"
        $cliArguments += [string]$property.Value
    }
}

$output = & unity @cliArguments
if ($LASTEXITCODE -ne 0) {
    throw "Unity CLI command failed with exit code $LASTEXITCODE.`n$($output -join [Environment]::NewLine)"
}

$output -join [Environment]::NewLine
