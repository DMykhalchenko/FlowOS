#Requires -Version 7.0
<#
.SYNOPSIS
    Validates the no-verdict runner-crash predicate dev.ps1 retries on (flowos-ops#1645).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/runner-crash.ps1, so a change to the predicate is caught
    here rather than by a false green on the one CI executor that gates every merge. A copy of the
    logic would prove nothing.

    The controls matter more than the positive cases. A retry that can turn a genuinely failing
    suite green is worse than no retry at all, so the "must NOT retry" rows below are the point of
    this file: a real failure that ALSO crashes in teardown must fall straight through.

    Run with: pwsh tests/Scripts/Test-RunnerCrashRetry.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/runner-crash.ps1")

function Assert-Equal {
    param($Expected, $Actual, $Label)
    if ($Expected -ne $Actual) {
        Write-Host "FAIL: $Label — expected '$Expected', got '$Actual'" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

# --- Retryable: the runner died after the tests finished, so nothing was decided. ---

# The shape flowos-ops#862 recorded: the crash arrives with no [FAIL] and no Failed! summary.
$diaCrash = @"
Starting test execution, please wait...
A total of 1 test files matched the specified pattern.
Unhandled exception. System.AccessViolationException: Attempted to read protected memory.
   at Microsoft.DiaSymReader.DiaSession.Dispose()
"@
Assert-Equal $true (Test-RunnerCrashWithoutVerdict -Output $diaCrash) "DiaSession crash with no verdict is retryable"

$vsTestCrash = "The active test run was aborted. Reason: VsTestRunner.RunTestsInAssembly(...) threw"
Assert-Equal $true (Test-RunnerCrashWithoutVerdict -Output $vsTestCrash) "VsTestRunner crash with no verdict is retryable"

# --- THE CONTROLS. Each of these must NOT be retried. ---

# The decisive one: a real failure that ALSO crashed on the way out. Matching the crash marker
# alone would retry this and could turn a red suite green — the one outcome a retry must never
# produce. Absence of a verdict is what makes the predicate safe, so it is asserted both ways.
$failedThenCrashed = @"
  [FAIL] FlowOS.Modules.Booking.Tests.SlotTests.BookingIsRefusedWhenFull
Unhandled exception at Microsoft.DiaSymReader.DiaSession.Dispose()
Failed! - Failed: 1, Passed: 120
"@
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output $failedThenCrashed) "a real failure that also crashed is NOT retryable"

$failedOnly = "  [FAIL] SomeTest`nFailed! - Failed: 3, Passed: 10, Skipped: 0"
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output $failedOnly) "an ordinary red is NOT retryable"

# The two guards must be independent, and this row is what proves it. Captured output is TRUNCATED
# (flowos-ops#1575), so a run can reach the predicate carrying the [FAIL] lines while the trailing
# `Failed!` summary has been cut — or the reverse. If only one guard existed, one of those halves
# would be retried away. Added after a mutation check: with the [FAIL] guard deleted every other
# assertion here still passed, because they all carried `Failed!` too.
$truncatedFailure = @"
  [FAIL] FlowOS.Modules.Booking.Tests.SlotTests.BookingIsRefusedWhenFull
   at Microsoft.DiaSymReader.DiaSession.Dispose()
"@
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output $truncatedFailure) "a [FAIL] whose Failed! summary was truncated away is NOT retryable"

# A summary line without any [FAIL] still means a verdict was reached.
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output "Failed! - Failed: 2`nDiaSession") "a Failed! summary beside a crash marker is NOT retryable"

# An unrelated no-verdict failure: no verdict, but no crash marker either. Retrying a bad filter
# or an MSBuild error just spends the time twice.
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output "MSBUILD : error MSB1011: more than one project") "an unrelated no-verdict failure is NOT retryable"

Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output "Passed! - Failed: 0, Passed: 3822") "a green run is NOT retryable"
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output "") "empty output is NOT retryable"
Assert-Equal $false (Test-RunnerCrashWithoutVerdict -Output $null) "null output is NOT retryable"

if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All runner-crash retry assertions passed." -ForegroundColor Green
