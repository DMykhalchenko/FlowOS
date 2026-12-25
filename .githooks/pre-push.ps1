$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"

$flowosCmd = Get-Command "flowos" -ErrorAction SilentlyContinue

function Invoke-FlowOSTool {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    if (-not $flowosCmd) {
        Write-Host "FlowOS pre-push: skipping flowos check; run ./dev.ps1 tools to install the CLI." -ForegroundColor Yellow
        return
    }

    & flowos @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS tool command failed: flowos $($Arguments -join ' ')"
    }
}

function Get-BranchIssueNumber {
    try {
        $branch = & git rev-parse --abbrev-ref HEAD 2>$null
        if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($branch)) { return $null }
        if ($branch -match '-(\d+)$') { return $Matches[1] }
    }
    catch {
        return $null
    }
    return $null
}

function Invoke-OptionalGitHubCheck {
    if ($env:FLOWOS_HOOK_GITHUB_CHECKS -ne "1") {
        Write-Host "FlowOS pre-push: GitHub metadata checks skipped (set FLOWOS_HOOK_GITHUB_CHECKS=1 to opt in)." -ForegroundColor DarkGray
        return
    }

    $issueNumber = $env:FLOWOS_HOOK_ISSUE
    $prNumber = $env:FLOWOS_HOOK_PR

    if (-not $issueNumber -and -not $prNumber) {
        $issueNumber = Get-BranchIssueNumber
        if ($issueNumber) {
            Write-Host "FlowOS pre-push: detected issue #$issueNumber from branch name."
        }
    }

    if ($prNumber) {
        Write-Host "FlowOS pre-push: validating PR #$prNumber"
        Invoke-FlowOSTool -Arguments @("pr", "validate", $prNumber)
    }
    elseif ($issueNumber) {
        Write-Host "FlowOS pre-push: auditing issue #$issueNumber"
        Invoke-FlowOSTool -Arguments @("audit", $issueNumber)
    }
    else {
        Write-Host "FlowOS pre-push: GitHub metadata checks opted in but no issue or PR number available (set FLOWOS_HOOK_ISSUE=<N> or FLOWOS_HOOK_PR=<N>, or use a branch named *-<N>)." -ForegroundColor Yellow
    }
}

# #644 (flowos-ops) — the fast Component test project, diff-routed. Both CI reds of the 2026-07-15
# session came from tests the local gates BUILD but never RUN: a bUnit change on `src/Web/**` markup
# and a change that broke a Component test, each discovered 5 minutes later on the daemon's CI, never
# at push. `./dev.ps1 fast` (pre-commit) is diff-routed and can skip whole projects; `./dev.ps1 ci` is
# opt-in and heavy. So the exact class slips through by default. This runs JUST the Component project
# (~5-10s, no container deps) when a push touches the surfaces that break it. Returns $true = ok/skipped,
# $false = failed. Whether a failure BLOCKS is decided by the caller per FLOWOS_HOOK_COMPONENT.
function Test-ComponentAffectedAndGreen {
    # Changed files on this branch vs main. Prefer the merge-base with origin/main; degrade to "assume
    # affected" if we cannot tell, because a false "run it" costs 10s and a false "skip" costs a red CI.
    $base = (& git merge-base origin/main HEAD 2>$null)
    $changed = if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($base)) {
        & git diff --name-only "$($base.Trim())" HEAD 2>$null
    } else {
        $null   # cannot resolve a base (no origin/main, shallow clone) → treat as affected
    }

    $affected = ($null -eq $changed) -or ($changed | Where-Object {
        $_ -like "src/Web/*" -or $_ -like "tests/Component/*"
    })
    if (-not $affected) { return $true }

    Write-Host "FlowOS pre-push: src/Web or tests/Component changed — running the Component test project (fast, ~10s)." -ForegroundColor Cyan
    $componentProj = Join-Path $repoRoot "tests\Component\FlowOS.Tests.Component\FlowOS.Tests.Component.csproj"
    & dotnet test --project $componentProj --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FlowOS pre-push: Component tests FAILED — the daemon CI would go red on this push. Fix before it lands." -ForegroundColor Red
        return $false
    }
    Write-Host "FlowOS pre-push: Component tests passed." -ForegroundColor Green
    return $true
}

