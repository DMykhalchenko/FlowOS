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

function New-Reports {
    param([string]$Zap = '{"site":[{"alerts":[]}]}', [string]$Nuclei = '', [string]$Testssl = '[]', [switch]$NoZap)
    $d = Join-Path ([IO.Path]::GetTempPath()) ("dast-test-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $d | Out-Null
    if (-not $NoZap) { Set-Content (Join-Path $d 'zap.json') $Zap }
    Set-Content (Join-Path $d 'nuclei.jsonl') $Nuclei
    Set-Content (Join-Path $d 'testssl.json') $Testssl
    return $d
}

function Invoke-Dast {
    param([string]$Dir, [string]$Url = 'https://staging.mykhalchenko.org')
    $out = & pwsh -NoProfile -File $script -BaseUrl $Url -OutDir $Dir -EvaluateOnly 2>&1 | Out-String
    return @{ Out = $out; Code = $LASTEXITCODE }
}

function Zap([int]$risk, [int]$confidence) {
    "{`"site`":[{`"alerts`":[{`"name`":`"Thing`",`"riskcode`":`"$risk`",`"confidence`":`"$confidence`",`"instances`":[{}]}]}]}"
}

$r = Invoke-Dast (New-Reports)
Assert-True ($r.Code -eq 0) "control: empty reports are exit 0 (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Zap (Zap 3 3))
Assert-True ($r.Code -eq 1 -and $r.Out -match 'BLOCKING') "ZAP High at High confidence blocks (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Zap (Zap 3 4))
Assert-True ($r.Code -eq 1) "ZAP High at Confirmed confidence blocks (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Zap (Zap 3 2))
Assert-True ($r.Code -eq 0 -and $r.Out -match 'not confirmed') "ZAP High at Medium confidence is visible and does not block (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Zap (Zap 2 3))
Assert-True ($r.Code -eq 0) "ZAP Medium at High confidence does not block (got $($r.Code))"

$nuc = '{"info":{"name":"Exposed env file","severity":"high"},"matched-at":"http://x/.env"}'
$r = Invoke-Dast (New-Reports -Nuclei $nuc)
Assert-True ($r.Code -eq 1 -and $r.Out -match 'Exposed env file') "Nuclei high blocks and is named (got $($r.Code))"

$nucMed = '{"info":{"name":"Missing header","severity":"medium"},"matched-at":"http://x/"}'
$r = Invoke-Dast (New-Reports -Nuclei $nucMed)
Assert-True ($r.Code -eq 0) "Nuclei medium does not block (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Testssl '[{"id":"SWEET32","severity":"HIGH","finding":"vulnerable"}]')
Assert-True ($r.Code -eq 1) "testssl HIGH blocks (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Testssl '[{"id":"cert","severity":"OK","finding":"fine"},{"id":"HSTS","severity":"MEDIUM","finding":"short"}]')
Assert-True ($r.Code -eq 0) "testssl OK and MEDIUM do not block (got $($r.Code))"

$r = Invoke-Dast (New-Reports -NoZap)
Assert-True ($r.Code -eq 4 -and $r.Out -match 'NO REPORT') "a scanner with no report is exit 4, not clean (got $($r.Code))"

$r = Invoke-Dast (New-Reports -Zap 'not json')
Assert-True ($r.Code -eq 4) "an unreadable report is exit 4, not clean (got $($r.Code))"

foreach ($mode in 'passive', 'active') {
    foreach ($url in 'https://flowos.in.ua', 'https://app.mykhalchenko.org', 'https://grafana.flowos.in.ua') {
        $out = & pwsh -NoProfile -File $script -BaseUrl $url -Mode $mode -OutDir (Join-Path ([IO.Path]::GetTempPath()) 'dast-refused') 2>&1 | Out-String
        Assert-True ($LASTEXITCODE -eq 3 -and $out -match 'REFUSED') "$mode scan of $url is refused (got $LASTEXITCODE)"
    }
}

if ($failures -gt 0) { Write-Host "$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "all passed" -ForegroundColor Green
