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
$script:CurrentStepCounts = $null

# A step that checks things (a linter over N files) says how many it checked and how many failed;
# the summary then shows checked / passed / failed beside the time. `Failed` is nullable on purpose:
# a tool that exited non-zero with output this script could not read has failed an UNKNOWN number of
# files, and printing 0 there would be the one wrong answer. Call it BEFORE a throw, or the count dies
# with the step.
function Write-StepCount {
    param(
        [Parameter(Mandatory = $true)]
        [int]$Checked,
        [Nullable[int]]$Failed = $null,
        # Something worth saying beside the counts that is not one of them, e.g. "23 skipped".
        [string]$Note = ""
    )

    $script:CurrentStepCounts = [pscustomobject]@{ Checked = $Checked; Failed = $Failed; Note = $Note }
}

# Runs a native command with its output still streaming live, and returns the exit code and the lines
# it printed. Same shape as Invoke-DotNetCaptured, and the same trap: the Tee-Object needs an explicit
# sink (Out-Host) or its output folds into this function's return value (#5086).
function Invoke-NativeCaptured {
    param(
        [Parameter(Mandatory = $true)]
        [scriptblock]$Command
    )

    $captured = $null
    & $Command 2>&1 | Tee-Object -Variable captured | Out-Host
    $exitCode = $LASTEXITCODE

    return [pscustomobject]@{
        ExitCode = $exitCode
        Output   = @($captured | ForEach-Object { "$_" })
    }
}

# How many of `Files` (repo-relative) a linter's output names as having a finding. Counts only lines
# that START with a path (or one of the few fixed prefixes the tools use), never a path mentioned inside
# a message: markdownlint's dead-link finding names its TARGET, and that target is not the failing file.
# Returns $null when no line named a known file — the caller must not turn that into 0.
function Get-FailedFileCount {
    param(
        [Parameter(Mandatory = $true)]
        [AllowEmptyCollection()]
        [AllowEmptyString()]
        [string[]]$Output,
        [Parameter(Mandatory = $true)]
        [string[]]$Files,
        [Parameter(Mandatory = $true)]
        [string]$Root
    )

    $known = [System.Collections.Generic.HashSet[string]]::new([string[]]($Files | ForEach-Object { $_ -replace '\\', '/' }), [StringComparer]::Ordinal)
    $failed = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)

    foreach ($raw in $Output) {
        $line = ($raw -replace '\x1b\[[0-9;]*m', '').Trim()
        $path = $null
        if ($line -match '^In (?<p>.+?) line \d+:') { $path = $Matches.p }
        elseif ($line -match '^Would reformat: (?<p>.+)$') { $path = $Matches.p }
        elseif ($line -match '^--> (?<p>.+?):\d+:\d+') { $path = $Matches.p }
        elseif ($line -match '^(?<p>[^\s:]+(?::[\\/][^\s:]*)?)(?::\d+){1,2}:?(\s|$)') { $path = $Matches.p }
        elseif ($line -match '^(?<p>\S+)$') { $path = $Matches.p }
        if (-not $path) { continue }

        # A tool prints the path as given, relative to ITS cwd (stylelint: `../../x.css`) or absolute
        # (eslint, yamllint, ruff). Try it as printed first, then resolved against this location.
        $candidates = @($path)
        $candidates += [System.IO.Path]::GetFullPath($path, (Get-Location).Path)
        foreach ($candidate in $candidates) {
            $relative = if ([System.IO.Path]::IsPathRooted($candidate)) { [System.IO.Path]::GetRelativePath($Root, $candidate) } else { $candidate }
            $relative = ($relative -replace '\\', '/') -replace '^\./', ''
            if ($known.Contains($relative)) { [void]$failed.Add($relative); break }
        }
    }

    if ($failed.Count -eq 0) { return $null }
    return $failed.Count
}

# What a `dotnet test --logger trx` run recorded, read from the TRX files in `Directory`: one file per
# test assembly, each with a <Counters> element and the run's start/finish. Counting from the files
# rather than from the console lines is what makes the numbers whole — the console prints one
# "Passed!/Failed!" line per assembly and, when assemblies fail, names only some of the failing tests.
#
# `Unreadable` counts files that exist but could not be parsed (a runner that crashed mid-write leaves a
# truncated one). They are NOT counted as zero tests: a caller that sees Unreadable > 0 knows the totals
# are a floor.
function Read-TrxSummary {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Directory
    )

    $summary = [pscustomobject]@{
        Files = 0; Unreadable = 0; Total = 0; Executed = 0; Passed = 0; Failed = 0; NotExecuted = 0
        Assemblies = @()
    }
    if (-not (Test-Path -LiteralPath $Directory)) { return $summary }

    $assemblies = [System.Collections.Generic.List[object]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter "*.trx" -Recurse -File) {
        $summary.Files++
        try {
            $xml = [xml](Get-Content -LiteralPath $file.FullName -Raw)
            $ns = [System.Xml.XmlNamespaceManager]::new($xml.NameTable)
            $ns.AddNamespace("t", "http://microsoft.com/schemas/VisualStudio/TeamTest/2010")

            $counters = $xml.SelectSingleNode("//t:ResultSummary/t:Counters", $ns)
            $times = $xml.SelectSingleNode("//t:Times", $ns)
            if ($null -eq $counters -or $null -eq $times) { throw "no <Counters> or <Times>" }

            $method = $xml.SelectSingleNode("//t:TestMethod", $ns)
            $name = if ($method -and $method.codeBase) { [System.IO.Path]::GetFileNameWithoutExtension($method.codeBase) } else { $file.BaseName }

            # error / timeout / aborted are failures too; "passedButRunAborted" is not a pass to count.
            $failed = [int]$counters.failed + [int]$counters.error + [int]$counters.timeout + [int]$counters.aborted
            $seconds = ([datetime]$times.finish - [datetime]$times.start).TotalSeconds

            $summary.Total += [int]$counters.total
            $summary.Executed += [int]$counters.executed
            $summary.Passed += [int]$counters.passed
            $summary.Failed += $failed
            $summary.NotExecuted += [int]$counters.notExecuted
            $assemblies.Add([pscustomobject]@{
                    Name        = $name
                    Seconds     = [math]::Round($seconds, 1)
                    Executed    = [int]$counters.executed
                    Failed      = $failed
                    NotExecuted = [int]$counters.notExecuted
                })
        }
        catch {
            $summary.Unreadable++
        }
    }

    $summary.Assemblies = @($assemblies | Sort-Object -Property Seconds -Descending)
    return $summary
}

