$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$devScript = Join-Path $repoRoot "dev.ps1"

if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-push hook cannot find dev.ps1 at '$devScript'."
}

Write-Host "FlowOS pre-push: running ./dev.ps1 ci"
& $devScript ci

if ($LASTEXITCODE -ne 0) {
    throw "FlowOS pre-push checks failed."
}
