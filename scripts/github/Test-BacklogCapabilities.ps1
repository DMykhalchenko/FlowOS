#Requires -Version 7
<#
.SYNOPSIS
    Thin launcher — delegates to flowos-github auth check --capabilities.
.NOTES
    Migrated to FlowOS.Tools.GitHub CLI. This script is retained for backwards
    compatibility and will be removed once all callers are updated.
#>
[CmdletBinding()]
param(
    [string]$Owner,
    [string]$Repo,
    [string]$OutDir = '.tmp/flowos/auth/capabilities'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Warning 'Test-BacklogCapabilities.ps1 is deprecated. Use: flowos-github auth check --capabilities'

$cliArgs = @('flowos-github', 'auth', 'check', '--capabilities', '--out', $OutDir)
if ($Owner) { $cliArgs += '--owner', $Owner }
if ($Repo)  { $cliArgs += '--repo',  $Repo  }

& dotnet run --project (Join-Path $PSScriptRoot '..\..\tools\FlowOS.Tools.GitHub') -- @cliArgs
exit $LASTEXITCODE
