$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
$solutionPath = Join-Path $repoRoot "FlowOS.sln"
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
        Write-Host "FlowOS pre-commit: skipping $([IO.Path]::GetFileNameWithoutExtension($ToolPath)); run ./dev.ps1 tools to install local tools." -ForegroundColor Yellow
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
        Write-Host "FlowOS pre-commit: GitHub metadata checks skipped (set FLOWOS_HOOK_GITHUB_CHECKS=1 to opt in)." -ForegroundColor DarkGray
        return
    }

    $issueNumber = $env:FLOWOS_HOOK_ISSUE
    $prNumber = $env:FLOWOS_HOOK_PR

    if (-not $issueNumber -and -not $prNumber) {
        $issueNumber = Get-BranchIssueNumber
        if ($issueNumber) {
            Write-Host "FlowOS pre-commit: detected issue #$issueNumber from branch name."
        }
    }

    if ($issueNumber) {
        Write-Host "FlowOS pre-commit: auditing issue #$issueNumber"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("issue", "audit", "--issue", $issueNumber)
    }
    elseif ($prNumber) {
        Write-Host "FlowOS pre-commit: validating PR #$prNumber"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("pr", "validate", "--pr", $prNumber)
    }
    else {
        Write-Host "FlowOS pre-commit: GitHub metadata checks opted in but no issue or PR number available (set FLOWOS_HOOK_ISSUE=<N> or FLOWOS_HOOK_PR=<N>, or use a branch named *-<N>)." -ForegroundColor Yellow
    }
}

function Invoke-SecretScan {
    $gitleaks = Join-Path $repoRoot ".flowos-tooling/bin/gitleaks$exeSuffix"
    if (-not (Test-Path -LiteralPath $gitleaks)) {
        $cmd = Get-Command "gitleaks$exeSuffix" -ErrorAction SilentlyContinue
        if (-not $cmd) { $cmd = Get-Command "gitleaks" -ErrorAction SilentlyContinue }
        if ($cmd) {
            $gitleaks = $cmd.Source
        }
        else {
            throw "FlowOS pre-commit: gitleaks not found. Run ./dev.ps1 setup to install the secret scanner (downloads gitleaks into .flowos-tooling/bin)."
        }
    }

    Write-Host "FlowOS pre-commit: scanning staged changes for secrets (gitleaks)"
    $config = Join-Path $repoRoot ".gitleaks.toml"
    & $gitleaks protect --staged --redact --no-banner --config $config
    if ($LASTEXITCODE -ne 0) {
        throw @"
FlowOS pre-commit: secret scan BLOCKED this commit. gitleaks matched sensitive data in a staged change (see the finding above for file, line, and rule).

Remediate before committing:
  - remove the secret from the staged file; use a placeholder or move it to an untracked .env (see .env.example);
  - if it is a false positive, add a scoped allowlist entry (path or regex) to .gitleaks.toml;
  - rotate any credential that was real and is now exposed in history.

Do not bypass with --no-verify.
"@
    }
}

if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
    throw "FlowOS pre-commit hook cannot find tooling environment script at '$toolingEnvScript'."
}
if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-commit hook cannot find dev.ps1 at '$devScript'."
}

. $toolingEnvScript
$null = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot

Invoke-SecretScan

if ($env:FLOWOS_HOOK_CONTEXT_INDEX -ne "0") {
    Write-Host "FlowOS pre-commit: refreshing context index and guide"
    Invoke-FlowOSTool -ToolPath $flowosContext -Arguments @("index", "build")
    Invoke-FlowOSTool -ToolPath $flowosContext -Arguments @("guide", "build")
    Invoke-FlowOSTool -ToolPath $flowosContext -Arguments @("index", "validate")
}
else {
    Write-Host "FlowOS pre-commit: context index actions skipped (FLOWOS_HOOK_CONTEXT_INDEX=0)." -ForegroundColor DarkGray
}

Invoke-OptionalGitHubCheck

Write-Host "FlowOS pre-commit: formatting staged C# files"
$stagedCsFiles = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -like "*.cs" }

if ($LASTEXITCODE -ne 0) {
    throw "Failed to inspect staged files."
}

if ($stagedCsFiles) {
    $formatArgs = @(
        "format",
        $solutionPath,
        "--no-restore",
        "--verbosity",
        "minimal",
        "--include"
    ) + $stagedCsFiles

    & dotnet @formatArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet format failed."
    }

    foreach ($file in $stagedCsFiles) {
        & git add -- $file
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to restage formatted file '$file'."
        }
    }
}

$stampDir = Join-Path $repoRoot ".tmp\flowos\build-stamp"
$stagedTreeHash = (& git write-tree 2>$null).Trim()
$fastStamp = if (-not [string]::IsNullOrWhiteSpace($stagedTreeHash)) {
    Join-Path $stampDir "fast-$stagedTreeHash.stamp"
} else { $null }

if ($fastStamp -and (Test-Path -LiteralPath $fastStamp)) {
    Write-Host "FlowOS pre-commit: build stamp found for staged tree — skipping ./dev.ps1 fast (already passed)." -ForegroundColor DarkGray
} else {
    Write-Host "FlowOS pre-commit: running ./dev.ps1 fast"
    & $devScript fast

    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-commit checks failed."
    }
}
