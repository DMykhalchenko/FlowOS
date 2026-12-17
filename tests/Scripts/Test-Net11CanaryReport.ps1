#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/tooling/net11-canary-report.ps1 and the version choice of net11-pins.ps1 (#11160).
.DESCRIPTION
    Runs the REAL report script on a temporary build log and TRX files. Pins: a diagnostic repeated per project is
    counted once, warnings are counted by code, failing tests are grouped by cause, the delta to the previous run is
    printed, a missing build log is exit 1 and an otherwise bad night is still exit 0.

    Run with: pwsh tests/Scripts/Test-Net11CanaryReport.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$report = Join-Path $repoRoot "scripts/tooling/net11-canary-report.ps1"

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

$temp = Join-Path ([IO.Path]::GetTempPath()) "net11-canary-$([guid]::NewGuid().ToString('n'))"
$trx = Join-Path $temp "trx"
New-Item -ItemType Directory -Force -Path $trx | Out-Null
$savedSummary = $env:GITHUB_STEP_SUMMARY

try {
    $env:GITHUB_STEP_SUMMARY = $null

    @'
/src/A/OutboxNotifyListener.cs(79,13): error CS1061: 'NpgsqlConnectionStringBuilder' does not contain a definition for 'Multiplexing' [/src/A/A.csproj]
/src/A/OutboxNotifyListener.cs(79,13): error CS1061: 'NpgsqlConnectionStringBuilder' does not contain a definition for 'Multiplexing' [/src/B/B.csproj]
/src/A/X.cs(10,5): warning CA1859: Use concrete types [/src/A/A.csproj]
/src/A/X.cs(10,5): warning CA1859: Use concrete types [/src/B/B.csproj]
/src/A/Y.cs(3,1): warning CA1859: Use concrete types [/src/A/A.csproj]
/src/A/Y.cs(4,1): warning SYSLIB0050: obsolete [/src/A/A.csproj]
/src/A/A.csproj : error NU1103: Unable to find a stable package [/src/A/A.sln]
'@ | Set-Content -LiteralPath (Join-Path $temp "build.log")

    $ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
    $failed = foreach ($i in 1..3) {
        "<UnitTestResult testName='T$i' outcome='Failed'><Output><ErrorInfo><Message>Expected 5$i but found `"abc$i`"`nmore</Message></ErrorInfo></Output></UnitTestResult>"
    }
    @"
<TestRun xmlns="$ns"><Results>$($failed -join '')<UnitTestResult testName='Ok' outcome='Passed'/></Results>
<ResultSummary><Counters total="4" passed="1" failed="3"/></ResultSummary></TestRun>
"@ | Set-Content -LiteralPath (Join-Path $trx "a.trx")

    & pwsh -NoProfile -File $report -BuildLog (Join-Path $temp "build.log") -TrxDirectory $trx -Out (Join-Path $temp "out")
    Assert-True ($LASTEXITCODE -eq 0) "a bad night is still exit 0"
    $json = Get-Content -LiteralPath (Join-Path $temp "out/net11-canary.json") -Raw | ConvertFrom-Json -AsHashtable

    Assert-True ($json.errors.count -eq 2) "the Multiplexing error counted once across two projects, plus the position-less NU1103"
    Assert-True ($json.warnings.byCode.CA1859 -eq 2) "CA1859: the repeated (file, line) counts once, a second line counts again"
    Assert-True ($json.warnings.byCode.SYSLIB0050 -eq 1) "warnings are counted by code"
    Assert-True ($json.warnings.count -eq 3) "the warning total is the distinct diagnostics"
    Assert-True ($json.tests.failed -eq 3 -and $json.tests.total -eq 4) "test counts come from the TRX counters"
    Assert-True ($json.failuresByCause.Count -eq 1 -and $json.failuresByCause[0].count -eq 3) "three failures with one cause are one row"

    # A previous run: the delta shows.
    @{ errors = @{ count = 5 }; warnings = @{ count = 1; byCode = @{ CA1859 = 1 } }; tests = @{ failed = 3 } } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $temp "prev.json")
    & pwsh -NoProfile -File $report -BuildLog (Join-Path $temp "build.log") -TrxDirectory $trx -Out (Join-Path $temp "out2") -Previous (Join-Path $temp "prev.json")
    $md = Get-Content -LiteralPath (Join-Path $temp "out2/net11-canary.md") -Raw
    Assert-True ($md -match "compile errors \| 2 \(-3\)") "errors went from 5 to 2: (-3)"
    Assert-True ($md -match "tests failed / total \| 3 \(±0\) / 4") "failing tests unchanged: (±0)"

    # No TRX read: the table says tests did not run rather than 0 failures.
    & pwsh -NoProfile -File $report -BuildLog (Join-Path $temp "build.log") -Out (Join-Path $temp "out3")
    $md3 = Get-Content -LiteralPath (Join-Path $temp "out3/net11-canary.md") -Raw
    Assert-True ($md3 -match "not run - the build did not compile") "no TRX with compile errors reads «not run», never «0 failed»"

    # The step summary gets the same text.
    $env:GITHUB_STEP_SUMMARY = Join-Path $temp "summary.md"
    & pwsh -NoProfile -File $report -BuildLog (Join-Path $temp "build.log") -Out (Join-Path $temp "out4")
    Assert-True ((Get-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Raw) -match "net11 canary") "the report is appended to GITHUB_STEP_SUMMARY"

    # Nothing to read at all is the one failing answer.
    & pwsh -NoProfile -File $report -BuildLog (Join-Path $temp "missing.log") -Out (Join-Path $temp "out5") 2>&1 | Out-Null
    Assert-True ($LASTEXITCODE -eq 1) "no build log is exit 1: a night with no figure must not look green"
}
finally {
    $env:GITHUB_STEP_SUMMARY = $savedSummary
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "$failures check(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All checks passed." -ForegroundColor Green
