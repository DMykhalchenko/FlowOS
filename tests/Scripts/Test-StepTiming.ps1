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

# Counts: checked / passed / failed travel with the step that reported them, and only that step.
Measure-StepTiming -Name "lints" -Action { Write-StepCount -Checked 10 -Failed 2 }
Measure-StepTiming -Name "reports nothing" -Action { 1 | Out-Null }
Measure-StepTiming -Name "cannot count" -Action { Write-StepCount -Checked 7 -Failed $null }
$byName = @{}
foreach ($row in @(Get-StepTimingSummary)) { $byName[$row.Name] = $row }
Assert-True ($byName["lints"].Counts -eq "checked 10 · passed 8 · failed 2") "checked/passed/failed are derived from checked and failed"
Assert-True ($byName["reports nothing"].Counts -eq "") "a step that reported no counts shows none (they do not leak from the previous step)"
Assert-True ($byName["cannot count"].Passed -eq "?" -and $byName["cannot count"].Failed -eq "?") "an unknown failure count reads ?, never 0"

$threwWithCounts = $false
try { Measure-StepTiming -Name "fails after counting" -Action { Write-StepCount -Checked 4 -Failed 1; throw "lint" } }
catch { $threwWithCounts = $true }
$failedRow = @(Get-StepTimingSummary) | Where-Object Name -eq "fails after counting"
Assert-True ($threwWithCounts -and $failedRow.Failed -eq "1" -and $failedRow.Status -eq "FAILED") "counts reported before a throw survive the failing step"

# Failing-file counting reads lines that START with a path, never a path mentioned inside a message.
$files = @("docs/a.md", "scripts/x.sh", ".claude/h.py", "wwwroot/a.css", "docs/b.md")
$mixed = @(
    "In /repo/scripts/x.sh line 3:",
    "Would reformat: .claude/h.py",
    "docs/a.md:12:3 MD051/link-fragments dead link docs/b.md#x",
    "  --> wwwroot/a.css:1:2",
    "a message that mentions docs/b.md in passing"
)
Assert-True ((Get-FailedFileCount -Output $mixed -Files $files -Root "/repo") -eq 4) "four failing files counted; a path inside a message is not a failing file"
Assert-True ((Get-FailedFileCount -Output @("", "/repo/docs/a.md", "", "  1:1  error  x", "") -Files $files -Root "/repo") -eq 1) "blank lines in a tool's output (every real tool prints them) do not break the count"
Assert-True ($null -eq (Get-FailedFileCount -Output @("nothing recognisable") -Files $files -Root "/repo")) "output naming no known file counts as unknown (null), not zero"
Assert-True ((Get-FailedFileCount -Output @("/repo/docs/a.md", "  1:1  error  x", "/repo/docs/a.md") -Files $files -Root "/repo") -eq 1) "a file named twice counts once; a bare path line is read (yamllint/eslint shape)"

$run = Invoke-NativeCaptured { & bash -c "echo out; echo err >&2; exit 3" }
Assert-True ($run.ExitCode -eq 3) "Invoke-NativeCaptured returns the native exit code"
Assert-True (($run.Output -contains "out") -and ($run.Output -contains "err")) "Invoke-NativeCaptured returns stdout and stderr lines as plain strings"

# TRX: counts come from the files, not from the console. The fixture mirrors a real
# `dotnet test --logger trx` file (checked against FlowOS.Tests.Unit.Messenger.Domain's, 2026-10-23).
function Initialize-TrxFile {
    param($Dir, $Assembly, $Executed, $Passed, $Failed, $NotExecuted, $Seconds, $ErrorCount = 0)

    $start = [datetime]"2026-10-23T10:00:00Z"
    $finish = $start.AddSeconds($Seconds)
    $total = $Executed + $NotExecuted
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<TestRun id="x" name="r" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="$($start.ToString('o'))" queuing="$($start.ToString('o'))" start="$($start.ToString('o'))" finish="$($finish.ToString('o'))" />
  <TestDefinitions>
    <UnitTest name="a" id="1"><Execution id="2" /><TestMethod codeBase="/repo/tests/$Assembly/bin/Debug/net10.0/$Assembly.dll" className="C" name="a" /></UnitTest>
  </TestDefinitions>
  <ResultSummary outcome="Completed">
    <Counters total="$total" executed="$Executed" passed="$Passed" failed="$Failed" error="$ErrorCount" timeout="0" aborted="0" inconclusive="0" passedButRunAborted="0" notRunnable="0" notExecuted="$NotExecuted" disconnected="0" warning="0" completed="0" inProgress="0" pending="0" />
  </ResultSummary>
</TestRun>
"@
    Set-Content -LiteralPath (Join-Path $Dir "$Assembly.trx") -Value $xml
}

