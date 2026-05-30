$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$devScript = Join-Path $repoRoot "dev.ps1"

if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-commit hook cannot find dev.ps1 at '$devScript'."
}

Write-Host "FlowOS pre-commit: running ./dev.ps1 fast"
& $devScript fast

if ($LASTEXITCODE -ne 0) {
    throw "FlowOS pre-commit checks failed."
}
