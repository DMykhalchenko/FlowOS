#Requires -Version 7.0
<#
.SYNOPSIS
    Times every `dev.ps1` step and prints a per-stage summary (flowos-ops#2537).
.DESCRIPTION
    Dot-source this file. `Measure-StepTiming` runs a step's scriptblock under a stopwatch and records
    its name, wall time and outcome; `Write-StepTimingSummary` prints the table once at the end of the
    stage — and on failure too, so a red run still says where the minutes went.

    Why it exists: `dev.ps1 ci` printed only `==> <step>` markers, so the 683 s breakdown behind
    flowos-ops#2537 had to be rebuilt from the GitHub log's timestamps. A stage that reports its own
    cost is what lets the next optimisation measure itself instead of guessing.

    When GITHUB_STEP_SUMMARY is set (GitHub Actions) the same table is appended there as markdown, so it
    shows on the run page without opening the log.

    Covered by tests/Scripts/Test-StepTiming.ps1, which dot-sources THIS file.
#>

$script:StepTimings = [System.Collections.Generic.List[object]]::new()

function Measure-StepTiming {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $status = "ok"
    try {
        & $Action
    }
    catch {
        $status = "FAILED"
        throw
    }
    finally {
        $stopwatch.Stop()
        $script:StepTimings.Add([pscustomobject]@{
                Name    = $Name
                Seconds = [math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
                Status  = $status
            })
    }
}

function Get-StepTimingSummary {
    $steps = @($script:StepTimings)
    $total = ($steps | Measure-Object -Property Seconds -Sum).Sum
    foreach ($step in $steps) {
        $share = if ($total -gt 0) { [math]::Round(100 * $step.Seconds / $total) } else { 0 }
        [pscustomobject]@{
            Name    = $step.Name
            Seconds = $step.Seconds
            Share   = $share
            Status  = $step.Status
        }
    }
}

function Write-StepTimingSummary {
    param([string]$Stage = "")

    $rows = @(Get-StepTimingSummary)
    if ($rows.Count -eq 0) { return }

    $total = ($rows | Measure-Object -Property Seconds -Sum).Sum
    $title = if ($Stage) { "Step timings (stage '$Stage')" } else { "Step timings" }

    Write-Host "==> $title" -ForegroundColor Cyan
    foreach ($row in $rows) {
        $mark = if ($row.Status -eq "ok") { "" } else { "  [$($row.Status)]" }
        Write-Host ("  {0,7:N1}s {1,3}%  {2}{3}" -f $row.Seconds, $row.Share, $row.Name, $mark)
    }
    Write-Host ("  {0,7:N1}s total" -f $total)

    if ($env:GITHUB_STEP_SUMMARY) {
        $lines = @("### $title", "", "| Step | Seconds | Share | Status |", "|---|---:|---:|---|")
        foreach ($row in $rows) {
            $lines += "| $($row.Name -replace '\|', '\|') | $($row.Seconds) | $($row.Share)% | $($row.Status) |"
        }
        $lines += "| **total** | **$total** | | |"
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($lines -join "`n")
    }
}
