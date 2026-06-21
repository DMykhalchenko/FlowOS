<#
.SYNOPSIS
    Installs or updates the flowos CLI and activates it in the current PowerShell session.

.DESCRIPTION
    The flowos CLI is built from the local flowos-ops checkout and installed as a global .NET tool.

    Install source is resolved in order:
      1. $env:FLOWOS_OPS_PATH      -- explicit path to local flowos-ops checkout
      2. ../../Ligare-Method/flowos-ops  -- default relative location
      3. $env:FLOWOS_CLI_SOURCE    -- NuGet feed URL (fallback when local source unavailable)

.EXAMPLE
    . ./scripts/tooling/activate.ps1
    flowos status
#>

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$packageId = "FlowOS.Ops.CLI"
$repoRoot  = Split-Path $PSScriptRoot -Parent | Split-Path -Parent

$opsPath = if ($env:FLOWOS_OPS_PATH) {
    $env:FLOWOS_OPS_PATH
} else {
    Join-Path $repoRoot "../../Ligare-Method/flowos-ops"
}
$opsPath = if (Test-Path $opsPath) { (Resolve-Path $opsPath).Path } else { $null }

$installed = dotnet tool list --global 2>$null | Where-Object { $_ -match "flowos\.ops\.cli" }

if ($opsPath) {
    $nugetOut = Join-Path $repoRoot ".tools/nuget"
    $cliProj  = Join-Path $opsPath "src/FlowOS.Ops.CLI/FlowOS.Ops.CLI.csproj"

    Write-Host "Packing $packageId from $opsPath..." -ForegroundColor Cyan
    & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
    if ($LASTEXITCODE -ne 0) {
        & dotnet build $cliProj -c Release -v q
        & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
        if ($LASTEXITCODE -ne 0) { throw "Pack failed." }
    }

    if ($installed) {
        & dotnet tool update --global $packageId --add-source $nugetOut
        if ($LASTEXITCODE -ne 0) { throw "dotnet tool update failed." }
    } else {
        & dotnet tool install --global $packageId --add-source $nugetOut
        if ($LASTEXITCODE -ne 0) { throw "dotnet tool install failed." }
    }
} elseif ($env:FLOWOS_CLI_SOURCE) {
    $source = @("--add-source", $env:FLOWOS_CLI_SOURCE)
    if ($installed) {
        & dotnet tool update --global $packageId @source
        if ($LASTEXITCODE -ne 0) { throw "dotnet tool update failed." }
    } else {
        & dotnet tool install --global $packageId @source
        if ($LASTEXITCODE -ne 0) { throw "dotnet tool install failed." }
    }
} else {
    throw "flowos-ops source not found. Set FLOWOS_OPS_PATH or FLOWOS_CLI_SOURCE."
}

# Ensure the global tool path is on PATH.
$toolPath = Join-Path ([System.Environment]::GetFolderPath("UserProfile")) ".dotnet" "tools"
$pathEntries = $env:PATH -split [System.IO.Path]::PathSeparator
if ($pathEntries -notcontains $toolPath) {
    $env:PATH = "$toolPath$([System.IO.Path]::PathSeparator)$env:PATH"
    Write-Host "Added to PATH: $toolPath" -ForegroundColor Green
}

Write-Host "flowos ready." -ForegroundColor Green
Write-Host "  flowos --help" -ForegroundColor DarkGray
