$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
$solutionPath = Join-Path $repoRoot "FlowOS.sln"

if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
    throw "FlowOS pre-commit hook cannot find tooling environment script at '$toolingEnvScript'."
}
if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-commit hook cannot find dev.ps1 at '$devScript'."
}

. $toolingEnvScript
$null = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot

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