$trxDir = Join-Path ([System.IO.Path]::GetTempPath()) "step-timing-trx-$PID"
New-Item -ItemType Directory -Path $trxDir | Out-Null
try {
    Initialize-TrxFile -Dir $trxDir -Assembly "A.Fast" -Executed 100 -Passed 100 -Failed 0 -NotExecuted 0 -Seconds 2
    Initialize-TrxFile -Dir $trxDir -Assembly "B.Slow" -Executed 50 -Passed 47 -Failed 2 -NotExecuted 1 -Seconds 200 -ErrorCount 1
    Initialize-TrxFile -Dir $trxDir -Assembly "C.Skips" -Executed 10 -Passed 10 -Failed 0 -NotExecuted 4 -Seconds 30
    $trx = Read-TrxSummary -Directory $trxDir
    Assert-True ($trx.Files -eq 3 -and $trx.Unreadable -eq 0) "three TRX files read, none unreadable"
    Assert-True ($trx.Executed -eq 160 -and $trx.NotExecuted -eq 5 -and $trx.Total -eq 165) "executed and not-executed are summed across assemblies"
    Assert-True ($trx.Failed -eq 3) "failed includes the error counter (2 failed + 1 error)"
    Assert-True ($trx.Assemblies[0].Name -eq "B.Slow" -and $trx.Assemblies[0].Seconds -eq 200) "assemblies are named from the test dll and ordered slowest first"

    Set-Content -LiteralPath (Join-Path $trxDir "Truncated.trx") -Value "<TestRun><Times"
    $withBroken = Read-TrxSummary -Directory $trxDir
    Assert-True ($withBroken.Unreadable -eq 1 -and $withBroken.Executed -eq 160) "a truncated TRX is counted as unreadable, not as zero tests and not as a crash"

    $empty = Join-Path $trxDir "none"
    Assert-True ((Read-TrxSummary -Directory $empty).Files -eq 0) "a missing directory reads as no files"

    $null = Measure-StepTiming -Name "tests" -Action {
        Write-TrxReport -Directory $trxDir | Out-Null
    }
    $testsRow = @(Get-StepTimingSummary) | Where-Object Name -eq "tests"
    # 3 failures among 160 executed; the unreadable file makes the totals a floor, but failures were seen.
    Assert-True ($testsRow.Counts -match "^checked 160 · passed 157 · failed 3 · 5 skipped · 1 unreadable") "the step table carries executed / passed / failed and the skipped and unreadable notes ($($testsRow.Counts))"
}
finally {
    Remove-Item -LiteralPath $trxDir -Recurse -Force -ErrorAction SilentlyContinue
}

$summaryFile = Join-Path ([System.IO.Path]::GetTempPath()) "step-timing-test-$PID.md"
try {
    $env:GITHUB_STEP_SUMMARY = $summaryFile
    Write-StepTimingSummary -Stage "test" | Out-Null
    $written = Get-Content -LiteralPath $summaryFile -Raw
    Assert-True ($written -match "\| lints \| [\d.]+ \| \d+% \| 10 \| 8 \| 2 \|") "the markdown table carries checked, passed and failed columns"
    Assert-True ($written -match "\| passes \|" -and $written -match "\| breaks \|.*FAILED") "GITHUB_STEP_SUMMARY gets a markdown table with every step"
}
finally {
    Remove-Item Env:GITHUB_STEP_SUMMARY -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $summaryFile -ErrorAction SilentlyContinue
}

