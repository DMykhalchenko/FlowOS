#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/security/dast.ps1 — the staging DAST verdict and its refusals (#9892).
.DESCRIPTION
    Runs the script with -EvaluateOnly on hand-written reports and pins the threshold: only a CONFIRMED High or
    Critical is exit 1 (ZAP risk High at confidence High/Confirmed, a Nuclei high/critical match, a testssl HIGH/CRITICAL);
    a High at Medium confidence, and anything Medium or lower, is printed and does not block; a scanner with no report is
    exit 4, never a clean run. Also pins that production is refused (exit 3), passively and actively, before anything runs.
    The control: a report with nothing in it is exit 0, so the instrument has shown it can say «no».

    Run with: pwsh tests/Scripts/Test-Dast.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0
$script = (Resolve-Path (Join-Path $PSScriptRoot "../../scripts/security/dast.ps1")).Path

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) { Write-Host "FAIL: $Label" -ForegroundColor Red; $script:failures++ }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

function Write-ReportSet {
    param([string]$Zap = '{"site":[{"alerts":[]}]}', [string]$Nuclei = '', [string]$Testssl = '[]', [switch]$NoZap)
    $d = Join-Path ([IO.Path]::GetTempPath()) ("dast-test-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $d | Out-Null
    if (-not $NoZap) { Set-Content (Join-Path $d 'zap.json') $Zap }
    Set-Content (Join-Path $d 'nuclei.jsonl') $Nuclei
    Set-Content (Join-Path $d 'testssl.json') $Testssl
    return $d
}

function Invoke-Dast {
    param([string]$Dir, [string]$Url = 'https://staging.mykhalchenko.org', [string]$Scanners = 'all')
    $out = & pwsh -NoProfile -File $script -BaseUrl $Url -OutDir $Dir -Scanners $Scanners -EvaluateOnly 2>&1 | Out-String
    return @{ Out = $out; Code = $LASTEXITCODE }
}

function Zap([int]$risk, [int]$confidence) {
    "{`"site`":[{`"alerts`":[{`"name`":`"Thing`",`"riskcode`":`"$risk`",`"confidence`":`"$confidence`",`"instances`":[{}]}]}]}"
}

$r = Invoke-Dast (Write-ReportSet)
Assert-True ($r.Code -eq 0) "control: empty reports are exit 0 (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Zap (Zap 3 3))
Assert-True ($r.Code -eq 1 -and $r.Out -match 'BLOCKING') "ZAP High at High confidence blocks (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Zap (Zap 3 4))
Assert-True ($r.Code -eq 1) "ZAP High at Confirmed confidence blocks (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Zap (Zap 3 2))
Assert-True ($r.Code -eq 0 -and $r.Out -match 'not confirmed') "ZAP High at Medium confidence is visible and does not block (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Zap (Zap 2 3))
Assert-True ($r.Code -eq 0) "ZAP Medium at High confidence does not block (got $($r.Code))"

$nuc = '{"info":{"name":"Exposed env file","severity":"high"},"matched-at":"http://x/.env"}'
$r = Invoke-Dast (Write-ReportSet -Nuclei $nuc)
Assert-True ($r.Code -eq 1 -and $r.Out -match 'Exposed env file') "Nuclei high blocks and is named (got $($r.Code))"

$nucMed = '{"info":{"name":"Missing header","severity":"medium"},"matched-at":"http://x/"}'
$r = Invoke-Dast (Write-ReportSet -Nuclei $nucMed)
Assert-True ($r.Code -eq 0) "Nuclei medium does not block (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Testssl '[{"id":"SWEET32","severity":"HIGH","finding":"vulnerable"}]')
Assert-True ($r.Code -eq 1) "testssl HIGH blocks (got $($r.Code))"

# #11439 — the ZAP-only mode of a runner's self-contained stack: Nuclei and testssl are not run, so their reports are not required.
function Write-ZapOnlyReportSet {
    param([string]$Zap = '{"site":[{"alerts":[]}]}', [switch]$NoZap)
    $d = Write-ReportSet -Zap $Zap -NoZap:$NoZap
    Remove-Item (Join-Path $d 'nuclei.jsonl'), (Join-Path $d 'testssl.json')
    return $d
}

$r = Invoke-Dast (Write-ZapOnlyReportSet) -Url 'http://localhost:8080' -Scanners zap
Assert-True ($r.Code -eq 0) "zap-only: a clean ZAP report alone is exit 0 (got $($r.Code))"

$r = Invoke-Dast (Write-ZapOnlyReportSet) -Url 'http://localhost:8080'
Assert-True ($r.Code -eq 4 -and $r.Out -match 'nuclei') "control: the same directory without -Scanners zap is NO REPORT from nuclei, exit 4 (got $($r.Code))"

$r = Invoke-Dast (Write-ZapOnlyReportSet -NoZap) -Url 'http://localhost:8080' -Scanners zap
Assert-True ($r.Code -eq 4 -and $r.Out -match 'zap') "zap-only: no ZAP report is exit 4, never clean (got $($r.Code))"

$r = Invoke-Dast (Write-ZapOnlyReportSet -Zap (Zap 3 3)) -Url 'http://localhost:8080' -Scanners zap
Assert-True ($r.Code -eq 1 -and $r.Out -match 'BLOCKING') "zap-only: a confirmed High still blocks (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Testssl '[{"id":"cert","severity":"OK","finding":"fine"},{"id":"HSTS","severity":"MEDIUM","finding":"short"}]')
Assert-True ($r.Code -eq 0) "testssl OK and MEDIUM do not block (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -NoZap)
Assert-True ($r.Code -eq 4 -and $r.Out -match 'NO REPORT') "a scanner with no report is exit 4, not clean (got $($r.Code))"

$r = Invoke-Dast (Write-ReportSet -Zap 'not json')
Assert-True ($r.Code -eq 4) "an unreadable report is exit 4, not clean (got $($r.Code))"

foreach ($mode in 'passive', 'active') {
    foreach ($url in 'https://flowos.in.ua', 'https://app.mykhalchenko.org', 'https://grafana.flowos.in.ua') {
        $out = & pwsh -NoProfile -File $script -BaseUrl $url -Mode $mode -OutDir (Join-Path ([IO.Path]::GetTempPath()) 'dast-refused') 2>&1 | Out-String
        Assert-True ($LASTEXITCODE -eq 3 -and $out -match 'REFUSED') "$mode scan of $url is refused (got $LASTEXITCODE)"
    }
}

# ── the stand session (#9892 with #10061): a pseudo-header becomes a fresh Cookie at run time ─────────────────────────────────────────────
. (Join-Path $PSScriptRoot "../../scripts/security/dast-stand-session.ps1")
$secret = 'test-secret-do-not-use-xyz'
$now = 1800000000
$cf = @('CF-Access-Client-Id: id-1', 'CF-Access-Client-Secret: cf-secret-1')
$pseudo = 'X-Flowos-Stand-Session: Stand.Host@demo.flowos.ua;' + $secret
$script:posted = $null
$ok = { param($Uri, $Headers, $Body) $script:posted = @{ Uri = $Uri; Headers = $Headers; Body = $Body }; @{ Status = 204; SetCookie = @('.AspNetCore.Identity.Application=sess123; path=/; secure; httponly') } }

# the signature is the stand's: lower-case hex HMAC-SHA256 of «email|exp» — compared with an independent computation
$hm = [System.Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($secret))
$expected = ([BitConverter]::ToString($hm.ComputeHash([Text.Encoding]::UTF8.GetBytes('stand.host@demo.flowos.ua|1800000900'))) -replace '-', '').ToLowerInvariant()
Assert-True ((Get-StandSessionSignature -Secret $secret -Payload 'stand.host@demo.flowos.ua|1800000900') -eq $expected) 'the stand signature is HMAC-SHA256 hex of «email|exp»'

$plain = @('Cookie: manual=1') + $cf
Assert-True ((Expand-StandSessionHeader -Headers $plain -BaseUrl 'https://staging.test' -NowUnix $now) -join '|' -eq ($plain -join '|')) 'control: with no pseudo-header the headers are untouched (the manual cookie still works)'

$out = Expand-StandSessionHeader -Headers ($cf + @('Cookie: manual=1', $pseudo)) -BaseUrl 'https://staging.test/' -Post $ok -NowUnix $now
Assert-True ($out -contains 'Cookie: .AspNetCore.Identity.Application=sess123') 'the session cookie of the 204 answer becomes the Cookie header'
Assert-True (-not ($out | Where-Object { $_ -like 'Cookie: manual*' })) 'the stand session replaces a manual cookie'
Assert-True (-not ($out | Where-Object { $_ -like 'X-Flowos-Stand-Session*' })) 'the pseudo-header is never passed on to the scan'
Assert-True (-not (($out -join "`n").Contains($secret))) 'the stand secret appears nowhere in the headers that reach the scan'
Assert-True ($out -contains 'CF-Access-Client-Id: id-1') 'the Cloudflare Access headers are kept for the scan'
Assert-True ($script:posted.Uri -eq 'https://staging.test/account/stand-session') 'it posts to /account/stand-session of the target'
Assert-True ($script:posted.Headers['CF-Access-Client-Id'] -eq 'id-1' -and $script:posted.Headers.Count -eq 2) 'the POST carries the Cloudflare Access service token, nothing else'
Assert-True ($script:posted.Body.email -eq 'stand.host@demo.flowos.ua' -and $script:posted.Body.exp -eq 1800000900 -and $script:posted.Body.sig -eq $expected) 'the body is the lower-cased e-mail, a 15-minute expiry and the signature'

foreach ($case in @(@{ Label = 'a refusal (404)'; Reply = @{ Status = 404; SetCookie = @() }; Match = 'HTTP 404 \(the route is off' }, @{ Label = 'a Cloudflare Access redirect (302)'; Reply = @{ Status = 302; SetCookie = @() }; Match = 'Cloudflare Access did not accept' }, @{ Label = 'an answer with no cookie'; Reply = @{ Status = 204; SetCookie = @('other=1') }; Match = 'no session cookie' })) {
    $reply = $case.Reply
    $post = { param($Uri, $Headers, $Body) $reply }.GetNewClosure()
    $msg = ''
    try { Expand-StandSessionHeader -Headers @($pseudo) -BaseUrl 'https://staging.test' -Post $post -NowUnix $now | Out-Null } catch { $msg = $_.Exception.Message }
    Assert-True ($msg -match $case.Match -and -not $msg.Contains($secret)) "$($case.Label) fails loudly and never names the secret (got «$msg»)"
}

$msg = ''
try { Expand-StandSessionHeader -Headers @('X-Flowos-Stand-Session: no-separator') -BaseUrl 'https://staging.test' -Post $ok -NowUnix $now | Out-Null } catch { $msg = $_.Exception.Message }
Assert-True ($msg -match '<e-mail>;<secret>') 'a malformed pseudo-header is refused with the shape it wants'

if ($failures -gt 0) { Write-Host "$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "all passed" -ForegroundColor Green
