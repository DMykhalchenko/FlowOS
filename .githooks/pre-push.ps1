$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
$exeSuffix = if ($IsWindows) { ".exe" } else { "" }
$flowosContext = Join-Path $repoRoot ".flowos-tooling/bin/flowos-context$exeSuffix"
$flowosGitHub = Join-Path $repoRoot ".flowos-tooling/bin/flowos-github$exeSuffix"

function Invoke-FlowOSTool {
    param(
        [Parameter(Mandatory = $true)]
        [string]$ToolPath,
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    if (-not (Test-Path -LiteralPath $ToolPath)) {
        Write-Host "FlowOS pre-push: skipping $([IO.Path]::GetFileNameWithoutExtension($ToolPath)); run ./dev.ps1 tools to install local tools." -ForegroundColor Yellow
        return
    }

    & $ToolPath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS tool command failed: $ToolPath $($Arguments -join ' ')"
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
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("pr", "validate", "--pr", $prNumber)
    }
    elseif ($issueNumber) {
        Write-Host "FlowOS pre-push: auditing issue #$issueNumber"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("issue", "audit", "--issue", $issueNumber)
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

if ($env:FLOWOS_HOOK_CONTEXT_INDEX -ne "0") {
    Write-Host "FlowOS pre-push: validating context index"
    Invoke-FlowOSTool -ToolPath $flowosContext -Arguments @("index", "validate")
}
else {
    Write-Host "FlowOS pre-push: context index validation skipped (FLOWOS_HOOK_CONTEXT_INDEX=0)." -ForegroundColor DarkGray
}

Invoke-OptionalGitHubCheck

$stampDir = Join-Path $repoRoot ".tmp\flowos\build-stamp"
$headHash = (& git rev-parse HEAD 2>$null).Trim()
$ciStamp = if (-not [string]::IsNullOrWhiteSpace($headHash)) {
    Join-Path $stampDir "ci-$headHash.stamp"
} else { $null }

if ($env:FLOWOS_HOOK_CI -eq "0") {
    Write-Host "FlowOS pre-push: CI skipped (FLOWOS_HOOK_CI=0 — set by 'work finish', which runs tests async via 'ci test')." -ForegroundColor DarkGray
} elseif ($env:FLOWOS_HOOK_INTEGRATION -eq "1") {
    Write-Host "FlowOS pre-push: running ./dev.ps1 integration (FLOWOS_HOOK_INTEGRATION=1)"
    & $devScript integration

    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-push checks failed."
    }
} elseif ($ciStamp -and (Test-Path -LiteralPath $ciStamp)) {
    Write-Host "FlowOS pre-push: CI stamp found for HEAD — skipping ./dev.ps1 ci (already passed)." -ForegroundColor DarkGray
} else {
    Write-Host "FlowOS pre-push: running ./dev.ps1 ci"
    & $devScript ci

    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-push checks failed."
    }
}
