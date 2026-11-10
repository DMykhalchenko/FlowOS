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
    $file = Join-Path $HOME '.flowos/stand-secret'
    if (Test-Path $file) { $secret = (Get-Content -Raw $file).Trim() }
}
if (-not $secret) { throw 'No stand secret: set FLOWOS_STAND_SECRET or put it in ~/.flowos/stand-secret.' }

function Get-Signature([string]$Payload) {
    $hmac = [System.Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($secret))
    ([BitConverter]::ToString($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($Payload))) -replace '-', '').ToLowerInvariant()
}

$exp = [DateTimeOffset]::UtcNow.AddMinutes($Minutes).ToUnixTimeSeconds()
if ($Phone) {
    $reply = Invoke-WebRequest -Method Post -Uri "$($BaseUrl.TrimEnd('/'))/account/stand-session/phone-code" `
        -Body @{ phone = $Phone.Trim(); exp = $exp; sig = (Get-Signature "phone:$($Phone.Trim())|${exp}") } -SkipHttpErrorCheck
    if ($reply.StatusCode -ne 200) { throw "no code for ${Phone}: HTTP $($reply.StatusCode)" }
    return $reply.Content
}

$sig = Get-Signature "$($Email.Trim().ToLowerInvariant())|${exp}"

$response = Invoke-WebRequest -Method Post -Uri "$($BaseUrl.TrimEnd('/'))/account/stand-session" `
    -Body @{ email = $Email; exp = $exp; sig = $sig } -SkipHttpErrorCheck -MaximumRedirection 0
if ($response.StatusCode -ne 204) { throw "stand sign-in refused: HTTP $($response.StatusCode)" }

$cookie = @($response.Headers['Set-Cookie']) | Where-Object { $_ -match '^\.AspNetCore\.Identity\.Application|^\.AspNetCore\.|^FlowOS' } | Select-Object -First 1
if (-not $cookie) { throw 'signed in but no session cookie was returned' }
"--cookie=$(($cookie -split ';')[0])"