# Failing tests and the slowest ones come out of the same pass over the file. The fixture mirrors a real
# TRX: <Results> first, then the definitions, the counters last (checked against a FlowOS.Tests.Integration.Web
# file, 2026-10-23).
function Initialize-TrxFileWithResult {
    param($Dir, $Assembly, $Results)

    $start = [datetime]"2026-10-23T10:00:00Z"
    $finish = $start.AddSeconds(90)
    $failed = @($Results | Where-Object { $_.Outcome -ne "Passed" }).Count
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<TestRun id="x" name="r" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="$($start.ToString('o'))" queuing="$($start.ToString('o'))" start="$($start.ToString('o'))" finish="$($finish.ToString('o'))" />
  <Results>
$(($Results | ForEach-Object {
    $body = if ($_.Message) { "<Output><ErrorInfo><Message>$([System.Security.SecurityElement]::Escape($_.Message))</Message><StackTrace>$([System.Security.SecurityElement]::Escape($_.Stack))</StackTrace></ErrorInfo></Output>" } else { "<Output><StdOut>noise</StdOut></Output>" }
    "    <UnitTestResult testName=`"$($_.Name)`" duration=`"$($_.Duration)`" outcome=`"$($_.Outcome)`">$body</UnitTestResult>"
}) -join "`n")
  </Results>
  <TestDefinitions>
    <UnitTest name="a" id="1"><Execution id="2" /><TestMethod codeBase="/repo/tests/$Assembly/bin/Debug/net10.0/$Assembly.dll" className="C" name="a" /></UnitTest>
  </TestDefinitions>
  <ResultSummary outcome="Completed">
    <Counters total="$($Results.Count)" executed="$($Results.Count)" passed="$($Results.Count - $failed)" failed="$failed" error="0" timeout="0" aborted="0" inconclusive="0" passedButRunAborted="0" notRunnable="0" notExecuted="0" disconnected="0" warning="0" completed="0" inProgress="0" pending="0" />
  </ResultSummary>
</TestRun>
"@
    Set-Content -LiteralPath (Join-Path $Dir "$Assembly.trx") -Value $xml
}

