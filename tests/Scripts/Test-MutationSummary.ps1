#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/tooling/mutation-summary.ps1 (#11156).
.DESCRIPTION
    Runs the REAL script on a temporary tree. Pins the score formula, the amber answer to a fall (exit 0),
    the red answer to a module that produced no report (exit 1), and the list of modules not ratcheted.

    Run with: pwsh tests/Scripts/Test-MutationSummary.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$script = Join-Path $repoRoot "scripts/tooling/mutation-summary.ps1"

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

function Add-Report {
    param([string]$Root, [string]$Folder, [string[]]$Statuses)
    $dir = Join-Path $Root "$Folder/reports"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $mutants = @($Statuses | ForEach-Object { @{ status = $_ } })
    @{ files = @{ "A.cs" = @{ mutants = $mutants } } } | ConvertTo-Json -Depth 6 |
        Set-Content -LiteralPath (Join-Path $dir "mutation-report.json")
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "mutation-summary-$([guid]::NewGuid().ToString('n'))"
$tests = Join-Path $temp "tests"
$reports = Join-Path $temp "reports"
$baseline = Join-Path $temp "baseline.json"
$savedSummary = $env:GITHUB_STEP_SUMMARY
$savedActions = $env:GITHUB_ACTIONS

try {
    foreach ($module in "Alpha", "Beta", "Gamma") {
        New-Item -ItemType Directory -Force -Path (Join-Path $tests "FlowOS.Tests.Unit.$module.Domain") | Out-Null
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $tests "FlowOS.Tests.Unit.Alpha.Application") | Out-Null
    @{ modules = @{ Alpha = @{ score = 75 }; Beta = @{ score = 90 }; Gamma = @{ score = 90; ratcheted = $false } } } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $baseline

    $env:GITHUB_STEP_SUMMARY = $null
    $env:GITHUB_ACTIONS = "true"

    $list = & pwsh -NoProfile -File $script -List -TestsRoot $tests
    Assert-True ($list -eq '["Alpha","Beta","Gamma"]') "the matrix is the domain test projects only"

    # Alpha: 3 of 4 detected = 75, Ignored and CompileError do not count. Beta: 1 of 2 = 50, under its 90.
    Add-Report $reports "Alpha" "Killed", "Killed", "Timeout", "Survived", "Ignored", "CompileError"
    Add-Report $reports "mutation-Beta" "Killed", "NoCoverage"
    Add-Report $reports "mutation-Gamma" "Killed", "Survived"

    $output = (& pwsh -NoProfile -File $script -ReportRoot $reports -Baseline $baseline -TestsRoot $tests) -join "`n"
    Assert-True ($LASTEXITCODE -eq 0) "a fall below the baseline is amber, not a failure"
    Assert-True ($output -match "::warning .*1 below baseline, 0 without a score; below: Beta 50 < 90") "the fall is named in a warning"
    Assert-True ($output -notmatch "below: .*Alpha") "a score equal to its baseline has not fallen"
    Assert-True ($output -match "not ratcheted: Gamma") "an unratcheted module is listed, not judged"

    Remove-Item -LiteralPath (Join-Path $reports "mutation-Beta") -Recurse -Force
    $output = (& pwsh -NoProfile -File $script -ReportRoot $reports -Baseline $baseline -TestsRoot $tests) -join "`n"
    Assert-True ($LASTEXITCODE -eq 1) "a module with no report fails the run"
    Assert-True ($output -match "no score: Beta") "and is named"

    # #11846: xUnit v3 under VSTest left every mutant alive while Stryker exited 0.
    Add-Report $reports "mutation-Beta" "Survived", "Survived"
    $output = (& pwsh -NoProfile -File $script -ReportRoot $reports -Baseline $baseline -TestsRoot $tests) -join "`n"
    Assert-True ($LASTEXITCODE -eq 1 -and $output -match "no score: Beta") "a report with no detected mutant did not measure"
}
finally {
    $env:GITHUB_STEP_SUMMARY = $savedSummary
    $env:GITHUB_ACTIONS = $savedActions
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { exit 1 }
exit 0
