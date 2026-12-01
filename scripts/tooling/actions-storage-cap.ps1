#Requires -Version 7.0
# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Keeps the GitHub Actions artifact storage of this repository under a cap (flowos-ops#3227).
.DESCRIPTION
    Actions storage is shared by every run, and a kind of artifact that is large and uploaded often fills it
    faster than `retention-days` expires it: on 2026-11-25 twenty-three E2E runs left 8.1 GB of `e2e-results`
    (hang dumps of 400-540 MB each) and the account's included storage ran out. Retention by age cannot see
    that; this script counts instead. For each named kind it keeps the newest N artifacts and deletes the
    rest, writes the used size per name (the consumers, with sizes) to the job summary, and warns when the
    live total is still above the warn level.

    It deletes only the kinds named in -Keep: diagnostics a run can regenerate. `ci-summary` (a few KB each)
    and anything else is left to its own retention, and nothing a release or a rollback needs is stored here
    (a release is promoted by image digest from GHCR, not from an artifact).

    Run with:  pwsh scripts/tooling/actions-storage-cap.ps1 [-Repo owner/name] [-DryRun]
#>
param(
    [string]$Repo = $env:GITHUB_REPOSITORY,
    # name=count: how many of the newest artifacts of that name survive.
    [string[]]$Keep = @("e2e-results=3", "coverage-report=3", "test-results-trx=3"),
    [int]$WarnMB = 2000,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

# The artifacts to delete: for each name in $KeepByName, everything older than the newest N. A name not in the table is never touched.
function Get-ArtifactDeletionPlan {
    param($Artifacts, [hashtable]$KeepByName)

    foreach ($name in $KeepByName.Keys) {
        $live = @($Artifacts | Where-Object { $_.name -eq $name -and -not $_.expired } | Sort-Object { [datetime]$_.created_at } -Descending)
        if ($live.Count -le $KeepByName[$name]) { continue }
        $live | Select-Object -Skip $KeepByName[$name]
    }
}

function Get-StorageSummary {
    param($Artifacts)

    @($Artifacts | Where-Object { -not $_.expired } | Group-Object name | ForEach-Object {
            [pscustomobject]@{ Name = $_.Name; Count = $_.Count; MB = [math]::Round(($_.Group | Measure-Object size_in_bytes -Sum).Sum / 1MB, 1) }
        } | Sort-Object MB -Descending)
}

# Dot-sourced by the test: the functions above are the whole of the logic, the rest only talks to GitHub.
if ($MyInvocation.InvocationName -eq ".") { return }

if ([string]::IsNullOrWhiteSpace($Repo)) { throw "no repository: pass -Repo or run inside Actions" }

$keepByName = @{}
foreach ($entry in $Keep) {
    $name, $count = $entry -split "=", 2
    $keepByName[$name] = [int]$count
}

$artifacts = gh api "repos/$Repo/actions/artifacts?per_page=100" --paginate --jq ".artifacts[]" | ForEach-Object { $_ | ConvertFrom-Json }
if ($LASTEXITCODE -ne 0) { throw "could not list the artifacts of $Repo" }

$plan = @(Get-ArtifactDeletionPlan -Artifacts $artifacts -KeepByName $keepByName)
$freedMB = [math]::Round(($plan | Measure-Object size_in_bytes -Sum).Sum / 1MB, 1)
Write-Host "Deleting $($plan.Count) artifact(s), $freedMB MB ($(if ($DryRun) { 'dry run' } else { 'for real' }))"
foreach ($artifact in $plan) {
    Write-Host "  $($artifact.name) #$($artifact.id) $([math]::Round($artifact.size_in_bytes / 1MB, 1)) MB $($artifact.created_at)"
    if (-not $DryRun) {
        gh api -X DELETE "repos/$Repo/actions/artifacts/$($artifact.id)" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "could not delete artifact $($artifact.id)" }
    }
}

$remaining = @($artifacts | Where-Object { $_.id -notin @($plan.id) })
$summary = Get-StorageSummary -Artifacts $remaining
$totalMB = [math]::Round(($summary | Measure-Object MB -Sum).Sum, 1)

$lines = @("### Actions artifact storage of $Repo", "", "| name | count | MB |", "|---|---:|---:|")
$lines += $summary | ForEach-Object { "| $($_.Name) | $($_.Count) | $($_.MB) |" }
$lines += "", "Live total after the clean-up: **$totalMB MB** (freed $freedMB MB; warn above $WarnMB MB)."
$lines | Write-Host
if ($env:GITHUB_STEP_SUMMARY) { $lines | Add-Content -Path $env:GITHUB_STEP_SUMMARY }

if ($totalMB -gt $WarnMB) {
    Write-Host "::warning::Actions artifact storage is $totalMB MB after the clean-up, above $WarnMB MB: a kind of artifact outside the clean-up list is growing."
}
