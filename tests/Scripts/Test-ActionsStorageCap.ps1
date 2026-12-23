#Requires -Version 7.0
<#
.SYNOPSIS
    Validates the artifact clean-up plan of scripts/tooling/actions-storage-cap.ps1 (flowos-ops#3227).
.DESCRIPTION
    Dot-sources the REAL script and drives Get-ArtifactDeletionPlan with a table of artifacts: only the kinds named
    in the keep table are touched, the newest N of each survive, an expired artifact is not counted as live, and
    an artifact of any other name (ci-summary) is never deleted.

    Run with: pwsh tests/Scripts/Test-ActionsStorageCap.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/actions-storage-cap.ps1")

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) {
        Write-Host "FAIL: $Label" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

function Get-TestArtifact {
    param([int]$Id, [string]$Name, [int]$DaysAgo, [long]$Bytes = 1MB, [bool]$Expired = $false)
    [pscustomobject]@{ id = $Id; name = $Name; created_at = ([datetime]"2026-11-30T09:00:00Z").AddDays(-$DaysAgo).ToString("o"); size_in_bytes = $Bytes; expired = $Expired }
}

$artifacts = @(
    (Get-TestArtifact 1 "e2e-results" 5 500MB), (Get-TestArtifact 2 "e2e-results" 4 500MB), (Get-TestArtifact 3 "e2e-results" 3 500MB),
    (Get-TestArtifact 4 "e2e-results" 2 500MB), (Get-TestArtifact 5 "e2e-results" 1 100MB), (Get-TestArtifact 6 "e2e-results" 0 100MB),
    (Get-TestArtifact 7 "ci-summary" 9), (Get-TestArtifact 8 "ci-summary" 8), (Get-TestArtifact 9 "ci-summary" 7), (Get-TestArtifact 10 "ci-summary" 6),
    (Get-TestArtifact 11 "coverage-report" 3), (Get-TestArtifact 12 "coverage-report" 2),
    (Get-TestArtifact 13 "e2e-results" 20 500MB -Expired $true)
)

$plan = @(Get-ArtifactDeletionPlan -Artifacts $artifacts -KeepByName @{ "e2e-results" = 3; "coverage-report" = 3 })
$ids = @($plan.id | Sort-Object)

Assert-True ($ids.Count -eq 3) "three e2e-results go: six live minus the newest three (got $($ids -join ','))"
Assert-True (($ids -join ",") -eq "1,2,3") "the OLDEST of the kind are the ones deleted"
Assert-True (13 -notin $ids) "an expired artifact is not live and is not deleted again"
Assert-True (@($ids | Where-Object { $_ -in 7, 8, 9, 10 }).Count -eq 0) "ci-summary is not in the keep table and is never touched"
Assert-True (11 -notin $ids -and 12 -notin $ids) "a kind within its count loses nothing"

$none = @(Get-ArtifactDeletionPlan -Artifacts $artifacts -KeepByName @{})
Assert-True ($none.Count -eq 0) "an empty keep table deletes nothing"

$summary = Get-StorageSummary -Artifacts $artifacts
Assert-True ($summary[0].Name -eq "e2e-results") "the summary lists the biggest consumer first"
Assert-True ([math]::Abs($summary[0].MB - 2200) -lt 0.5) "the summary sums only the live artifacts (2200 MB live, the expired 500 MB left out)"

if ($failures -gt 0) {
    Write-Host "$failures check(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All checks passed." -ForegroundColor Green
