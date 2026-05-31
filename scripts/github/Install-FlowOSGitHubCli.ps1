#Requires -Version 7
<##
.SYNOPSIS
    Publishes the FlowOS GitHub CLI into .flowos-tooling/bin and updates the current session PATH.
.PARAMETER Configuration
    The build configuration to publish. Defaults to Release.
.PARAMETER Persist
    If set, adds .flowos-tooling/bin to the user PATH for future PowerShell sessions.
.NOTES
    This script does not call GitHub APIs or contain FlowOS business logic.
##>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [switch] $Persist
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot = Resolve-Path (Join-Path $scriptDir '../..')
$projectPath = Join-Path $repoRoot 'tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj'
$publishOutput = Join-Path $repoRoot '.flowos-tooling/bin'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'dotnet is not installed or not available on PATH.'
    exit 1
}

Write-Host "Publishing FlowOS GitHub CLI from $projectPath to $publishOutput using configuration $Configuration..."

New-Item -ItemType Directory -Force -Path $publishOutput | Out-Null

Push-Location $repoRoot
try {
    dotnet publish $projectPath --configuration $Configuration --output $publishOutput
}
finally {
    Pop-Location
}

$absoluteBin = Resolve-Path $publishOutput
$env:PATH = "$absoluteBin;$env:PATH"

Write-Host "Published flowos-github CLI to $absoluteBin"
Write-Host 'Updated PATH for current PowerShell session.'

if ($Persist) {
    $currentUserPath = [Environment]::GetEnvironmentVariable('PATH', 'User') ?? ''
    if (-not $currentUserPath.Split(';', [StringSplitOptions]::RemoveEmptyEntries) -contains $absoluteBin) {
        [Environment]::SetEnvironmentVariable('PATH', "$currentUserPath;$absoluteBin", 'User')
        Write-Host 'Persisted .flowos-tooling/bin to user PATH. A new terminal is required for the change to take effect.'
    }
    else {
        Write-Host 'User PATH already contains .flowos-tooling/bin; no persistent update needed.'
    }
}

Write-Host 'Verifying flowos-github binary is callable...'
$helpResult = & flowos-github --help 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Error 'Published flowos-github binary could not be invoked. Ensure .flowos-tooling/bin is on PATH.'
    exit 1
}

Write-Host 'FlowOS GitHub CLI is installed and ready.'
