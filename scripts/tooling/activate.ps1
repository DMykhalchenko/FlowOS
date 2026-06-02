<#
.SYNOPSIS
    Activates the FlowOS local tooling environment in the current PowerShell session.

.DESCRIPTION
    Adds .flowos-tooling/bin/ to $env:PATH so that flowos-github and flowos-context
    can be invoked by name without a full path.

    Publishes the tools first if the binaries are missing or stale.

.EXAMPLE
    . ./scripts/tooling/activate.ps1

    After dot-sourcing, run:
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

Write-Host "FlowOS tools activated. Run 'flowos-github --help' or 'flowos-context --help'." -ForegroundColor Green