$detailDir = Join-Path ([System.IO.Path]::GetTempPath()) "step-timing-detail-$PID"
New-Item -ItemType Directory -Path $detailDir | Out-Null
try {
    $stack = "   at Xunit.Assert.Equal(String expected, String actual) in /_/src/Assert.cs:line 12`n   at FlowOS.Tests.Unit.Booking.SeatTests.Cancel_Releases() in /home/runner/work/FlowOS/FlowOS/tests/Unit/Booking/SeatTests.cs:line 42`n   at System.RuntimeMethodHandle.InvokeMethod()"
    Initialize-TrxFileWithResult -Dir $detailDir -Assembly "FlowOS.Tests.Unit.Booking" -Results @(
        @{ Name = "N.SeatTests.Fast"; Duration = "00:00:00.0100000"; Outcome = "Passed" }
        @{ Name = "N.SeatTests.Slow"; Duration = "00:00:07.5000000"; Outcome = "Passed" }
        @{ Name = "N.SeatTests.Cancel_Releases"; Duration = "00:00:00.2000000"; Outcome = "Failed"; Message = "Assert.Equal() Failure`nExpected: 1`nActual:   2 | with a pipe"; Stack = $stack }
        @{ Name = "N.SeatTests.NoFrames"; Duration = "00:00:01.0000000"; Outcome = "Failed"; Message = "boom"; Stack = "   at System.Foo.Bar()" }
    )
    $detail = Read-TrxSummary -Directory $detailDir -Root "/home/runner/work/FlowOS/FlowOS"
    Assert-True ($detail.Failed -eq 2 -and $detail.Failures.Count -eq 2) "both failing tests are listed with the counters' failed total"
    $first = $detail.Failures | Where-Object Name -eq "N.SeatTests.Cancel_Releases"
    Assert-True ($first.Assembly -eq "FlowOS.Tests.Unit.Booking") "a failure names its assembly (read from the definitions that follow the results)"
    Assert-True ($first.Location -eq "tests/Unit/Booking/SeatTests.cs:42") "the location is the first frame under the repository root, repo-relative - not xunit's own /_/src frame"
    Assert-True ($first.Message -eq "Assert.Equal() Failure ⏎ Expected: 1 ⏎ Actual:   2 | with a pipe") "the message is flattened to one line, whitespace trimmed"
    Assert-True (($detail.Failures | Where-Object Name -eq "N.SeatTests.NoFrames").Location -eq "") "a trace with no repository frame has no location, not a guess"
    Assert-True ($detail.Slowest[0].Name -eq "N.SeatTests.Slow" -and $detail.Slowest[0].Seconds -eq 7.5) "the slowest test comes first, in seconds"
    Assert-True ($detail.FailuresTruncated -eq $false) "a short failure list is not marked truncated"

    $capped = Read-TrxSummary -Directory $detailDir -Root "/x" -MaxFailures 1
    Assert-True ($capped.Failed -eq 2 -and $capped.Failures.Count -eq 1 -and $capped.FailuresTruncated) "the list is capped, the total is not, and the cap says so"

    Assert-True ((ConvertTo-MarkdownCell "a | b`nc") -eq 'a \| b c') "a markdown cell loses newlines and escapes pipes"

    $null = Measure-StepTiming -Name "detail tests" -Action { Write-TrxReport -Directory $detailDir | Out-Null }
    $failingStep = $false
    try { Measure-StepTiming -Name "lint that breaks" -Action { throw "markdownlint:`n docs/a.md:3 MD001" } } catch { $failingStep = $true }
    $document = Get-CiSummary -Stage "ci" -ChangeScope "light"
    Assert-True ($document.schemaVersion -eq 1 -and $document.stage -eq "ci" -and $document.changeScope -eq "light") "the summary carries its schema version, stage and change scope"
    Assert-True ($document.outcome -eq "failed") "a recorded FAILED step makes the run outcome failed"
    $broke = $document.steps | Where-Object name -eq "lint that breaks"
    Assert-True ($failingStep -and $broke.status -eq "FAILED" -and $broke.error -eq "markdownlint: ⏎ docs/a.md:3 MD001") "a failed step records why, flattened to one line"
    $lintStep = $document.steps | Where-Object name -eq "lints"
    Assert-True ($lintStep.checked -eq 10 -and $lintStep.failed -eq 2) "a step's checked and failed counts travel into the document"
    Assert-True ($document.tests.failed -eq 2 -and $document.tests.failures.Count -eq 2 -and $document.tests.slowest.Count -ge 1) "the last test run's failures and slowest tests are in the document"

    # headSha: the pull request's head when the workflow passes it, the checked-out commit on a push, unknown otherwise.
    try {
        $env:GITHUB_SHA = "merge111"; $env:GITHUB_EVENT_NAME = "pull_request"; $env:FLOWOS_CI_HEAD_SHA = "head222"
        $onPullRequest = Get-CiSummary -Stage "ci"
        Assert-True ($onPullRequest.run.sha -eq "merge111" -and $onPullRequest.run.headSha -eq "head222") "on a pull request the document names both the test merge and the head"
        Remove-Item Env:FLOWOS_CI_HEAD_SHA; $env:GITHUB_EVENT_NAME = "push"
        Assert-True ((Get-CiSummary -Stage "ci").run.headSha -eq "merge111") "on a push the checked-out commit is the head"
        $env:GITHUB_EVENT_NAME = "pull_request"
        Assert-True ($null -eq (Get-CiSummary -Stage "ci").run.headSha) "a pull request run that was not told its head says it does not know, instead of reporting the merge commit"
    }
    finally {
        Remove-Item Env:GITHUB_SHA, Env:GITHUB_EVENT_NAME, Env:FLOWOS_CI_HEAD_SHA -ErrorAction SilentlyContinue
    }

    # #11149 — coverage is the nightly's field: absent (not zero) on every other run, present with the line figure after the nightly measured it.
    Assert-True (-not (Get-CiSummary -Stage "ci").Contains("coverage")) "a run that measured no coverage has no coverage field, not a zero"
    try {
        $script:CoverageFigure = [ordered]@{ line = 41.5 }
        $nightly = Get-CiSummary -Stage "nightly"
        Assert-True ($nightly.coverage.line -eq 41.5 -and $nightly.schemaVersion -eq 1) "the nightly's figure reaches the document under schemaVersion 1"
    }
    finally {
        $script:CoverageFigure = $null
    }

    $jsonPath = Join-Path $detailDir "out/ci-summary.json"
    Write-CiSummaryFile -Stage "ci" -Path $jsonPath
    $roundTrip = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
    Assert-True ($roundTrip.schemaVersion -eq 1 -and $null -ne $roundTrip.tests.failures[0].location) "the file is valid JSON and keeps the document's shape"
    $bytes = [System.IO.File]::ReadAllBytes($jsonPath)
    Assert-True (-not ($bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB)) "the JSON file has no byte-order mark (a reader's parser would choke on it)"
}
finally {
    Remove-Item -LiteralPath $detailDir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All step-timing assertions passed." -ForegroundColor Green
