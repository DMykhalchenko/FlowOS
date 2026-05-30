[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = "Medium")]
param(
    [Parameter(Mandatory = $true)]
    [int]$Issue,
    [Parameter(Mandatory = $true)]
    [ValidateSet("M0QualityGate")]
    [string]$Preset
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$repo = Get-FlowOSRepository
$issueData = Get-FlowOSIssue -Issue $Issue

$targetMilestone = $env:FLOWOS_DEFAULT_MILESTONE
$targetPriority = $env:FLOWOS_DEFAULT_PRIORITY
$targetDomain = $env:FLOWOS_DEFAULT_DOMAIN

if (-not $targetMilestone) { throw "FLOWOS_DEFAULT_MILESTONE is not configured." }
if (-not $targetPriority) { throw "FLOWOS_DEFAULT_PRIORITY is not configured." }
if (-not $targetDomain) { throw "FLOWOS_DEFAULT_DOMAIN is not configured." }

$labelNames = @($issueData.labels | ForEach-Object { $_.name })
$labelsToAdd = @()
if (-not ($labelNames | Where-Object { $_ -like "priority:*" } | Select-Object -First 1)) { $labelsToAdd += $targetPriority }
if (-not ($labelNames | Where-Object { $_ -like "domain:*" } | Select-Object -First 1)) { $labelsToAdd += $targetDomain }

if ($labelsToAdd.Count -gt 0) {
    if ($PSCmdlet.ShouldProcess("Issue #$Issue", "Add labels: $($labelsToAdd -join ', ')")) {
        & gh issue edit "$Issue" --repo $repo.Repository --add-label ($labelsToAdd -join ",") | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to add labels for issue #$Issue." }
    }
}

if (-not $issueData.milestone) {
    if ($PSCmdlet.ShouldProcess("Issue #$Issue", "Set milestone: $targetMilestone")) {
        & gh issue edit "$Issue" --repo $repo.Repository --milestone $targetMilestone | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to set milestone for issue #$Issue." }
    }
}

Write-FlowOSManualStep -Message "Project v2 field mutation is not enabled in this safe preset."
Write-FlowOSManualStep -Message "Set Project to '$($env:FLOWOS_DEFAULT_PROJECT_M0)'."
Write-FlowOSManualStep -Message "Set Status = '$($env:FLOWOS_DEFAULT_STATUS_READY)'."
Write-FlowOSManualStep -Message "Set Readiness = '$($env:FLOWOS_DEFAULT_READINESS_READY)'."
Write-FlowOSManualStep -Message "Set Iteration = '$($env:FLOWOS_DEFAULT_ITERATION_M0_QUALITY)'."
Write-FlowOSManualStep -Message "After changes, run: ./scripts/github/Test-IssueReadiness.ps1 -Issue $Issue"

$postIssue = Get-FlowOSIssue -Issue $Issue
$readiness = Test-FlowOSIssueReadiness -Issue $postIssue
Write-Host "Post-condition readiness state: $($readiness.State)"
if ($readiness.Blockers.Count -gt 0) {
    Write-Warning "Hard blockers remain after Set-IssueReady:"
    foreach ($b in $readiness.Blockers) { Write-Warning " - $b" }
}
if ($readiness.Warnings.Count -gt 0) {
    Write-Warning "Warnings:"
    foreach ($w in $readiness.Warnings) { Write-Warning " - $w" }
}
if ($readiness.ManualSteps.Count -gt 0) {
    Write-Warning "Manual verification required:"
    foreach ($m in $readiness.ManualSteps) { Write-Warning " - $m" }
}
