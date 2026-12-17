#Requires -Version 7.0
<#
.SYNOPSIS
    Turns the output of one net11 canary run into a report: compile errors, warnings by code, failing tests by cause,
    and the delta to the previous run (#11160).
.DESCRIPTION
    Input is what `./dev.ps1 canary` already captured: the text of the build and the TRX files of the test run.
    MSBuild prints the same diagnostic once per project that compiles a file and once more per target framework, so a
    diagnostic is counted by (file, line, code, message), never by the line it appeared on.

    A failing test is grouped by its CAUSE: the first line of the failure message with numbers, guids and quoted values
    taken out, so a hundred tests that fail on one removed API are one row with a count, not a hundred rows.

    Writes <Out>/net11-canary.json and <Out>/net11-canary.md; the markdown is also appended to $env:GITHUB_STEP_SUMMARY
    when that is set. The exit code is always 0 for a report that was written: the canary is not a gate, the numbers are
    the product. It exits 1 only when nothing could be read at all (no build log), because a night with no figure must
    not look like a night with a good one.

    Covered by tests/Scripts/Test-Net11CanaryReport.ps1.
.EXAMPLE
    pwsh scripts/tooling/net11-canary-report.ps1 -BuildLog artifacts/net11-build.log -TrxDirectory artifacts/net11-test-results -Out artifacts
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$BuildLog,
    [string]$TrxDirectory,
    [string]$Previous,
    [string]$Out = "artifacts",
    [string]$BuildExitCode = "",
    [string]$TestExitCode = ""
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $BuildLog)) {
    Write-Host "net11 canary: no build log at $BuildLog - nothing to report." -ForegroundColor Red
    exit 1
}

# `path(12,34): error CS0001: text [project]` and the same with `warning`. A diagnostic without a position
# (`error NU1103: …`, `MSBUILD : error MSB1009`) has no (line,col): the file part is then whatever precedes the colon.
$diagnostic = [regex]'(?m)^\s*(?<file>[^\r\n(]*?)(?:\((?<line>\d+),\d+(?:,\d+,\d+)?\))?\s*:\s*(?<sev>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<msg>[^\r\n]*?)(?:\s+\[[^\]\r\n]+\])?\s*$'

$seen = [System.Collections.Generic.HashSet[string]]::new()
$errors = [System.Collections.Generic.List[object]]::new()
$warningByCode = @{}

foreach ($m in $diagnostic.Matches((Get-Content -LiteralPath $BuildLog -Raw))) {
    $file = $m.Groups["file"].Value.Trim() -replace '\\', '/'
    $key = "$($m.Groups['sev'].Value)|$file|$($m.Groups['line'].Value)|$($m.Groups['code'].Value)|$($m.Groups['msg'].Value)"
    if (-not $seen.Add($key)) { continue }

    $code = $m.Groups["code"].Value
    if ($m.Groups["sev"].Value -eq "error") {
        $errors.Add([pscustomobject]@{
                code    = $code
                file    = $file
                line    = $m.Groups["line"].Value
                message = $m.Groups["msg"].Value
            })
    }
    else {
        $warningByCode[$code] = 1 + [int]$warningByCode[$code]
    }
}

# --- failing tests, by cause -------------------------------------------------------------------------------------
$tests = [ordered]@{ total = 0; passed = 0; failed = 0; read = $false }
$causes = @{}

if ($TrxDirectory -and (Test-Path -LiteralPath $TrxDirectory)) {
    foreach ($trx in Get-ChildItem -LiteralPath $TrxDirectory -Filter "*.trx" -File -Recurse) {
        $xml = [xml](Get-Content -LiteralPath $trx.FullName -Raw)
        $ns = [System.Xml.XmlNamespaceManager]::new($xml.NameTable)
        $ns.AddNamespace("t", "http://microsoft.com/schemas/VisualStudio/TeamTest/2010")
        $tests.read = $true

        $counters = $xml.SelectSingleNode("//t:ResultSummary/t:Counters", $ns)
        if ($counters) {
            $tests.total += [int]$counters.total
            $tests.passed += [int]$counters.passed
            $tests.failed += [int]$counters.failed
        }

        foreach ($result in $xml.SelectNodes("//t:UnitTestResult[@outcome='Failed']", $ns)) {
            $message = $result.SelectSingleNode("t:Output/t:ErrorInfo/t:Message", $ns)
            $first = if ($message) { ($message.InnerText -split "\r?\n" | Where-Object { $_.Trim() } | Select-Object -First 1) } else { "(no message)" }
            $cause = ($first.Trim() -replace '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}', '<guid>' -replace '\d+', '<n>' -replace '"[^"]*"', '"…"' -replace "'[^']*'", "'…'")
            if ($cause.Length -gt 160) { $cause = $cause.Substring(0, 160) + "…" }
            if (-not $causes.ContainsKey($cause)) { $causes[$cause] = [System.Collections.Generic.List[string]]::new() }
            $causes[$cause].Add($result.testName)
        }
    }
}

