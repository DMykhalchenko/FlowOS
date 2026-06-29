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
    catch {}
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
}