# Prints the totals and the slowest assemblies of a test run, reports the counts to the step that is
# running, and adds the slowest assemblies to the GitHub step summary. Call it from INSIDE the test
# step, after the run and before any throw, so a failing run reports its counts too.
function Write-TrxReport {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Directory,
        [int]$Slowest = 5
    )

    $summary = Read-TrxSummary -Directory $Directory
    if ($summary.Files -eq 0) {
        Write-Host "  [tests] no TRX files in $Directory - counts unavailable." -ForegroundColor Yellow
        return
    }

    $notes = @()
    if ($summary.NotExecuted -gt 0) { $notes += "$($summary.NotExecuted) skipped" }
    if ($summary.Unreadable -gt 0) { $notes += "$($summary.Unreadable) unreadable TRX file(s) - totals are a floor" }

    # Executed tests are what was checked; a floor must not read as exact, so with an unreadable file the
    # failure count is unknown rather than the partial one.
    $failed = if ($summary.Unreadable -gt 0 -and $summary.Failed -eq 0) { $null } else { $summary.Failed }
    Write-StepCount -Checked $summary.Executed -Failed $failed -Note ($notes -join " · ")

    Write-Host ("  [tests] {0} executed · {1} passed · {2} failed · {3} not executed - {4} assemblies" -f $summary.Executed, $summary.Passed, $summary.Failed, $summary.NotExecuted, $summary.Files)
    $top = @($summary.Assemblies | Select-Object -First $Slowest)
    foreach ($assembly in $top) {
        Write-Host ("    {0,7:N1}s  {1}  ({2} tests{3})" -f $assembly.Seconds, $assembly.Name, $assembly.Executed, $(if ($assembly.Failed) { ", $($assembly.Failed) failed" } else { "" }))
    }

    if ($env:GITHUB_STEP_SUMMARY -and $top.Count -gt 0) {
        $lines = @("### Slowest test assemblies", "", "| Assembly | Seconds | Tests | Failed |", "|---|---:|---:|---:|")
        foreach ($assembly in $top) { $lines += "| $($assembly.Name) | $($assembly.Seconds) | $($assembly.Executed) | $($assembly.Failed) |" }
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($lines -join "`n")
    }
}

# A step the stage chose not to run, so the table says what did NOT happen instead of leaving a reader
# to infer it from a missing row.
function Write-SkippedStep {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [string]$Reason
    )

    $script:StepTimings.Add([pscustomobject]@{
            Name    = $Name
            Seconds = 0
            Status  = "skipped: $Reason"
        })
}

function Measure-StepTiming {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    $script:CurrentStepCounts = $null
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
        $counts = $script:CurrentStepCounts
        $script:CurrentStepCounts = $null
        $script:StepTimings.Add([pscustomobject]@{
                Name    = $Name
                Seconds = [math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
                Status  = $status
                Counts  = $counts
            })
    }
}

# "checked 41 · passed 41 · failed 0"; failed and passed read "?" when the failing files were not countable.
function Format-StepCount {
    param($Counts)

    if ($null -eq $Counts) { return "" }
    $note = if ($Counts.Note) { " · $($Counts.Note)" } else { "" }
    if ($null -eq $Counts.Failed) { return "checked $($Counts.Checked) · passed ? · failed ?$note" }
    return "checked $($Counts.Checked) · passed $($Counts.Checked - $Counts.Failed) · failed $($Counts.Failed)$note"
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
            Note    = if ($step.Counts) { $step.Counts.Note } else { "" }
            Counts  = Format-StepCount -Counts $step.Counts
            Checked = if ($step.Counts) { "$($step.Counts.Checked)" } else { "" }
            Passed  = if ($null -eq $step.Counts) { "" } elseif ($null -eq $step.Counts.Failed) { "?" } else { "$($step.Counts.Checked - $step.Counts.Failed)" }
            Failed  = if ($null -eq $step.Counts) { "" } elseif ($null -eq $step.Counts.Failed) { "?" } else { "$($step.Counts.Failed)" }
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
        $counts = if ($row.Counts) { "  ($($row.Counts))" } else { "" }
        Write-Host ("  {0,7:N1}s {1,3}%  {2}{3}{4}" -f $row.Seconds, $row.Share, $row.Name, $counts, $mark)
    }
    Write-Host ("  {0,7:N1}s total" -f $total)

    if ($env:GITHUB_STEP_SUMMARY) {
        $lines = @("### $title", "", "| Step | Seconds | Share | Checked | Passed | Failed | Status |", "|---|---:|---:|---:|---:|---:|---|")
        foreach ($row in $rows) {
            $lines += "| $($row.Name -replace '\|', '\|') | $($row.Seconds) | $($row.Share)% | $($row.Checked) | $($row.Passed) | $($row.Failed) | $($row.Status)$(if ($row.Note) { " · $($row.Note)" }) |"
        }
        $lines += "| **total** | **$total** | | | | | |"
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($lines -join "`n")
    }
}
