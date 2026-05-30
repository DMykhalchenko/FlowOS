$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"

if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
    throw "FlowOS pre-push hook cannot find tooling environment script at '$toolingEnvScript'."
}
if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-push hook cannot find dev.ps1 at '$devScript'."
}

. $toolingEnvScript
$null = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot

Write-Host "FlowOS pre-push: running ./dev.ps1 ci"
& $devScript ci

if ($LASTEXITCODE -ne 0) {
    throw "FlowOS pre-push checks failed."
}
