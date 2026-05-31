#Requires -Version 7
<#
.SYNOPSIS
    Thin launcher — delegates to flowos-github milestone normalize.
.NOTES
    Migrated to FlowOS.Tools.GitHub CLI. The original issue-milestone assignment
    logic (setting milestone on individual issues) is now part of backlog normalize.
    GitHub milestone entity management (create/update) is handled by milestone normalize.
    This script is retained for backwards compatibility.
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$Owner,
    [string]$Repo,
    [string]$Roadmap,
    [string]$OutDir = '.tmp/flowos/milestones',
    [switch]$Apply,
    [switch]$Confirm
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Warning 'Set-RoadmapMilestones.ps1 is deprecated. Use: flowos-github milestone normalize'

$cliArgs = @('flowos-github', 'milestone', 'normalize', '--out', $OutDir)
if ($Owner)   { $cliArgs += '--owner',   $Owner   }
if ($Repo)    { $cliArgs += '--repo',    $Repo    }
if ($Roadmap) { $cliArgs += '--roadmap', $Roadmap }
if ($Apply -and ($Confirm -or $PSCmdlet.ShouldProcess('GitHub milestones', 'normalize'))) {
    $cliArgs += '--apply', '--confirm'
}

& dotnet run --project (Join-Path $PSScriptRoot '..\..\tools\FlowOS.Tools.GitHub') -- @cliArgs
exit $LASTEXITCODE
