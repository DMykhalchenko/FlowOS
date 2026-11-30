# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Signs in to the verification stand as a seeded account and prints the session cookie for cdpshot.js (#10061).
.DESCRIPTION
    Mints a token for ONE seeded account (valid 15 minutes, never more than an hour — the server caps it),
    signed with the stand secret, posts it to /account/stand-session and prints `--cookie=<name>=<value>`.
    No password is typed or stored. The secret is read from $env:FLOWOS_STAND_SECRET or ~/.flowos/stand-secret
    and is never printed. The endpoint exists only where VerificationStand:Enabled is set (staging, local) and
    answers 404 everywhere else, production included.
.EXAMPLE
    $c = pwsh scripts/tooling/stand-session.ps1 -BaseUrl http://localhost:5077 -Email vstand.host@vstand.flowos.ua
    node .claude/skills/verify/scripts/cdpshot.js 9222 http://<lan-ip>:5077 '' '' .tmp/x matrix /me/feedback $c
#>
param(
    [Parameter(Mandatory)][string]$BaseUrl,
    [string]$Email,
    # Instead of signing in: print the text the stand "sent" to this synthetic +999 number (the code of a
    # signed-out phone flow). Real numbers are refused by the server.
    [string]$Phone,
    [int]$Minutes = 15
)

$ErrorActionPreference = 'Stop'
if (-not $Email -and -not $Phone) { throw 'Give -Email (sign in) or -Phone (read the code sent to a synthetic number).' }
if ($Minutes -lt 1 -or $Minutes -gt 60) { throw 'Minutes must be 1..60 — the server refuses a longer token.' }

$secret = $env:FLOWOS_STAND_SECRET
if (-not $secret) {
    # stand-secret-local is the throwaway that `staging-flags.js --stand` keeps for a local stand; reading it here is what
    # lets an agent sign in without a command that cats the file (secret-guard refuses that, flowos-ops#3218).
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

$exp = [DateTimeOffset]::UtcNow.AddMinutes($Minutes).ToUnixTimeSeconds()
if ($Phone) {
    $reply = Invoke-WebRequest -Method Post -Uri "$($BaseUrl.TrimEnd('/'))/account/stand-session/phone-code" `
        -Body @{ phone = $Phone.Trim(); exp = $exp; sig = (Get-Signature "phone:$($Phone.Trim())|${exp}") } -Headers $cfHeaders -SkipHttpErrorCheck
    if ($reply.StatusCode -ne 200) { throw "no code for ${Phone}: HTTP $($reply.StatusCode)" }
    return $reply.Content
}

$sig = Get-Signature "$($Email.Trim().ToLowerInvariant())|${exp}"

$response = Invoke-WebRequest -Method Post -Uri "$($BaseUrl.TrimEnd('/'))/account/stand-session" `
    -Body @{ email = $Email; exp = $exp; sig = $sig } -Headers $cfHeaders -SkipHttpErrorCheck -MaximumRedirection 0
if ($response.StatusCode -ne 204) { throw "stand sign-in refused: HTTP $($response.StatusCode)" }

$cookie = @($response.Headers['Set-Cookie']) | Where-Object { $_ -match '^\.AspNetCore\.Identity\.Application|^\.AspNetCore\.|^FlowOS' } | Select-Object -First 1
if (-not $cookie) { throw 'signed in but no session cookie was returned' }
"--cookie=$(($cookie -split ';')[0])"