$warningTotal = ($warningByCode.Values | Measure-Object -Sum).Sum
if ($null -eq $warningTotal) { $warningTotal = 0 }

$report = [ordered]@{
    generatedAt = (Get-Date).ToUniversalTime().ToString("o")
    sdk         = (& dotnet --version 2>$null)
    buildExit   = $BuildExitCode
    testExit    = $TestExitCode
    errors      = @{ count = $errors.Count; items = @($errors | Select-Object -First 50) }
    warnings    = @{
        count  = [int]$warningTotal
        byCode = [ordered]@{}
    }
    tests       = $tests
    failuresByCause = @($causes.GetEnumerator() | Sort-Object { $_.Value.Count } -Descending | ForEach-Object {
            [ordered]@{ cause = $_.Key; count = $_.Value.Count; examples = @($_.Value | Select-Object -First 3) }
        })
}
foreach ($entry in ($warningByCode.GetEnumerator() | Sort-Object Value -Descending)) {
    $report.warnings.byCode[$entry.Key] = $entry.Value
}

# --- delta to the previous run -----------------------------------------------------------------------------------
function Format-Delta {
    param([int]$Now, $Before)
    if ($null -eq $Before) { return "$Now" }
    $d = $Now - [int]$Before
    if ($d -eq 0) { return "$Now (±0)" }
    return "$Now ($(if ($d -gt 0) { '+' })$d)"
}

$prev = $null
if ($Previous -and (Test-Path -LiteralPath $Previous)) {
    $prev = Get-Content -LiteralPath $Previous -Raw | ConvertFrom-Json -AsHashtable
}

$md = [System.Text.StringBuilder]::new()
[void]$md.AppendLine("## net11 canary (#11160) - not a gate")
[void]$md.AppendLine()
[void]$md.AppendLine("SDK $($report.sdk). Production stays on net10; this run only shows the net11 debt shrinking or growing.")
[void]$md.AppendLine()
[void]$md.AppendLine("| | now (vs previous run) |")
[void]$md.AppendLine("|---|---|")
[void]$md.AppendLine("| compile errors | $(Format-Delta $errors.Count (${prev}?.errors?['count'])) |")
[void]$md.AppendLine("| warnings (distinct) | $(Format-Delta ([int]$warningTotal) (${prev}?.warnings?['count'])) |")
if ($tests.read) {
    [void]$md.AppendLine("| tests failed / total | $(Format-Delta $tests.failed (${prev}?.tests?['failed'])) / $($tests.total) |")
}
else {
    [void]$md.AppendLine("| tests | not run - $(if ($errors.Count -gt 0) { 'the build did not compile' } else { 'no TRX was written' }) |")
}
[void]$md.AppendLine()

if ($errors.Count -gt 0) {
    # One row per code and message with a count: a restore conflict repeats once per project, a removed API once per use.
    [void]$md.AppendLine("### Compile errors")
    $groups = $errors | Group-Object { "$($_.code)|$($_.message)" } | Sort-Object Count -Descending | Select-Object -First 30
    foreach ($g in $groups) {
        $e = $g.Group[0]
        $where = if ($e.file -and $e.line) { "$($e.file):$($e.line)" } elseif ($e.file) { $e.file } else { "" }
        $text = if ($e.message.Length -gt 200) { $e.message.Substring(0, 200) + "…" } else { $e.message }
        [void]$md.AppendLine("- ``$($e.code)`` x$($g.Count) - $text $(if ($where) { '(e.g. ' + (Split-Path $where -Leaf) + ')' })")
    }
    [void]$md.AppendLine()
}

if ($report.warnings.byCode.Count -gt 0) {
    [void]$md.AppendLine("### Warnings by code")
    [void]$md.AppendLine("| code | count | previous |")
    [void]$md.AppendLine("|---|---|---|")
    foreach ($code in ($report.warnings.byCode.Keys | Select-Object -First 25)) {
        $before = (${prev}?.warnings?['byCode'])?[$code]
        [void]$md.AppendLine("| $code | $($report.warnings.byCode[$code]) | $(if ($null -eq $before) { '-' } else { $before }) |")
    }
    [void]$md.AppendLine()
}

if ($report.failuresByCause.Count -gt 0) {
    [void]$md.AppendLine("### Failing tests by cause")
    [void]$md.AppendLine("| tests | cause | e.g. |")
    [void]$md.AppendLine("|---|---|---|")
    foreach ($c in ($report.failuresByCause | Select-Object -First 25)) {
        [void]$md.AppendLine("| $($c.count) | $($c.cause -replace '\|', '\|') | $($c.examples[0]) |")
    }
}

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "net11-canary.json")
$md.ToString() | Set-Content -LiteralPath (Join-Path $Out "net11-canary.md")

if ($env:GITHUB_STEP_SUMMARY) {
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $md.ToString()
}

Write-Host "net11 canary: $($errors.Count) compile error(s), $warningTotal warning(s), $($tests.failed) failing test(s) - $Out/net11-canary.md"
exit 0
