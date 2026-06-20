<#
.SYNOPSIS
    Activates the FlowOS legacy tooling environment in the current PowerShell session.

.DESCRIPTION
    [LEGACY — fallback only]
    Adds .flowos-tooling/bin/ to $env:PATH so that flowos-github and flowos-context
    can be invoked by name without a full path.

    As of Epic #1468, the primary CLI is `flowos` (the flowos-ops global dotnet tool).
    Install it via: docs/process/local-tooling-environment.md → flowos-ops Setup

    This script remains available as a fallback for governance mutations and operations
    not yet covered by `flowos` (label taxonomy, iteration planning, release evaluation).

.EXAMPLE
    . ./scripts/tooling/activate.ps1

    After dot-sourcing, fallback commands are available:
      flowos-github --help
      flowos-context --help
#>

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$binDir = Join-Path $repoRoot ".flowos-tooling\bin"
$nugetConfigPath = Join-Path $repoRoot ".nuget\NuGet.Config"

function Publish-Tool {
    param(
        [string]$ProjectPath,
        [string]$ExpectedExe
    )

    $fullProject = Join-Path $repoRoot $ProjectPath
    $exePath = Join-Path $binDir $ExpectedExe

    if (-not (Test-Path -LiteralPath $exePath)) {
        Write-Host "Publishing $ExpectedExe..." -ForegroundColor Cyan
        & dotnet publish $fullProject -c Release --output $binDir --nologo --configfile $nugetConfigPath -v minimal
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to publish $ProjectPath."
        }
    }
}

# Ensure bin directory exists
if (-not (Test-Path -LiteralPath $binDir)) {
    New-Item -ItemType Directory -Path $binDir -Force | Out-Null
}

Publish-Tool -ProjectPath "tools\FlowOS.Tools.GitHub\FlowOS.Tools.GitHub.csproj" -ExpectedExe "flowos-github.exe"
Publish-Tool -ProjectPath "tools\FlowOS.Tools.ContextIndex\FlowOS.Tools.ContextIndex.csproj" -ExpectedExe "flowos-context.exe"

# Add bin dir to PATH for this session if not already present
$pathEntries = $env:PATH -split [System.IO.Path]::PathSeparator
if ($pathEntries -notcontains $binDir) {
    $env:PATH = "$binDir$([System.IO.Path]::PathSeparator)$env:PATH"
    Write-Host "Added to PATH: $binDir" -ForegroundColor Green
}

Write-Host "[LEGACY] FlowOS fallback tools activated. Use 'flowos' (global tool) as primary CLI." -ForegroundColor Yellow
Write-Host "  flowos-github --help   # governance mutations, iteration planning" -ForegroundColor DarkGray
Write-Host "  flowos-context --help  # context index commands" -ForegroundColor DarkGray
