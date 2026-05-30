[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = "Medium")]
param(
    [Parameter(Mandatory = $true)]
    [int]$Issue,
    [Parameter(Mandatory = $true)]
    [string]$Iteration
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$repo = Get-FlowOSRepository
$issueData = Get-FlowOSIssue -Issue $Issue
$phaseCheck = Test-FlowOSDeliveryLifecycleReadiness -Phase IterationPlanning -Issue $issueData -Iteration $Iteration

Write-Host "Iteration candidate check: $($phaseCheck.State)"
if ($phaseCheck.Blockers.Count -gt 0) {
    foreach ($b in $phaseCheck.Blockers) { Write-Warning $b }
}
if ($phaseCheck.Warnings.Count -gt 0) {
    foreach ($w in $phaseCheck.Warnings) { Write-Warning $w }
}

# Apply only safe metadata mutation paths here; project field updates remain manual until proven reliable.
if (-not $issueData.milestone -and $env:FLOWOS_DEFAULT_MILESTONE) {
    if ($PSCmdlet.ShouldProcess("Issue #$Issue", "Set milestone: $($env:FLOWOS_DEFAULT_MILESTONE)")) {
        & gh issue edit "$Issue" --repo $repo.Repository --milestone $env:FLOWOS_DEFAULT_MILESTONE | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to set milestone for issue #$Issue." }
    }
}

 $postIssue = Get-FlowOSIssue -Issue $Issue
 $postPhaseCheck = Test-FlowOSDeliveryLifecycleReadiness -Phase IterationPlanning -Issue $postIssue -Iteration $Iteration
 Write-Host "Post-condition phase state: $($postPhaseCheck.State)"
 Write-Host "Remaining blockers:"
 if ($postPhaseCheck.Blockers.Count -eq 0) { Write-Host "  - none" } else { foreach ($b in $postPhaseCheck.Blockers) { Write-Host "  - $b" } }
 Write-Host "Warnings:"
 if ($postPhaseCheck.Warnings.Count -eq 0) { Write-Host "  - none" } else { foreach ($w in $postPhaseCheck.Warnings) { Write-Host "  - $w" } }
 Write-Host "Manual verification steps:"
 if ($postPhaseCheck.ManualSteps.Count -eq 0) { Write-Host "  - none" } else { foreach ($m in $postPhaseCheck.ManualSteps) { Write-Host "  - $m" } }

Write-Host "Manual Verification Required"
foreach ($step in (Write-FlowOSPhaseManualSteps -Phase IterationPlanning -Issue $Issue -Iteration $Iteration)) {
    Write-FlowOSManualStep -Message $step
}
Write-FlowOSManualStep -Message "Set Iteration field to '$Iteration' in GitHub Project and verify Status/Readiness post-condition."
Write-FlowOSManualStep -Message "Re-run: ./scripts/github/Test-DeliveryPhase.ps1 -Phase IterationPlanning -Issue $Issue -Iteration `"$Iteration`""
