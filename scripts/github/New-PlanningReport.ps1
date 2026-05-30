[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("QuarterPlan", "MonthlyRefinement", "IterationPlanning", "Design", "Implementation", "PRReview", "Closeout")]
    [string]$Phase,
    [string]$Milestone,
    [string]$Iteration,
    [string]$OutFile,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv

$report = New-FlowOSPlanningReport -Phase $Phase -Milestone $Milestone -Iteration $Iteration -Strict:$Strict

if ($OutFile) {
    if ($PSCmdlet.ShouldProcess($OutFile, "Write planning report")) {
        Set-Content -Path $OutFile -Value $report
    }
    return
}

$report
