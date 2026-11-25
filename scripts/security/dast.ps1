# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  Dynamic scan of STAGING: ZAP, Nuclei and testssl.sh, one verdict (FlowOS#9892).

.DESCRIPTION
  -Mode passive   ZAP baseline (spider + passive rules, nothing is attacked), Nuclei, testssl.sh. Runs after a staging deploy and never blocks one.
  -Mode active    ZAP full scan (attacks the site) plus the same Nuclei and testssl.sh. Runs on a schedule. Authenticated through FLOWOS_DAST_HEADERS.

  The report is always printed. Only a CONFIRMED High or Critical fails the run (exit 1), the same shape as the Trivy image scan:
    ZAP     risk High and confidence High or Confirmed (a High risk at Medium or Low confidence is shown, not blocking)
    Nuclei  severity high or critical (a template only reports what its own matcher matched)
    testssl severity HIGH or CRITICAL
  A scanner that produced no report is exit 4, never a clean run: «cannot tell» is not «fine».

  Hard limits, enforced here and not left to the caller:
    - only an allow-listed host is scanned (staging, loopback). Production is refused with exit 3, passively or actively.
    - paths in dast-exclusions.txt are never requested (SMS, email, payments, webhooks).
    - ZAP runs at 2 threads per host with a 200 ms delay and an active scan of at most 45 minutes (5 per rule); Nuclei at 25 requests per second, High and Critical templates only, so staging is not brought down.
  FLOWOS_DAST_HEADERS (one «Name: value» per line) is the credential: the Cloudflare Access service token and the session — a hand-copied `Cookie:` or, better, `X-Flowos-Stand-Session: <seeded account e-mail>;<stand secret>`, which is exchanged for a fresh session cookie at run time (dast-stand-session.ps1). It is written to a file in -OutDir for the containers (mode 0644, because the ZAP
  user is not the node user) and deleted when the run ends; it is never put on a command line.

  -EvaluateOnly  reads the reports already in -OutDir and prints the verdict; nothing is scanned (used by tests/Scripts/Test-Dast.ps1).
  Exit: 0 no confirmed High/Critical, 1 confirmed High/Critical, 2 bad arguments, 3 refused target, 4 a scanner gave no report.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BaseUrl,
    [ValidateSet('passive', 'active')][string]$Mode = 'passive',
    [string]$OutDir = (Join-Path ([IO.Path]::GetTempPath()) 'flowos-dast'),
    [string]$Runtime = 'podman',
    # 'zap' = the ZAP scan alone, for the self-contained stack of a runner (#11439): Nuclei and testssl are not run and not required in the verdict.
    [ValidateSet('all', 'zap')][string]$Scanners = 'all',
    [string]$ExclusionsFile = (Join-Path $PSScriptRoot 'dast-exclusions.txt'),
    [int]$ZapMinutes = 0,
    [switch]$EvaluateOnly
)

$ErrorActionPreference = 'Stop'
$ZapImage = 'ghcr.io/zaproxy/zaproxy:2.16.1'
$NucleiImage = 'docker.io/projectdiscovery/nuclei:v3.11.1'
$TestsslImage = 'docker.io/drwetter/testssl.sh:3.2'
$AllowedHosts = @('staging.mykhalchenko.org', 'localhost', '127.0.0.1')

function Get-TargetRefusal([string]$url) {
    $uri = $null
    if (-not [Uri]::TryCreate($url, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -notin 'http', 'https') { return "not an http(s) URL: $url" }
    if ($uri.Host -notin $AllowedHosts) { return "host '$($uri.Host)' is not on the allow-list ($($AllowedHosts -join ', ')); production is never scanned" }
    return $null
}

function Read-ZapFindings([string]$path) {
    $json = Get-Content -Raw $path | ConvertFrom-Json
    foreach ($site in @($json.site)) {
        foreach ($alert in @($site.alerts)) {
            $risk = [int]$alert.riskcode
            $conf = [int]$alert.confidence
            [pscustomobject]@{
                Tool = 'zap'; Name = $alert.name; Severity = switch ($risk) { 3 { 'high' } 2 { 'medium' } 1 { 'low' } default { 'info' } }
                Confirmed = ($risk -ge 3 -and $conf -ge 3); Where = "$($alert.instances.Count) instance(s)"
            }
        }
    }
}

function Read-NucleiFindings([string]$path) {
    foreach ($line in Get-Content $path) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $f = $line | ConvertFrom-Json
        $sev = "$($f.info.severity)".ToLowerInvariant()
        [pscustomobject]@{
            Tool = 'nuclei'; Name = $f.info.name; Severity = $sev
            Confirmed = ($sev -in 'high', 'critical'); Where = ([Uri]"$($f.'matched-at')").AbsolutePath
        }
    }
}

