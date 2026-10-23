#Requires -Version 7.0
<#
.SYNOPSIS
    Validates the per-step timing helper dev.ps1 uses (flowos-ops#2537).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/step-timing.ps1. Pins the three properties a regression would
    break silently: a step's output still reaches the caller (Invoke-Step's callers rely on it), a
    failing step is recorded as FAILED and its exception still propagates, and the GitHub step summary
    is written only when GITHUB_STEP_SUMMARY is set.

    Run with: pwsh tests/Scripts/Test-StepTiming.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/step-timing.ps1")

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

$returned = Measure-StepTiming -Name "passes" -Action { "value" }
Assert-True ($returned -eq "value") "a step's output still reaches the caller"

$threw = $false
try { Measure-StepTiming -Name "breaks" -Action { throw "boom" } }
catch { $threw = $_.Exception.Message -eq "boom" }
Assert-True $threw "a failing step's exception propagates unchanged"

$rows = @(Get-StepTimingSummary)
Assert-True ($rows.Count -eq 2) "both steps were recorded, including the failed one"
Assert-True ($rows[0].Name -eq "passes" -and $rows[0].Status -eq "ok") "the passing step is recorded ok, in execution order"
Assert-True ($rows[1].Name -eq "breaks" -and $rows[1].Status -eq "FAILED") "the failing step is recorded FAILED"

Measure-StepTiming -Name "sleeps" -Action { Start-Sleep -Milliseconds 300 }
$sleeps = @(Get-StepTimingSummary) | Where-Object Name -eq "sleeps"
Assert-True ($sleeps.Seconds -ge 0.3) "wall time is measured, not just counted"

$summaryFile = Join-Path ([System.IO.Path]::GetTempPath()) "step-timing-test-$PID.md"
try {
    $env:GITHUB_STEP_SUMMARY = $summaryFile
    Write-StepTimingSummary -Stage "test" | Out-Null
    $written = Get-Content -LiteralPath $summaryFile -Raw
    Assert-True ($written -match "\| passes \|" -and $written -match "\| breaks \|.*FAILED") "GITHUB_STEP_SUMMARY gets a markdown table with every step"
}
finally {
    Remove-Item Env:GITHUB_STEP_SUMMARY -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $summaryFile -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All step-timing assertions passed." -ForegroundColor Green
