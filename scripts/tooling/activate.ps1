<#
.SYNOPSIS
    Installs or updates the flowos CLI and activates it in the current PowerShell session.

.DESCRIPTION
    The flowos CLI is published as a global .NET tool (package ID: FlowOS.Ops.CLI) by the
    flowos-ops repo. This script ensures the tool is installed and on PATH.

    Install source is resolved in order:
      1. $env:FLOWOS_CLI_SOURCE  — explicit NuGet source override
      2. NuGet.org (fallback for public releases)

    For private pre-release builds, set FLOWOS_CLI_SOURCE to the GitHub Packages NuGet feed:
      $env:FLOWOS_CLI_SOURCE = "https://nuget.pkg.github.com/Ligare-Method/index.json"

.EXAMPLE
    . ./scripts/tooling/activate.ps1
    flowos status
#>

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$packageId = "FlowOS.Ops.CLI"

$installed = dotnet tool list --global 2>$null | Where-Object { $_ -match "flowos\.ops\.cli" }
$source = if ($env:FLOWOS_CLI_SOURCE) { @("--add-source", $env:FLOWOS_CLI_SOURCE) } else { @() }

if (-not $installed) {
    Write-Host "Installing $packageId..." -ForegroundColor Cyan
    & dotnet tool install --global $packageId @source
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to install $packageId. Set FLOWOS_CLI_SOURCE to the NuGet feed URL if this is a private pre-release."
    }
    Write-Host "$packageId installed." -ForegroundColor Green
} else {
    Write-Host "$packageId already installed." -ForegroundColor DarkGray
}

# Ensure the global tool path is on PATH (dotnet tool install adds it, but dot-sourcing a script
# in a fresh session may not have it yet).
$toolPath = Join-Path ([System.Environment]::GetFolderPath("UserProfile")) ".dotnet\tools"
$pathEntries = $env:PATH -split [System.IO.Path]::PathSeparator
if ($pathEntries -notcontains $toolPath) {
    $env:PATH = "$toolPath$([System.IO.Path]::PathSeparator)$env:PATH"
    Write-Host "Added to PATH: $toolPath" -ForegroundColor Green
}

Write-Host "flowos ready." -ForegroundColor Green
Write-Host "  flowos --help" -ForegroundColor DarkGray
