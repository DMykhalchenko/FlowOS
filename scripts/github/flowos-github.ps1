#Requires -Version 7
<#
.SYNOPSIS
    Thin launcher for FlowOS GitHub tooling that forwards arguments unchanged.
.DESCRIPTION
    This launcher prefers a published flowos-github binary when available.
    If the binary is missing, it falls back to dotnet run against the tool project.
.EXAMPLE
    .\scripts\github\flowos-github.ps1 auth check --capabilities
    .\scripts\github\flowos-github.ps1 backlog normalize
.NOTES
    This script contains no GitHub API logic or FlowOS business logic.
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $Arguments
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot = Resolve-Path (Join-Path $scriptDir '../..')
$toolBinPath = Join-Path $repoRoot '.flowos-tooling/bin'
$publishedBinary = Join-Path $toolBinPath 'flowos-github'
$projectPath = Join-Path $repoRoot 'tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj'

Push-Location $repoRoot
try {
    if (Test-Path $publishedBinary) {
        & $publishedBinary @Arguments
        exit $LASTEXITCODE
    }

    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Write-Error 'dotnet is not available on PATH and the published flowos-github binary was not found. Run ./scripts/github/Install-FlowOSGitHubCli.ps1 first.'
        exit 1
    }

    dotnet run --project $projectPath -- @Arguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
