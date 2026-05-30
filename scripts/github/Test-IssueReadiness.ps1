[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [int]$Issue,
    [string]$Preset,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force

Test-FlowOSGhAuth
$issueData = Get-FlowOSIssue -Issue $Issue

if ($Preset -eq "ProcessGuardParity") {
    $result = Test-FlowOSIssueProcessGuardParity -Issue $issueData
    Write-Host "Issue #$Issue readiness: $($result.State)"
    Write-Host "Preset: ProcessGuardParity"

    Write-Host "Missing hard blockers:"
    if ($result.Missing.Count -eq 0) {
        Write-Host "  - none"
    } else {
        foreach ($b in $result.Missing) { Write-Host "  - $b" }
    }

    Write-Host "Soft warnings:"
    if ($result.Warnings.Count -eq 0) {
        Write-Host "  - none"
    } else {
        foreach ($w in $result.Warnings) { Write-Host "  - $w" }
    }

    Write-Host "Manual verification required:"
    Write-Host "  - none"

    if ($result.State -eq "BLOCKED") { exit 2 }
    if ($result.State -eq "WARN") { exit 1 }
    exit 0
}

$result = Test-FlowOSIssueReadiness -Issue $issueData -Strict:$Strict

Write-Host "Issue #$Issue readiness: $($result.State)"
if ($Preset) {
    Write-Host "Preset: $Preset"
}

Write-Host "Missing hard blockers:"
if ($result.Blockers.Count -eq 0) {
    Write-Host "  - none"
} else {
    foreach ($b in $result.Blockers) { Write-Host "  - $b" }
}

Write-Host "Soft warnings:"
if ($result.Warnings.Count -eq 0) {
    Write-Host "  - none"
} else {
    foreach ($w in $result.Warnings) { Write-Host "  - $w" }
}

Write-Host "Manual verification required:"
if ($result.ManualSteps.Count -eq 0) {
    Write-Host "  - none"
} else {
    foreach ($m in $result.ManualSteps) { Write-Host "  - $m" }
}

if ($result.State -eq "BLOCKED") {
    exit 2
}

if ($result.State -eq "WARN") {
    exit 1
}

exit 0
