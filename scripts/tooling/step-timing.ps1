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
$script:LastTrxSummary = $null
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
# it printed. The Tee-Object needs an explicit sink (Out-Host) or its output folds into this function's
# return value (#5086).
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

# What a `dotnet test --report-trx` run recorded, read from the TRX files in `Directory`: one file per
# test assembly, each with a <Counters> element and the run's start/finish. Counting from the files
# rather than from the console lines is what makes the numbers whole — the console prints one
# "Passed!/Failed!" line per assembly and, when assemblies fail, names only some of the failing tests.
#
# `Unreadable` counts files that exist but could not be parsed (a runner that crashed mid-write leaves a
# truncated one). They are NOT counted as zero tests: a caller that sees Unreadable > 0 knows the totals
# are a floor.
#
# Each file is read once, as a stream: a TRX of a container-backed assembly is tens of megabytes (it
# carries every test's captured output), and a DOM of 68 of them is memory spent to read four attributes.
# The same pass collects what the run's readers need to know beyond the counts — the failing tests with
# their message and the first stack frame in this repository, and the slowest tests — so the summary
# never needs a second look at the files.
function Read-TrxSummary {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Directory,
        # Repository root, to turn a stack frame's absolute path into a repo-relative one.
        [string]$Root = (Get-Location).Path,
        [int]$SlowestTests = 10,
        # A failing run can fail thousands of tests for one cause; the first of them say what it is.
        [int]$MaxFailures = 50
    )

    $summary = [pscustomobject]@{
        Files = 0; Unreadable = 0; Total = 0; Executed = 0; Passed = 0; Failed = 0; NotExecuted = 0
        Assemblies = @(); Failures = @(); FailuresTruncated = $false; Slowest = @()
    }
    if (-not (Test-Path -LiteralPath $Directory)) { return $summary }

    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.IgnoreWhitespace = $true
    $failureOutcomes = @("Failed", "Error", "Timeout", "Aborted")
    $invariant = [System.Globalization.CultureInfo]::InvariantCulture

    $assemblies = [System.Collections.Generic.List[object]]::new()
    $failures = [System.Collections.Generic.List[object]]::new()
    $slowest = [System.Collections.Generic.List[object]]::new()
    $failureTotal = 0

    foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter "*.trx" -Recurse -File) {
        $summary.Files++
        $reader = $null
        try {
            $reader = [System.Xml.XmlReader]::Create($file.FullName, $settings)
            $counters = $null; $start = $null; $finish = $null; $codeBase = $null
            $fileFailures = [System.Collections.Generic.List[object]]::new()
            $fileSlowest = [System.Collections.Generic.List[object]]::new()

            while ($reader.Read()) {
                if ($reader.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
                switch ($reader.LocalName) {
                    "UnitTestResult" {
                        $outcome = $reader.GetAttribute("outcome")
                        $seconds = [timespan]::Parse($reader.GetAttribute("duration"), $invariant).TotalSeconds
                        $testName = $reader.GetAttribute("testName")

                        if ($fileSlowest.Count -lt $SlowestTests -or $seconds -gt $fileSlowest[-1].Seconds) {
                            $fileSlowest.Add([pscustomobject]@{ Name = $testName; Seconds = [math]::Round($seconds, 2) })
                            $fileSlowest = [System.Collections.Generic.List[object]]::new(
                                [object[]]@($fileSlowest | Sort-Object -Property Seconds -Descending | Select-Object -First $SlowestTests))
                        }

                        if ($outcome -in $failureOutcomes) {
                            $failureTotal++
                            if ($fileFailures.Count -lt $MaxFailures) {
                                $element = [System.Xml.Linq.XElement]::Load($reader.ReadSubtree())
                                $ns = $element.Name.Namespace
                                $message = $element.Element($ns + "Output")?.Element($ns + "ErrorInfo")?.Element($ns + "Message")?.Value
                                $stack = $element.Element($ns + "Output")?.Element($ns + "ErrorInfo")?.Element($ns + "StackTrace")?.Value
                                $fileFailures.Add([pscustomobject]@{
                                        Name     = $testName
                                        Outcome  = $outcome
                                        Message  = Format-FailureMessage -Message $message
                                        Location = Get-FailureLocation -Trace $stack -Root $Root
                                    })
                            }
                        }
                    }
                    "TestMethod" { if (-not $codeBase) { $codeBase = $reader.GetAttribute("codeBase") } }
                    "Times" { $start = $reader.GetAttribute("start"); $finish = $reader.GetAttribute("finish") }
                    "Counters" {
                        $counters = @{
                            total = [int]$reader.GetAttribute("total"); executed = [int]$reader.GetAttribute("executed")
                            passed = [int]$reader.GetAttribute("passed"); notExecuted = [int]$reader.GetAttribute("notExecuted")
                            # error / timeout / aborted are failures too; "passedButRunAborted" is not a pass to count.
                            failed = [int]$reader.GetAttribute("failed") + [int]$reader.GetAttribute("error") +
                            [int]$reader.GetAttribute("timeout") + [int]$reader.GetAttribute("aborted")
                        }
                    }
                }
            }
            if ($null -eq $counters -or -not $start -or -not $finish) { throw "no <Counters> or <Times>" }

            $name = if ($codeBase) { [System.IO.Path]::GetFileNameWithoutExtension($codeBase) } else { $file.BaseName }
            $elapsed = ([datetime]$finish - [datetime]$start).TotalSeconds

            $summary.Total += $counters.total
            $summary.Executed += $counters.executed
            $summary.Passed += $counters.passed
            $summary.Failed += $counters.failed
            $summary.NotExecuted += $counters.notExecuted
            $assemblies.Add([pscustomobject]@{
                    Name        = $name
                    Seconds     = [math]::Round($elapsed, 1)
                    Executed    = $counters.executed
                    Failed      = $counters.failed
                    NotExecuted = $counters.notExecuted
                })
            foreach ($f in $fileFailures) { $failures.Add([pscustomobject]@{ Assembly = $name; Name = $f.Name; Outcome = $f.Outcome; Message = $f.Message; Location = $f.Location }) }
            foreach ($t in $fileSlowest) { $slowest.Add([pscustomobject]@{ Assembly = $name; Name = $t.Name; Seconds = $t.Seconds }) }
        }
        catch {
            $summary.Unreadable++
        }
        finally {
            if ($reader) { $reader.Dispose() }
        }
    }

    $summary.Assemblies = @($assemblies | Sort-Object -Property Seconds -Descending)
    $summary.Failures = @($failures | Select-Object -First $MaxFailures)
    $summary.FailuresTruncated = $failureTotal -gt $summary.Failures.Count
    $summary.Slowest = @($slowest | Sort-Object -Property Seconds -Descending | Select-Object -First $SlowestTests)
    return $summary
}

