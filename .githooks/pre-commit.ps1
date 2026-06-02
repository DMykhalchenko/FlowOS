$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
$solutionPath = Join-Path $repoRoot "FlowOS.sln"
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
        Write-Host "FlowOS pre-commit: skipping $([IO.Path]::GetFileNameWithoutExtension($ToolPath)); run ./dev.ps1 tools to install local tools." -ForegroundColor Yellow
        return
    }

    & $ToolPath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS tool command failed: $ToolPath $($Arguments -join ' ')"
    }
}

function Invoke-OptionalGitHubCheck {
    if ($env:FLOWOS_HOOK_GITHUB_CHECKS -ne "1") {
        Write-Host "FlowOS pre-commit: GitHub metadata checks skipped (set FLOWOS_HOOK_GITHUB_CHECKS=1 to opt in)." -ForegroundColor DarkGray
        return
    }

    if ($env:FLOWOS_HOOK_ISSUE) {
        Write-Host "FlowOS pre-commit: auditing issue #$env:FLOWOS_HOOK_ISSUE"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("issue", "audit", "--issue", $env:FLOWOS_HOOK_ISSUE)
    }
    elseif ($env:FLOWOS_HOOK_PR) {
        Write-Host "FlowOS pre-commit: validating PR #$env:FLOWOS_HOOK_PR"
        Invoke-FlowOSTool -ToolPath $flowosGitHub -Arguments @("pr", "validate", "--pr", $env:FLOWOS_HOOK_PR)
    }
    else {
        Write-Host "FlowOS pre-commit: GitHub metadata checks opted in but FLOWOS_HOOK_ISSUE/FLOWOS_HOOK_PR is not set." -ForegroundColor Yellow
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

Write-Host "FlowOS pre-commit: running ./dev.ps1 fast"
& $devScript fast

if ($LASTEXITCODE -ne 0) {
    throw "FlowOS pre-commit checks failed."
}
