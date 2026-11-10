# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Removes the verification stand's test data (#10061): tenant slug 'vstand' and accounts @vstand.flowos.ua,
    plus everything that hangs off them. Dry-run by default; -Apply commits.
.DESCRIPTION
    Targets are named, never guessed: 'local' (the dev Postgres container) or 'staging' (over `ssh flowos`).
    There is no production target and none can be added by a parameter — production holds real tenants and its
    data is never touched by a test tool (AGENTS.md -> Production).
    The SQL runs in one transaction; without -Apply it is rolled back and only reports what it WOULD remove.
#>
param(
    [Parameter(Mandatory)][ValidateSet('local', 'staging')][string]$Target,
    [switch]$Apply,
    [string]$Container = 'flowos_db_1',
    [string]$Database = 'flowos',
    [string]$DbUser = 'flowos'
)

$ErrorActionPreference = 'Stop'
$sql = Get-Content -Raw (Join-Path $PSScriptRoot 'verification-stand-cleanup.sql')
$end = if ($Apply) { 'COMMIT;' } else { 'ROLLBACK;' }
$script = "BEGIN;`n$sql`n$end`n"
$psql = "podman exec -i $Container psql -U $DbUser -d $Database -v ON_ERROR_STOP=1"

Write-Host "verification-stand cleanup: target=$Target, $(if ($Apply) { 'APPLY (commits)' } else { 'dry run (rolls back)' })"
if ($Target -eq 'staging') {
    $script | ssh flowos $psql
}
else {
    $script | & bash -c $psql
}
if ($LASTEXITCODE -ne 0) { throw "cleanup failed (exit $LASTEXITCODE) — nothing was committed" }