# A failure's message is the part a reader scans: the first lines, never the whole assertion dump.
function Format-FailureMessage {
    param([AllowNull()][string]$Message, [int]$Limit = 600)

    if ([string]::IsNullOrWhiteSpace($Message)) { return "" }
    $flat = (($Message -split "\r?\n" | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -First 4) -join " ⏎ ")
    if ($flat.Length -gt $Limit) { return $flat.Substring(0, $Limit - 1) + "…" }
    return $flat
}

# The first stack frame that is this repository's own code, as `path:line` relative to the repo root.
# xunit's assertion frames come first and name a package (`/_/src/Assert.cs`, a deterministic-build
# path that also contains `/src/`), so "looks like src/" is not the test: the path must sit under the
# repository root. Empty when the trace carries no such frame (a Release build has no file information).
function Get-FailureLocation {
    param([AllowNull()][string]$Trace, [Parameter(Mandatory = $true)][string]$Root)

    if ([string]::IsNullOrWhiteSpace($Trace)) { return "" }
    $prefix = ($Root -replace '\\', '/').TrimEnd('/') + "/"
    foreach ($frame in ($Trace -split "\r?\n")) {
        if ($frame -notmatch ' in (?<file>.+?):line (?<line>\d+)\s*$') { continue }
        $path = $Matches.file -replace '\\', '/'
        if ($path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            return "$($path.Substring($prefix.Length)):$($Matches.line)"
        }
    }
    return ""
}

# Prints the totals and the slowest assemblies of a test run, reports the counts to the step that is
# running, and adds the slowest assemblies to the GitHub step summary. Call it from INSIDE the test
# step, after the run and before any throw, so a failing run reports its counts too.
# #13519 - why tests were skipped, counted by reason: a suite that skips two thirds of itself reads as green unless the run says why.
# xunit writes a skip's reason into the result's StdOut.
function Write-TrxSkipReasons {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Directory
    )

    $reasons = foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter "*.trx" -File -Recurse -ErrorAction SilentlyContinue) {
        try { $xml = [xml](Get-Content -LiteralPath $file.FullName -Raw) }
        catch {
            Write-Host "  [tests] $($file.Name) is unreadable - its skip reasons are missing." -ForegroundColor Yellow
            continue
        }
        foreach ($result in $xml.SelectNodes("//*[local-name()='UnitTestResult' and @outcome='NotExecuted']")) {
            $reason = $result.SelectSingleNode("*[local-name()='Output']/*[local-name()='StdOut']")
            if ($reason) { $reason.InnerText.Trim() } else { "(no reason given)" }
        }
    }
    $groups = @($reasons | Group-Object | Sort-Object Count -Descending)
    if ($groups.Count -eq 0) { return }

    Write-Host "  [tests] skipped, by reason:"
    foreach ($group in $groups) { Write-Host ("    {0,4}  {1}" -f $group.Count, $group.Name) }

    if ($env:GITHUB_STEP_SUMMARY) {
        $lines = @("### Skipped tests by reason", "", "| Count | Reason |", "|---|---|")
        foreach ($group in $groups) { $lines += "| $($group.Count) | $(ConvertTo-MarkdownCell $group.Name 240) |" }
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($lines + "")
    }
}