function Read-TestsslFindings([string]$path) {
    foreach ($f in @(Get-Content -Raw $path | ConvertFrom-Json)) {
        $sev = "$($f.severity)".ToLowerInvariant()
        if ($sev -in 'ok', 'info', '') { continue }
        [pscustomobject]@{ Tool = 'testssl'; Name = $f.id; Severity = $sev; Confirmed = ($sev -in 'high', 'critical'); Where = "$($f.finding)".Substring(0, [Math]::Min(80, "$($f.finding)".Length)) }
    }
}

function Write-Verdict([string]$dir, [bool]$tlsExpected, [bool]$zapOnly = $false) {
    $reports = @(
        @{ Tool = 'zap'; File = 'zap.json'; Reader = ${function:Read-ZapFindings}; Required = $true },
        @{ Tool = 'nuclei'; File = 'nuclei.jsonl'; Reader = ${function:Read-NucleiFindings}; Required = (-not $zapOnly) },
        @{ Tool = 'testssl'; File = 'testssl.json'; Reader = ${function:Read-TestsslFindings}; Required = ($tlsExpected -and -not $zapOnly) }
    )
    $all = @(); $missing = @()
    foreach ($r in $reports) {
        $p = Join-Path $dir $r.File
        if (-not (Test-Path $p)) { if ($r.Required) { $missing += $r.Tool }; continue }
        try { $all += @(& $r.Reader $p) } catch { $missing += "$($r.Tool) (unreadable: $($_.Exception.Message))" }
    }
    $lines = @()
    foreach ($tool in 'zap', 'nuclei', 'testssl') {
        $mine = @($all | Where-Object Tool -eq $tool)
        $by = ($mine | Group-Object Severity | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', '
        $lines += ("{0,-8} {1}" -f $tool, $(if ($mine.Count -eq 0) { 'no findings' } else { $by }))
    }
    $blockers = @($all | Where-Object Confirmed)
    foreach ($b in $blockers) { $lines += "BLOCKING  [$($b.Tool)] $($b.Severity)  $($b.Name)  $($b.Where)" }
    foreach ($h in @($all | Where-Object { -not $_.Confirmed -and $_.Severity -in 'high', 'critical' })) { $lines += "visible   [$($h.Tool)] $($h.Severity) (not confirmed)  $($h.Name)" }
    $summary = $lines -join "`n"
    Set-Content -Path (Join-Path $dir 'dast-summary.txt') -Value $summary
    Write-Host $summary
    if ($missing.Count -gt 0) { Write-Host "NO REPORT from: $($missing -join ', ') - this is not a clean run."; return 4 }
    if ($blockers.Count -gt 0) { Write-Host "DAST: $($blockers.Count) confirmed High/Critical"; return 1 }
    Write-Host 'DAST: no confirmed High/Critical'
    return 0
}

$zapOnly = ($Scanners -eq 'zap')
$tls = $BaseUrl.StartsWith('https://', [StringComparison]::OrdinalIgnoreCase)
if ($EvaluateOnly) { exit (Write-Verdict $OutDir $tls $zapOnly) }

$refusal = Get-TargetRefusal $BaseUrl
if ($refusal) { Write-Host "REFUSED: $refusal"; exit 3 }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Get-ChildItem $OutDir -File | Remove-Item -Force
if (-not $IsWindows) { & chmod 0777 $OutDir }

$headers = @()
if ($env:FLOWOS_DAST_HEADERS) { $headers = @($env:FLOWOS_DAST_HEADERS -split "`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^[A-Za-z0-9-]+:\s*\S' }) }
# A `X-Flowos-Stand-Session: <account>;<secret>` line is turned into a fresh `Cookie:` here (dast-stand-session.ps1); a hand-copied Cookie still works without it.
. (Join-Path $PSScriptRoot 'dast-stand-session.ps1')
try { $headers = @(Expand-StandSessionHeader -Headers $headers -BaseUrl $BaseUrl) }
catch { Write-Host "STAND SESSION: $($_.Exception.Message)"; exit 2 }
$excludes = @(Get-Content $ExclusionsFile | Where-Object { $_.Trim() -and -not $_.TrimStart().StartsWith('#') } | ForEach-Object { $_.Trim() })

$props = @('scanner.threadPerHost=2', 'scanner.delayInMs=200', 'spider.maxDuration=5')
# zap-full-scan's -m bounds only the spider; without these the attack phase has no time limit (measured: 53 minutes and running, 2026-11-10).
if ($Mode -eq 'active') { $props += 'scanner.maxScanDurationInMins=45'; $props += 'scanner.maxRuleDurationInMins=5' }
for ($i = 0; $i -lt $excludes.Count; $i++) { $props += "globalexcludeurl.url_list.url($i).regex=https?://[^/]+/.*$($excludes[$i]).*" }
for ($i = 0; $i -lt $headers.Count; $i++) {
    $name, $value = $headers[$i] -split ':\s*', 2
    $props += "replacer.full_list($i).description=dast-$i"
    $props += "replacer.full_list($i).enabled=true"
    $props += "replacer.full_list($i).matchtype=REQ_HEADER"
    $props += "replacer.full_list($i).matchstr=$name"
    $props += "replacer.full_list($i).regex=false"
    $props += "replacer.full_list($i).replacement=$value"
}
$propsFile = Join-Path $OutDir 'zap.props'
Set-Content -Path $propsFile -Value $props
if (-not $IsWindows) { & chmod 0644 $propsFile }

$nucleiCfg = Join-Path $OutDir 'nuclei.yaml'
$yaml = @('rate-limit: 25', 'concurrency: 5', 'severity:', '  - high', '  - critical', 'exclude-tags:', '  - dos', '  - fuzz', '  - intrusive', '  - bruteforce', '  - default-login', '  - sqli', '  - xss')
if ($headers.Count -gt 0) { $yaml += 'header:'; $yaml += $headers | ForEach-Object { "  - '$($_ -replace "'", "''")'" } }
Set-Content -Path $nucleiCfg -Value $yaml
if (-not $IsWindows) { & chmod 0644 $nucleiCfg }

$minutes = if ($ZapMinutes -gt 0) { $ZapMinutes } elseif ($Mode -eq 'active') { 30 } else { 5 }
$zapScript = if ($Mode -eq 'active') { 'zap-full-scan.py' } else { 'zap-baseline.py' }
$net = @('--network', 'host')

Write-Host "[dast] $Mode scan of $BaseUrl (zap $minutes min, $($excludes.Count) exclusions, $($headers.Count) header(s))"
function Invoke-Scanner([string]$label, [string]$report, [string[]]$runArgs, [bool]$emptyIsClean = $false) {
    $o = & $Runtime @runArgs 2>&1
    $code = $LASTEXITCODE
    $o | Select-Object -Last 5 | ForEach-Object { Write-Host "  [$label] $_" }
    $path = Join-Path $OutDir $report
    if ($emptyIsClean -and $code -eq 0 -and -not (Test-Path $path)) { New-Item -ItemType File $path | Out-Null }
    Write-Host "[dast] $label exit $code"
}

Invoke-Scanner 'zap' 'zap.json' (@('run', '--rm') + $net + @('-v', "${OutDir}:/zap/wrk:rw,Z", $ZapImage, $zapScript, '-t', $BaseUrl, '-J', 'zap.json', '-m', "$minutes", '-I', '-z', '-configfile /zap/wrk/zap.props'))
if (-not $zapOnly) { Invoke-Scanner 'nuclei' 'nuclei.jsonl' (@('run', '--rm') + $net + @('-v', "${OutDir}:/out:rw,Z", '-v', 'flowos-nuclei-templates:/root/nuclei-templates', $NucleiImage, '-u', $BaseUrl, '-config', '/out/nuclei.yaml', '-jsonl', '-o', '/out/nuclei.jsonl')) $true }
if ($tls -and -not $zapOnly) {
    $u = [Uri]$BaseUrl
    Invoke-Scanner 'testssl' 'testssl.json' (@('run', '--rm') + $net + @('-v', "${OutDir}:/out:rw,Z", $TestsslImage, '--jsonfile', '/out/testssl.json', '--warnings', 'off', '--quiet', "$($u.Host):$($u.Port)"))
}

$verdict = Write-Verdict $OutDir $tls $zapOnly
Remove-Item -Force $propsFile, $nucleiCfg -ErrorAction SilentlyContinue
exit $verdict
