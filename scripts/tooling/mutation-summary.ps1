#Requires -Version 7.0
<#
.SYNOPSIS
    Compares the weekly mutation reports with config/quality/mutation-baseline.json (#11156).
.DESCRIPTION
    A module is every `tests/Unit/FlowOS.Tests.Unit.<Module>.Domain` project. The score is the one Stryker
    prints: (Killed + Timeout) / (Killed + Timeout + Survived + NoCoverage).

    A score below its baseline is a warning (amber), not a failure; raising a baseline is a normal PR.
    A module with no report, or with a report where no mutant was detected, did not measure, and that IS a failure: the exit code is 1.

    -List prints the module names as a JSON array (the workflow matrix) and does nothing else.

    Covered by tests/Scripts/Test-MutationSummary.ps1.
.EXAMPLE
    pwsh scripts/tooling/mutation-summary.ps1 -ReportRoot artifacts/mutation
#>
param(
    [string]$ReportRoot,
    [string]$Baseline,
    [string]$TestsRoot,
    [switch]$List
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
if (-not $ReportRoot) { $ReportRoot = Join-Path $repoRoot "artifacts/mutation" }
if (-not $Baseline) { $Baseline = Join-Path $repoRoot "config/quality/mutation-baseline.json" }
if (-not $TestsRoot) { $TestsRoot = Join-Path $repoRoot "tests/Unit" }

$modules = @(Get-ChildItem -LiteralPath $TestsRoot -Directory -Filter "FlowOS.Tests.Unit.*.Domain" |
        ForEach-Object { $_.Name -replace '^FlowOS\.Tests\.Unit\.', '' -replace '\.Domain$', '' } |
        Sort-Object)

if ($modules.Count -eq 0) { throw "No domain unit-test project under $TestsRoot." }

if ($List) {
    ConvertTo-Json -InputObject $modules -Compress
    exit 0
}

function Get-MutationScore {
    param([string]$Path)

    $report = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable
    $statuses = @(foreach ($file in $report.files.Values) { foreach ($mutant in $file.mutants) { $mutant.status } })
    $detected = @($statuses | Where-Object { $_ -in "Killed", "Timeout" }).Count
    $undetected = @($statuses | Where-Object { $_ -in "Survived", "NoCoverage" }).Count
    # Not one mutant detected is a run that never reached the tests, not a 0 % score (#11846: it exits 0).
    if ($detected -eq 0) { return $null }
    return [math]::Round(100.0 * $detected / ($detected + $undetected), 2)
}

$config = Get-Content -LiteralPath $Baseline -Raw | ConvertFrom-Json -AsHashtable
$rows = [System.Collections.Generic.List[object]]::new()
$fallen = @(); $missing = @(); $unratcheted = @(); $unrecorded = @()

foreach ($module in $modules) {
    $report = $null
    foreach ($folder in $module, "mutation-$module") {
        $dir = Join-Path $ReportRoot $folder
        if (Test-Path -LiteralPath $dir) {
            $report = Get-ChildItem -LiteralPath $dir -Recurse -File -Filter "mutation-report.json" | Select-Object -First 1
        }
        if ($report) { break }
    }

    $entry = $config.modules[$module]
    $score = if ($report) { Get-MutationScore -Path $report.FullName } else { $null }
    $floor = if ($entry) { [double]$entry.score } else { $null }
    $ratcheted = $entry -and ($entry.ratcheted -ne $false)

    $state = if ($null -eq $score) { $missing += $module; "no score" }
    elseif (-not $entry) { $unrecorded += $module; "no baseline" }
    elseif (-not $ratcheted) { $unratcheted += $module; "not ratcheted" }
    elseif ($score -lt $floor) { $fallen += "$module $score < $floor"; "BELOW" }
    else { "ok" }

    $rows.Add([pscustomobject]@{ Module = $module; Score = $score; Baseline = $floor; State = $state })
}

$culture = [cultureinfo]::InvariantCulture
function Format-Score { param($Value) if ($null -eq $Value) { "-" } else { ([double]$Value).ToString("0.00", $culture) } }

$summary = "Mutation: $($modules.Count) modules, $($fallen.Count) below baseline, $($missing.Count) without a score"
if ($fallen) { $summary += "; below: $($fallen -join ', ')" }
if ($missing) { $summary += "; no score: $($missing -join ', ')" }
if ($unrecorded) { $summary += "; no baseline: $($unrecorded -join ', ')" }
if ($unratcheted) { $summary += "; not ratcheted: $($unratcheted -join ', ')" }

Write-Host ($rows | Format-Table -AutoSize | Out-String)
Write-Host $summary

if ($env:GITHUB_STEP_SUMMARY) {
    $markdown = @($summary, "", "| Module | Score | Baseline | State |", "|---|---|---|---|")
    $markdown += foreach ($row in $rows) { "| $($row.Module) | $(Format-Score $row.Score) | $(Format-Score $row.Baseline) | $($row.State) |" }
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $markdown
}

if ($env:GITHUB_ACTIONS) {
    $level = if ($fallen -or $missing -or $unrecorded) { "warning" } else { "notice" }
    Write-Host "::$level title=Mutation testing::$summary"
}

exit ($missing ? 1 : 0)