function Write-TrxReport {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Directory,
        [int]$Slowest = 5
    )

    $summary = Read-TrxSummary -Directory $Directory -Root (Get-Location).Path
    $script:LastTrxSummary = $summary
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
        $lines = @()
        # The failures come first: a red run is opened to find out what broke, not how long it took.
        if ($summary.Failures.Count -gt 0) {
            $lines += @("### Failed tests ($($summary.Failed))", "", "| Test | Where | Message |", "|---|---|---|")
            foreach ($failure in ($summary.Failures | Select-Object -First 20)) {
                $lines += "| $(ConvertTo-MarkdownCell $failure.Name 120) | $(ConvertTo-MarkdownCell $failure.Location 80) | $(ConvertTo-MarkdownCell $failure.Message 240) |"
            }
            $more = $summary.Failed - [math]::Min(20, $summary.Failures.Count)
            if ($more -gt 0) { $lines += @("", "…and $more more (the first $($summary.Failures.Count) are in the ``ci-summary`` artifact).") }
            $lines += ""
        }
        $lines += @("### Slowest test assemblies", "", "| Assembly | Seconds | Tests | Failed |", "|---|---:|---:|---:|")
        foreach ($assembly in $top) { $lines += "| $($assembly.Name) | $($assembly.Seconds) | $($assembly.Executed) | $($assembly.Failed) |" }
        $lines += @("", "### Slowest tests", "", "| Test | Assembly | Seconds |", "|---|---|---:|")
        foreach ($test in $summary.Slowest) {
            # The assembly has its own column; its name is the shared prefix of every test in it.
            $shortName = $test.Name -replace ('^' + [regex]::Escape($test.Assembly) + '\.'), ''
            $lines += "| $(ConvertTo-MarkdownCell $shortName 120) | $($test.Assembly) | $($test.Seconds) |"
        }
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value ($lines -join "`n")
    }
}

