# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Turns one pseudo-header of FLOWOS_DAST_HEADERS into a fresh session cookie of a verification-stand account (FlowOS#9892, with #10061).
.DESCRIPTION
    The active scan runs signed in. Instead of a hand-copied `Cookie:` that expires, the credential may carry
        X-Flowos-Stand-Session: <seeded account e-mail>;<stand secret>
    and dast.ps1 mints the session at run time, exactly as scripts/tooling/stand-session.ps1 does: HMAC-SHA256 of `email|exp` with the stand secret,
    POSTed to /account/stand-session (the Cloudflare Access service-token headers of the same credential ride along — the endpoint is behind Access too),
    the session cookie of the 204 answer becomes the `Cookie:` header. The pseudo-header is never sent anywhere and the secret is never printed or
    kept: only the cookie reaches the scan. The endpoint exists only on staging and local (404 elsewhere, production included), and the server
    refuses any e-mail that is not a seeded stand account, whatever the signature. A manual `Cookie:` still works when there is no pseudo-header.
    Dot-sourced by dast.ps1; tested by tests/Scripts/Test-Dast.ps1.
#>

$script:StandSessionHeader = 'X-Flowos-Stand-Session'

function Get-StandSessionSignature {
    param([Parameter(Mandatory)][string]$Secret, [Parameter(Mandatory)][string]$Payload)
    $hmac = [System.Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($Secret))
    ([BitConverter]::ToString($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($Payload))) -replace '-', '').ToLowerInvariant()
}

function Invoke-StandSessionPost {
    param([string]$Uri, [hashtable]$Headers, [hashtable]$Body)
    $r = Invoke-WebRequest -Method Post -Uri $Uri -Headers $Headers -Body $Body -SkipHttpErrorCheck -MaximumRedirection 0
    @{ Status = [int]$r.StatusCode; SetCookie = @($r.Headers['Set-Cookie']) }
}

function Expand-StandSessionHeader {
    param(
        [string[]]$Headers = @(),
        [Parameter(Mandatory)][string]$BaseUrl,
        [scriptblock]$Post = { param($Uri, $Headers, $Body) Invoke-StandSessionPost -Uri $Uri -Headers $Headers -Body $Body },
        [long]$NowUnix = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    )
    $prefix = "$($script:StandSessionHeader):"
    $line = $Headers | Where-Object { $_.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1
    if (-not $line) { return $Headers }

    $value = $line.Substring($prefix.Length).Trim()
    $split = $value.IndexOf(';')
    if ($split -lt 1 -or $split -eq $value.Length - 1) { throw "stand session: the header is «$($script:StandSessionHeader): <e-mail>;<secret>»." }
    $email = $value.Substring(0, $split).Trim().ToLowerInvariant()
    $secret = $value.Substring($split + 1).Trim()

    $exp = $NowUnix + 15 * 60
    $sig = Get-StandSessionSignature -Secret $secret -Payload "$email|$exp"
    $access = @{}
    foreach ($h in $Headers) {
        $name, $v = $h -split ':\s*', 2
        if ($name -like 'CF-Access-*') { $access[$name] = $v }
    }

    $reply = & $Post "$($BaseUrl.TrimEnd('/'))/account/stand-session" $access @{ email = $email; exp = $exp; sig = $sig }
    if ($reply.Status -ne 204) {
        # The stand answers every refusal with a bare 404 (no body, no redirect), so the two causes are told apart by the status alone.
        $why = if ($reply.Status -ge 300 -and $reply.Status -lt 400) { 'redirected: Cloudflare Access did not accept the service token' }
               elseif ($reply.Status -eq 404) { 'the route is off on that host, the signature was wrong, or the account is not a seeded stand account' }
               else { 'unexpected answer' }
        throw "stand sign-in refused: HTTP $($reply.Status) ($why)."
    }
    $cookie = @($reply.SetCookie) | Where-Object { $_ -match '^\.AspNetCore\.|^FlowOS' } | Select-Object -First 1
    if (-not $cookie) { throw 'stand sign-in answered, but no session cookie came back.' }

    @($Headers | Where-Object { -not $_.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -and -not $_.StartsWith('Cookie:', [StringComparison]::OrdinalIgnoreCase) }) + "Cookie: $(($cookie -split ';')[0])"
}
