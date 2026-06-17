#Requires -Version 7
# M6 trust ledger data gate — verify zero real entries before the rewrite migration.
# TRC-TRUST-LEDGER-001 / #1100
# Usage: ./scripts/ops/m6-trust-ledger-data-gate.ps1 -Env staging|production
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('staging', 'production')]
    [string]$Env
)

$composeFile = "compose.$Env.yaml"
if (-not (Test-Path $composeFile)) {
    Write-Error "Compose file not found: $composeFile — run from the repo root on the VPS."
    exit 1
}

$sql = "SELECT count(*) FROM practitioner.trust_ledger_entries;"

Write-Host "M6 data gate — querying trust_ledger_entries on $Env ..."
$countRaw = podman compose -f $composeFile exec -T db psql -U flowos -d flowos -t -c $sql 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Error "psql failed (exit $LASTEXITCODE). Is the DB container running? Output: $countRaw"
    exit 1
}

$count = ($countRaw -replace '\s','') -as [long]
$timestamp = (Get-Date -Format 'yyyy-MM-dd HH:mm') + ' UTC'

Write-Host ""
Write-Host "Environment : $Env"
Write-Host "Table       : practitioner.trust_ledger_entries"
Write-Host "Count       : $count"
Write-Host "Checked at  : $timestamp"
Write-Host ""

if ($count -eq 0) {
    Write-Host "GATE PASSED — count = 0. Safe to proceed with the M6 rewrite migration."
    Write-Host ""
    Write-Host "Add to migration PR under ## Validation:"
    Write-Host "  M6 data gate — trust_ledger_entries count:"
    Write-Host "    ${Env}: 0  (verified $timestamp)"
    exit 0
}
else {
    Write-Error "GATE FAILED — count = $count. Real entries exist. DO NOT apply the rewrite migration."
    Write-Host ""
    Write-Host "Next steps:"
    Write-Host "  1. Do not apply the M6 rewrite migration."
    Write-Host "  2. Open a DEC in docs/domain/decision-log.md."
    Write-Host "  3. Assess entries and design a forward-only data migration."
    Write-Host "  See docs/architecture/deployment.md ## M6 Trust Ledger Rewrite Gate for details."
    exit 1
}
