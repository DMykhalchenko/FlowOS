[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$OutDir = "docs/reports",
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$targetDir = Join-Path $repoRoot $OutDir
if (-not (Test-Path $targetDir)) {
    if ($PSCmdlet.ShouldProcess($targetDir, "Create refinement report directory")) {
        New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    }
}

$m0Milestone = "M0 - Foundation & Pre-MVP Setup"
$m1Milestone = "M1 - Core Operations MVP"

$m0OutFile = Join-Path $targetDir "m0-refinement.md"
$m1OutFile = Join-Path $targetDir "m1-refinement.md"

& pwsh -NoProfile (Join-Path $PSScriptRoot "New-PlanningReport.ps1") `
    -Phase MonthlyRefinement `
    -Milestone $m0Milestone `
    -OutFile $m0OutFile `
    -Strict:$Strict
if ($LASTEXITCODE -ne 0) {
    throw "Failed to generate m0 refinement report."
}

& pwsh -NoProfile (Join-Path $PSScriptRoot "New-PlanningReport.ps1") `
    -Phase MonthlyRefinement `
    -Milestone $m1Milestone `
    -OutFile $m1OutFile `
    -Strict:$Strict
if ($LASTEXITCODE -ne 0) {
    throw "Failed to generate m1 refinement report."
}

Write-Host "Generated refinement reports:"
Write-Host " - $m0OutFile"
Write-Host " - $m1OutFile"
