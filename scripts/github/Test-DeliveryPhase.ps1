[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("QuarterPlan", "MonthlyRefinement", "IterationPlanning", "Design", "Implementation", "PRReview", "Closeout")]
    [string]$Phase,
    [int]$Issue,
    [string]$Milestone,
    [string]$Iteration,
    [switch]$Strict,
    [switch]$FailOnWarning
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv

$issueData = $null
if ($Issue) {
    Test-FlowOSGhAuth
    $issueData = Get-FlowOSIssue -Issue $Issue
}

$result = Test-FlowOSDeliveryLifecycleReadiness -Phase $Phase -Issue $issueData -Milestone $Milestone -Iteration $Iteration -Strict:$Strict

Write-Host "Phase readiness: $($result.State)"
Write-Host "Phase: $Phase"
if ($Issue) { Write-Host "Issue: #$Issue" }
if ($Milestone) { Write-Host "Milestone: $Milestone" }
if ($Iteration) { Write-Host "Iteration: $Iteration" }

Write-Host "Blockers:"
if ($result.Blockers.Count -eq 0) { Write-Host "  - none" } else { foreach ($b in $result.Blockers) { Write-Host "  - $b" } }

Write-Host "Warnings:"
if ($result.Warnings.Count -eq 0) { Write-Host "  - none" } else { foreach ($w in $result.Warnings) { Write-Host "  - $w" } }

Write-Host "Manual verification required:"
if ($result.ManualSteps.Count -eq 0) { Write-Host "  - none" } else { foreach ($m in $result.ManualSteps) { Write-Host "  - $m" } }

Write-Host "Recommended next action:"
Write-Host "  - $($result.RecommendedNextAction)"

if ($result.State -eq "BLOCKED") { exit 2 }
if ($result.State -eq "WARN" -and $FailOnWarning) { exit 1 }
exit 0
