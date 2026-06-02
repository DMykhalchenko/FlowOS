$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
$flowosContext = Join-Path $repoRoot ".flowos-tooling\bin\flowos-context.exe"
$flowosGitHub = Join-Path $repoRoot ".flowos-tooling\bin\flowos-github.exe"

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

function Invoke-OptionalGitHubCheck {
    if ($env:FLOWOS_HOOK_GITHUB_CHECKS -ne "1") {
        Write-Host "FlowOS pre-push: GitHub metadata checks skipped (set FLOWOS_HOOK_GITHUB_CHECKS=1 to opt in)." -ForegroundColor DarkGray
        return
    }

    if ($env:FLOWOS_HOOK_PR) {
        Write-Host "FlowOS pre-push: validating PR #$env:FLOWOS_HOOK_PR"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("pr", "validate", "--pr", $env:FLOWOS_HOOK_PR)
    }
    elseif ($env:FLOWOS_HOOK_ISSUE) {
        Write-Host "FlowOS pre-push: auditing issue #$env:FLOWOS_HOOK_ISSUE"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("issue", "audit", "--issue", $env:FLOWOS_HOOK_ISSUE)
    }
    else {
        Write-Host "FlowOS pre-push: GitHub metadata checks opted in but FLOWOS_HOOK_PR/FLOWOS_HOOK_ISSUE is not set." -ForegroundColor Yellow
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

Write-Host "FlowOS pre-push: running ./dev.ps1 ci"
& $devScript ci

if ($LASTEXITCODE -ne 0) {
    throw "FlowOS pre-push checks failed."
}
