[CmdletBinding()]
param(
    [ValidateSet('open','closed','all')]
    [string]$State = 'open',
    [string]$OutDirectory = '.tmp/flowos-backlog-audit',
    [switch]$IncludeBodies
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$modulePath = Join-Path $PSScriptRoot 'FlowOS.GitHub.psm1'
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$export = Export-FlowOSBacklogState -State $State -OutDirectory $OutDirectory -IncludeBodies:$IncludeBodies
Write-Host "Backlog export complete: $($export.OutDirectory)"
foreach ($file in $export.Files) {
    Write-Host "- $file"
}
