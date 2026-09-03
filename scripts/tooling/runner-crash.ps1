#Requires -Version 7.0
<#
.SYNOPSIS
    Decides whether a failed `dotnet test` run crashed WITHOUT reaching a verdict, and may
    therefore be retried once (flowos-ops#1645).
.DESCRIPTION
    Dot-source this file. It answers one question — "did the test runner die on the way out,
    after the tests themselves had already finished?" — and it is deliberately a port of the
    daemon-side predicate `CommitChecks.IsRunnerCrashNotTestFailure`, so the three executors
    that gate a merge cannot disagree about what counts as a retryable crash.

    Background: VSTest can crash in `DiaSession` teardown after every test has run, so the
    suite produces no verdict at all and a re-run of the SAME commit is green
    (flowos-ops#862). The daemon executor and the build node have retried this since
    #862/#1228. GitHub Actions runs `./dev.ps1 ci` directly and never saw that predicate —
    and with the build-node fleet paused, the Actions `ci` check is the only required context
    on `main` in both repos, so the one executor lacking the retry is the one gating every
    merge.

    THE SAFETY PROPERTY, and the reason this is not simply "retry when the tests fail": the
    ABSENCE of a verdict is the load-bearing half. xunit prints `[FAIL]` for each failing test
    and a `Failed!` summary line whenever any test actually fails, so a genuine red can never
    satisfy this predicate and can never be retried away. The crash marker alone only stops an
    unrelated no-verdict failure — a `dotnet` startup error, a bad filter — from qualifying.
    Keep both halves: matching on the marker alone would mask real failures that happen to
    crash on the way out, which is the one outcome a retry must never produce.

    Covered by tests/Scripts/Test-RunnerCrashRetry.ps1, which dot-sources THIS file.
#>

function Test-RunnerCrashWithoutVerdict {
    param([string]$Output)

    if ([string]::IsNullOrEmpty($Output)) { return $false }

    # A verdict was reached — whatever else happened, this is not a no-verdict crash.
    if ($Output.Contains('[FAIL]')) { return $false }
    if ($Output.Contains('Failed!')) { return $false }

    return $Output.Contains('DiaSession') -or $Output.Contains('VsTestRunner.RunTestsInAssembly')
}
