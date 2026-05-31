[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$OutFile = "docs/reports/release-readiness.md",
    [string]$Milestone,
    [int]$Limit = 200,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

if ([string]::IsNullOrWhiteSpace($Milestone)) {
    $Milestone = if ($env:FLOWOS_DEFAULT_MILESTONE) { $env:FLOWOS_DEFAULT_MILESTONE } else { "M0 - Foundation & Pre-MVP Setup" }
}

$repo = Get-FlowOSRepository
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$targetPath = Join-Path $repoRoot $OutFile
$targetDir = Split-Path $targetPath -Parent
if (-not (Test-Path $targetDir)) {
    if ($PSCmdlet.ShouldProcess($targetDir, "Create report directory")) {
        New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    }
}

$search = "is:open milestone:`"$Milestone`""
$result = Invoke-FlowOSGhJson -Args @(
    "issue", "list",
    "--repo", $repo.Repository,
    "--state", "open",
    "--limit", "$Limit",
    "--search", $search,
    "--json", "number,title,url"
)
if (-not $result.Success) {
    throw "Failed to list milestone issues. $($result.Error)`n$($result.Raw)"
}

$rows = New-Object System.Collections.Generic.List[object]
foreach ($item in @($result.Data)) {
    $fullIssue = Get-FlowOSIssue -Issue $item.number
    $check = Test-FlowOSIssueReadiness -Issue $fullIssue -Strict:$Strict
    $rows.Add([pscustomobject]@{
        Number = $item.number
        Title = $item.title
        Url = $item.url
        State = $check.State
        Blockers = @($check.Blockers)
        Warnings = @($check.Warnings)
        Manual = @($check.ManualSteps)
    }) | Out-Null
}

$ordered = @($rows | Sort-Object Number)
$blockedIssues = @($ordered | Where-Object { $_.State -eq "BLOCKED" })
$warnIssues = @($ordered | Where-Object { $_.State -eq "WARN" })
$passIssues = @($ordered | Where-Object { $_.State -eq "PASS" })

$blockerCount = 0
$warningCount = 0
$manualCount = 0
foreach ($r in $ordered) {
    $blockerCount += @($r.Blockers).Count
    $warningCount += @($r.Warnings).Count
    $manualCount += @($r.Manual).Count
}

# Deterministic weighted scoring model for release readiness.
$maxScore = 100
$score = $maxScore - ($blockerCount * 10) - ($warningCount * 2) - $manualCount
if ($score -lt 0) { $score = 0 }
if ($score -gt $maxScore) { $score = $maxScore }

$gateStatus = "GREEN"
if ($blockedIssues.Count -gt 0) {
    $gateStatus = "RED"
} elseif ($warnIssues.Count -gt 0 -or $manualCount -gt 0) {
    $gateStatus = "YELLOW"
}

$implementationBlocked = if ($blockedIssues.Count -gt 0) { "Yes" } else { "No" }

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("# Release Readiness Report")
$lines.Add("")
$lines.Add("- Milestone: $Milestone")
$lines.Add("- Issues analyzed: $($ordered.Count)")
$lines.Add("- Gate status: $gateStatus")
$lines.Add("- Readiness score: $score/$maxScore")
$lines.Add("- Implementation blocked: $implementationBlocked")
$lines.Add("")
$lines.Add("## Scoring Model")
$lines.Add("- Start at 100.")
$lines.Add("- Subtract 10 for each blocker.")
$lines.Add("- Subtract 2 for each warning.")
$lines.Add("- Subtract 1 for each manual verification step.")
$lines.Add("- Clamp score to 0..100.")
$lines.Add("")
$lines.Add("## Inventory")
$lines.Add("- BLOCKED issues: $($blockedIssues.Count)")
$lines.Add("- WARN issues: $($warnIssues.Count)")
$lines.Add("- PASS issues: $($passIssues.Count)")
$lines.Add("- Total blockers: $blockerCount")
$lines.Add("- Total warnings: $warningCount")
$lines.Add("- Total manual verification items: $manualCount")
$lines.Add("")
$lines.Add("## Blocking Issues")
if ($blockedIssues.Count -eq 0) {
    $lines.Add("- none")
} else {
    foreach ($r in $blockedIssues) {
        $top = if (@($r.Blockers).Count -gt 0) { $r.Blockers[0] } else { "Unknown blocker" }
        $lines.Add("- [#$($r.Number)]($($r.Url)): $top")
    }
}
$lines.Add("")
$lines.Add("## High-Risk Warnings")
if ($warnIssues.Count -eq 0) {
    $lines.Add("- none")
} else {
    foreach ($r in $warnIssues) {
        $top = if (@($r.Warnings).Count -gt 0) { $r.Warnings[0] } else { "Manual verification required" }
        $lines.Add("- [#$($r.Number)]($($r.Url)): $top")
    }
}
$lines.Add("")
$lines.Add("## Recommended Next Actions")
if ($blockedIssues.Count -gt 0) {
    $lines.Add("- Resolve all blocking issues before implementation continues.")
}
if ($warnIssues.Count -gt 0 -or $manualCount -gt 0) {
    $lines.Add("- Complete Project field manual verification (Status, Readiness, Iteration) for WARN issues.")
}
if ($blockedIssues.Count -eq 0 -and $warnIssues.Count -eq 0) {
    $lines.Add("- Proceed with implementation for Ready issues.")
}

if ($PSCmdlet.ShouldProcess($targetPath, "Write release readiness report")) {
    Set-Content -Path $targetPath -Value ($lines -join [Environment]::NewLine)
}

Write-Host "Generated report:"
Write-Host " - $targetPath"
