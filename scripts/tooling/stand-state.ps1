# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Lists the stand-state catalogue, or resets one state to a NEW GENERATION on the stand (FlowOS#11048).
.DESCRIPTION
    Signs a short-lived token over `action:<action>:<subject>|<exp>` with the stand secret and calls the signed door
    (`GET /stand/states`, `POST /stand/states/{name}/reset`, `POST /stand/states/{name}/archive`). `-Archive` only hides the state's
    current generation (the end of a session state) and seeds nothing; the weekly purge erases it. A reset archives the state's current spaces and accounts
    under tombstone names and seeds the state's scenarios again under their usual names. It exists only where
    VerificationStand:Enabled is set (staging, local, demo) and answers 404 everywhere else, production included, and a state that
    owns a non-stand account (the reference studio) is refused. The secret is read from $env:FLOWOS_STAND_SECRET or
    ~/.flowos/stand-secret and is never printed. This script is what the `flowos stand seed` verbs of flowos-ops#2902 will do.
.EXAMPLE
    pwsh scripts/tooling/stand-state.ps1 -BaseUrl http://localhost:5077 -List
    pwsh scripts/tooling/stand-state.ps1 -BaseUrl http://localhost:5077 -Reset teacher-activation
#>
param(
    [Parameter(Mandatory)][string]$BaseUrl,
    [switch]$List,
    [string]$Reset,
    [string]$Archive,
    [int]$Minutes = 10
)

$ErrorActionPreference = 'Stop'
if (-not $List -and -not $Reset -and -not $Archive) { throw 'Give -List, -Reset <state> or -Archive <state>.' }
if ($Reset -and $Archive) { throw 'Give -Reset or -Archive, not both.' }
if ($Minutes -lt 1 -or $Minutes -gt 60) { throw 'Minutes must be 1..60 — the server refuses a longer token.' }

$secret = $env:FLOWOS_STAND_SECRET
if (-not $secret) {
    foreach ($name in 'stand-secret', 'stand-secret-local') {
        $file = Join-Path $HOME ".flowos/$name"
        if (Test-Path $file) { $secret = (Get-Content -Raw $file).Trim(); break }
    }
}
if (-not $secret) { throw 'No stand secret: set FLOWOS_STAND_SECRET or put it in ~/.flowos/stand-secret (staging) or ~/.flowos/stand-secret-local (a local stand).' }

function Get-Signature([string]$Payload) {
    $hmac = [System.Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($secret))
    ([BitConverter]::ToString($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($Payload))) -replace '-', '').ToLowerInvariant()
}

# A staging host behind Cloudflare Access takes a SERVICE TOKEN (flowos#10079): the id and the secret from $env:FLOWOS_CF_ACCESS_ID / $env:FLOWOS_CF_ACCESS_SECRET or ~/.flowos/cf-access (two raw lines, or Name=value
# lines), sent as headers over https only and never printed. With none, or for a loopback address, the call goes as before.
$cfHeaders = @{}
$cfId = $env:FLOWOS_CF_ACCESS_ID; $cfSecret = $env:FLOWOS_CF_ACCESS_SECRET
if (-not ($cfId -and $cfSecret)) {
    # Two files and two shapes, as .claude/skills/verify/scripts/_cdp.js reads them (#10121): two raw lines (id, then secret)
    # or Name=value / Name: value lines (CF-Access-Client-Id, CF-Access-Client-Secret, any order).
    foreach ($name in 'cf-access', 'cf_service_token_verify.txt') {
        $cfFile = Join-Path $HOME ".flowos/$name"
        if (-not (Test-Path $cfFile)) { continue }
        $cfLines = @(Get-Content $cfFile | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        $named = @{}
        foreach ($line in $cfLines) {
            if ($line -match '^([A-Za-z-]+)\s*[=:]\s*(.+)$') { $named[$Matches[1].ToLowerInvariant()] = $Matches[2].Trim() }
        }
        if ($named['cf-access-client-id'] -and $named['cf-access-client-secret']) {
            $cfId = $named['cf-access-client-id']; $cfSecret = $named['cf-access-client-secret']; break
        }
        if ($named.Count -eq 0 -and $cfLines.Count -ge 2) { $cfId = $cfLines[0]; $cfSecret = $cfLines[1]; break }
    }
}
if ($cfId -and $cfSecret -and $BaseUrl -like 'https://*') {
    $cfHeaders = @{ 'CF-Access-Client-Id' = $cfId; 'CF-Access-Client-Secret' = $cfSecret }
}

$base = $BaseUrl.TrimEnd('/')
$exp = [DateTimeOffset]::UtcNow.AddMinutes($Minutes).ToUnixTimeSeconds()

if ($List) {
    $sig = Get-Signature "action:states:-|${exp}"
    $reply = Invoke-WebRequest -Method Get -Uri "$base/stand/states?exp=$exp&sig=$sig" -Headers $cfHeaders -SkipHttpErrorCheck
    if ($reply.StatusCode -ne 200) { throw "stand state list refused: HTTP $($reply.StatusCode)" }
    return $reply.Content
}

$action = if ($Archive) { 'archive' } else { 'reset' }
$name = ($Archive ? $Archive : $Reset).Trim()
$sig = Get-Signature "action:${action}:${name}|${exp}"
$reply = Invoke-WebRequest -Method Post -Uri "$base/stand/states/$name/$action" -Body @{ exp = $exp; sig = $sig } `
    -Headers $cfHeaders -SkipHttpErrorCheck -TimeoutSec 900
if ($reply.StatusCode -ne 200) { throw "$action of '$name' refused: HTTP $($reply.StatusCode) $($reply.Content)" }
return $reply.Content
