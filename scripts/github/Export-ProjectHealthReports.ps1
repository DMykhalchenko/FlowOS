[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$OutDir = "docs/reports",
    [string]$Milestone,
    [string]$Iteration,
    [int]$Limit = 200,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$defaults = Get-FlowOSDeliveryDefaults
if ([string]::IsNullOrWhiteSpace($Milestone)) {
    $Milestone = if ($env:FLOWOS_DEFAULT_MILESTONE) { $env:FLOWOS_DEFAULT_MILESTONE } else { "M0 - Foundation & Pre-MVP Setup" }
}
if ([string]::IsNullOrWhiteSpace($Iteration)) {
    $Iteration = $defaults.IterationCurrent
}

$repo = Get-FlowOSRepository
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$targetDir = Join-Path $repoRoot $OutDir
if (-not (Test-Path $targetDir)) {
    if ($PSCmdlet.ShouldProcess($targetDir, "Create reports directory")) {
        New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    }
}

$projectHealthPath = Join-Path $targetDir "project-health.md"
$iterationPath = Join-Path $targetDir "current-iteration.md"

$search = "is:open milestone:`"$Milestone`""
$result = Invoke-FlowOSGhJson -Args @(
    "issue", "list",
    "--repo", $repo.Repository,
    "--state", "open",
    "--limit", "$Limit",
    "--search", $search,
    "--json", "number,title,url,labels"
)
if (-not $result.Success) {
    throw "Failed to list milestone issues. $($result.Error)`n$($result.Raw)"
}

$issues = @($result.Data)
$rows = New-Object System.Collections.Generic.List[object]
foreach ($item in $issues) {
    $fullIssue = Get-FlowOSIssue -Issue $item.number
    $readiness = Test-FlowOSIssueReadiness -Issue $fullIssue -Strict:$Strict

    $labels = @()
    if ($item.labels) { $labels = @($item.labels | ForEach-Object { $_.name }) }
    $labelSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($l in $labels) { [void]$labelSet.Add($l) }

    $rows.Add([pscustomobject]@{
        Number = $item.number
        Title = $item.title
        Url = $item.url
        Labels = $labels
        State = $readiness.State
        BlockerCount = @($readiness.Blockers).Count
        WarningCount = @($readiness.Warnings).Count
        ManualCount = @($readiness.ManualSteps).Count
        TopFinding = if (@($readiness.Blockers).Count -gt 0) { $readiness.Blockers[0] } elseif (@($readiness.Warnings).Count -gt 0) { $readiness.Warnings[0] } elseif (@($readiness.ManualSteps).Count -gt 0) { $readiness.ManualSteps[0] } else { "none" }
        IsActive = ($labelSet.Contains("status: in-progress") -or $labelSet.Contains("status:in-progress"))
        IsReady = ($labelSet.Contains("status: ready") -or $labelSet.Contains("status:ready"))
        IsBlocked = ($labelSet.Contains("status: blocked") -or $labelSet.Contains("status:blocked"))
        Priority = ($labels | Where-Object { $_ -like "priority:*" } | Select-Object -First 1)
    }) | Out-Null
}

$ordered = @($rows | Sort-Object Number)
$blocked = @($ordered | Where-Object { $_.State -eq "BLOCKED" })
$warn = @($ordered | Where-Object { $_.State -eq "WARN" })
$pass = @($ordered | Where-Object { $_.State -eq "PASS" })
$active = @($ordered | Where-Object { $_.IsActive })
$ready = @($ordered | Where-Object { $_.IsReady })

$projectHealth = New-Object System.Collections.Generic.List[string]
$projectHealth.Add("# Project Health Report")
$projectHealth.Add("")
$projectHealth.Add("- Milestone: $Milestone")
$projectHealth.Add("- Iteration reference: $Iteration")
$projectHealth.Add("- Open issues analyzed: $($ordered.Count)")
$projectHealth.Add("- Readiness states: PASS=$($pass.Count), WARN=$($warn.Count), BLOCKED=$($blocked.Count)")
$projectHealth.Add("")
$projectHealth.Add("## Summary")
$projectHealth.Add("- BLOCKED issues require planning correction before implementation.")
$projectHealth.Add("- WARN issues require manual Project field verification or metadata normalization.")
$projectHealth.Add("- PASS issues are structurally ready according to repository readiness checks.")
$projectHealth.Add("")
$projectHealth.Add("## Issue Findings")
$projectHealth.Add("| Issue | State | Blockers | Warnings | Manual | Top finding |")
$projectHealth.Add("|---|---|---:|---:|---:|---|")
foreach ($r in $ordered) {
    $projectHealth.Add("| #$($r.Number) | $($r.State) | $($r.BlockerCount) | $($r.WarningCount) | $($r.ManualCount) | $($r.TopFinding.Replace('|','/')) |")
}
$projectHealth.Add("")
$projectHealth.Add("## Candidate Actions")
if ($blocked.Count -eq 0 -and $warn.Count -eq 0) {
    $projectHealth.Add("- No corrective actions required.")
} else {
    foreach ($r in (@($blocked) + @($warn) | Sort-Object Number)) {
        $projectHealth.Add("- [#$($r.Number)]($($r.Url)): $($r.TopFinding)")
    }
}

$iterationReport = New-Object System.Collections.Generic.List[string]
$iterationReport.Add("# Current Iteration Report")
$iterationReport.Add("")
$iterationReport.Add("- Iteration: $Iteration")
$iterationReport.Add("- Milestone scope: $Milestone")
$iterationReport.Add("- Active (status: in-progress): $($active.Count)")
$iterationReport.Add("- Ready (status: ready): $($ready.Count)")
$iterationReport.Add("")
$iterationReport.Add("## Execution Order (Ready + Active)")
$execution = @($ordered | Where-Object { $_.IsActive -or $_.IsReady } | Sort-Object @{Expression="Priority";Descending=$false}, @{Expression="Number";Descending=$false})
if ($execution.Count -eq 0) {
    $iterationReport.Add("- No ready/active issues found by labels.")
} else {
    foreach ($r in $execution) {
        $iterationReport.Add("- [#$($r.Number)]($($r.Url)) [$($r.Priority)]: $($r.Title)")
    }
}
$iterationReport.Add("")
$iterationReport.Add("## Manual Verification Required")
$iterationReport.Add("- Verify Project fields in GitHub Project: Status, Readiness, Iteration.")
$iterationReport.Add("- Confirm dependencies before moving Ready work to In Progress.")

if ($PSCmdlet.ShouldProcess($projectHealthPath, "Write project health report")) {
    Set-Content -Path $projectHealthPath -Value ($projectHealth -join [Environment]::NewLine)
}
if ($PSCmdlet.ShouldProcess($iterationPath, "Write current iteration report")) {
    Set-Content -Path $iterationPath -Value ($iterationReport -join [Environment]::NewLine)
}

Write-Host "Generated reports:"
Write-Host " - $projectHealthPath"
Write-Host " - $iterationPath"