# A table cell is one line and cannot hold a pipe; a test name or a message can hold both.
function ConvertTo-MarkdownCell {
    param([AllowNull()][string]$Text, [int]$Limit = 200)

    if ([string]::IsNullOrEmpty($Text)) { return "" }
    $cell = ($Text -replace '\r?\n', ' ') -replace '\|', '\|'
    if ($cell.Length -gt $Limit) { $cell = $cell.Substring(0, $Limit - 1) + "…" }
    return $cell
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
    $failure = ""
    try {
        & $Action
    }
    catch {
        $status = "FAILED"
        $failure = Format-FailureMessage -Message $_.Exception.Message -Limit 300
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
                Error   = $failure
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
    param([string]$Stage = "", [string]$ChangeScope = "")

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

    Write-CiSummaryFile -Stage $Stage -ChangeScope $ChangeScope
}

# The machine-readable twin of the tables above (flowos-ops#2537): the same facts as one JSON document,
# so a reader that is not a person — the daemon building a chat card, a dashboard — takes them from
# the run instead of scraping a log. One shape, many renderers: the job summary above is one of them.
#
# `schemaVersion` is part of the contract. Adding a field keeps it; renaming, removing or re-typing one
# raises it, because a reader pinned to the old shape would otherwise read a wrong number, not an error.
$script:CiSummarySchemaVersion = 1

function Get-CiSummary {
    param(
        [string]$Stage = "",
        [string]$ChangeScope = ""
    )

    $rows = @(Get-StepTimingSummary)
    $source = @($script:StepTimings)
    $steps = for ($i = 0; $i -lt $rows.Count; $i++) {
        $row = $rows[$i]
        $counts = $source[$i].Counts
        [ordered]@{
            name    = $row.Name
            seconds = $row.Seconds
            status  = $row.Status
            checked = if ($counts) { $counts.Checked } else { $null }
            failed  = if ($counts) { $counts.Failed } else { $null }
            note    = if ($row.Note) { $row.Note } else { $null }
            error   = if ($source[$i].Error) { $source[$i].Error } else { $null }
        }
    }

    $trx = $script:LastTrxSummary
    $tests = if ($null -eq $trx -or $trx.Files -eq 0) { $null } else {
        [ordered]@{
            executed          = $trx.Executed
            passed            = $trx.Passed
            failed            = $trx.Failed
            notExecuted       = $trx.NotExecuted
            unreadableFiles   = $trx.Unreadable
            assemblies        = @($trx.Assemblies | ForEach-Object { [ordered]@{ name = $_.Name; seconds = $_.Seconds; executed = $_.Executed; failed = $_.Failed } })
            failures          = @($trx.Failures | ForEach-Object { [ordered]@{ assembly = $_.Assembly; name = $_.Name; outcome = $_.Outcome; message = $_.Message; location = $_.Location } })
            failuresTruncated = $trx.FailuresTruncated
            slowest           = @($trx.Slowest | ForEach-Object { [ordered]@{ assembly = $_.Assembly; name = $_.Name; seconds = $_.Seconds } })
        }
    }

    # Where the run happened. Empty outside GitHub Actions; the fields are what a reader needs to find
    # the run again, not a second copy of GitHub's own record.
    # `sha` is what the runner checked out: for a pull request that is GitHub's test merge of the head into
    # the base, a commit that exists nowhere else. A check names the HEAD, so the workflow passes it in;
    # on a push the checked-out commit is the head already.
    $headSha = if ($env:FLOWOS_CI_HEAD_SHA) { $env:FLOWOS_CI_HEAD_SHA } elseif ($env:GITHUB_EVENT_NAME -eq "push" -and $env:GITHUB_SHA) { $env:GITHUB_SHA } else { $null }
    $pullRequest = if ($env:GITHUB_REF -match '^refs/pull/(?<n>\d+)/') { [int]$Matches.n } else { $null }
    $runUrl = if ($env:GITHUB_SERVER_URL -and $env:GITHUB_REPOSITORY -and $env:GITHUB_RUN_ID) {
        "$($env:GITHUB_SERVER_URL)/$($env:GITHUB_REPOSITORY)/actions/runs/$($env:GITHUB_RUN_ID)"
    }
    else { $null }

    $document = [ordered]@{
        schemaVersion = $script:CiSummarySchemaVersion
        generatedAt   = [datetime]::UtcNow.ToString("o")
        stage         = $Stage
        changeScope   = if ($ChangeScope) { $ChangeScope } else { $null }
        outcome       = if (@($rows | Where-Object Status -eq "FAILED").Count -gt 0) { "failed" } else { "passed" }
        totalSeconds  = [math]::Round((($rows | Measure-Object -Property Seconds -Sum).Sum), 1)
        run           = [ordered]@{
            repository  = if ($env:GITHUB_REPOSITORY) { $env:GITHUB_REPOSITORY } else { $null }
            runId       = if ($env:GITHUB_RUN_ID) { $env:GITHUB_RUN_ID } else { $null }
            runAttempt  = if ($env:GITHUB_RUN_ATTEMPT) { [int]$env:GITHUB_RUN_ATTEMPT } else { $null }
            event       = if ($env:GITHUB_EVENT_NAME) { $env:GITHUB_EVENT_NAME } else { $null }
            ref         = if ($env:GITHUB_REF) { $env:GITHUB_REF } else { $null }
            sha         = if ($env:GITHUB_SHA) { $env:GITHUB_SHA } else { $null }
            headSha     = $headSha
            pullRequest = $pullRequest
            url         = $runUrl
        }
        steps         = @($steps)
        tests         = $tests
    }
    # Only the nightly stage measures coverage (#11149); the field is absent, never zero, on every other run.
    if ($script:CoverageFigure) { $document["coverage"] = $script:CoverageFigure }
    return $document
}

# Writes the document next to the other run artifacts. Never throws: a summary that cannot be written
# must not turn a green run red, and a red one is already saying what it needs to.
function Write-CiSummaryFile {
    param(
        [string]$Stage = "",
        [string]$ChangeScope = "",
        [string]$Path = $(if ($env:FLOWOS_CI_SUMMARY_PATH) { $env:FLOWOS_CI_SUMMARY_PATH } else { Join-Path "artifacts" "ci-summary.json" })
    )

    try {
        $summary = Get-CiSummary -Stage $Stage -ChangeScope $ChangeScope
        $directory = Split-Path -Parent $Path
        if ($directory -and -not (Test-Path -LiteralPath $directory)) {
            New-Item -ItemType Directory -Path $directory -Force | Out-Null
        }
        $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
    }
    catch {
        Write-Host "  [summary] ci-summary.json was not written: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}