if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
    throw "FlowOS pre-push hook cannot find tooling environment script at '$toolingEnvScript'."
}
if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-push hook cannot find dev.ps1 at '$devScript'."
}

. $toolingEnvScript
$null = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot

Invoke-OptionalGitHubCheck

$stampDir = Join-Path $repoRoot ".tmp\flowos\build-stamp"
$headHash = (& git rev-parse HEAD 2>$null).Trim()
$ciStamp = if (-not [string]::IsNullOrWhiteSpace($headHash)) {
    Join-Path $stampDir "ci-$headHash.stamp"
} else { $null }

# Local CI is NON-BLOCKING by default — a push must not wait on a full build+test
# run. The daemon pipeline runs build + test on the pushed branch and reports the
# flowos/ci check on the PR, so correctness is still enforced, just off the push's
# critical path. Opt in to a local synchronous gate with FLOWOS_HOOK_CI=1 (or
# FLOWOS_HOOK_INTEGRATION=1 for the container suite). FLOWOS_HOOK_CI=0 (set by
# 'flowos issue finish') and an unset value both take the non-blocking path.
if ($env:FLOWOS_HOOK_INTEGRATION -eq "1") {
    Write-Host "FlowOS pre-push: running ./dev.ps1 integration (FLOWOS_HOOK_INTEGRATION=1)"
    & $devScript integration

    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-push checks failed."
    }
} elseif ($env:FLOWOS_HOOK_CI -eq "1") {
    if ($ciStamp -and (Test-Path -LiteralPath $ciStamp)) {
        Write-Host "FlowOS pre-push: CI stamp found for HEAD — skipping ./dev.ps1 ci (already passed)." -ForegroundColor DarkGray
    } else {
        Write-Host "FlowOS pre-push: running ./dev.ps1 ci (FLOWOS_HOOK_CI=1)"
        & $devScript ci

        if ($LASTEXITCODE -ne 0) {
            throw "FlowOS pre-push checks failed."
        }
    }
} else {
    Write-Host "FlowOS pre-push: local CI skipped (non-blocking gate). The daemon pipeline runs build + test on the pushed branch and reports the flowos/ci check on the PR; opt in to a local sync gate with FLOWOS_HOOK_CI=1." -ForegroundColor DarkGray

    # #644 — the full-CI gate being off is exactly why two Component/unit reds shipped in one session:
    # a bUnit change and a broken Component test, each caught 5 min later on the daemon's CI, never at
    # push. FLOWOS_HOOK_COMPONENT=1 opts into a targeted, diff-routed Component-project gate that BLOCKS
    # only when the push touches src/Web or tests/Component — much lighter than FLOWOS_HOOK_CI=1 (the
    # full suite) for an agent doing UI work, and it catches exactly that red class before it lands.
    #
    # It is OPT-IN, not default-on, on purpose: `dotnet test` on the Component project first BUILDS its
    # whole dependency graph (all of FlowOS.Web), which is ~10s warm but minutes cold — so a default-on
    # run would make some pushes slow and unpredictable, the very thing FLOWOS_HOOK_CI=0 exists to avoid.
    # Whether to close the gap by default instead belongs at its source — ./dev.ps1 fast's diff-routing
    # skips the Component project even when src/Web is staged — and that default is the owner's call
    # (flagged in the PR), not a unilateral change to everyone's push cost here.
    if ($env:FLOWOS_HOOK_COMPONENT -eq "1") {
        if (-not (Test-ComponentAffectedAndGreen)) {
            throw "FlowOS pre-push: Component tests failed (FLOWOS_HOOK_COMPONENT=1 — blocking)."
        }
    }
}
