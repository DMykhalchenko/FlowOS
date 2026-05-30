[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [int]$Issue,
    [Parameter(Mandatory = $true)]
    [ValidateSet("Design", "Implementation", "PRReview", "IterationPlanning")]
    [string]$Phase,
    [Parameter(Mandatory = $true)]
    [ValidateSet("PASS", "WARN", "BLOCKED")]
    [string]$State,
    [Parameter(Mandatory = $true)]
    [string]$Command,
    [string[]]$Warnings = @(),
    [string[]]$Evidence = @(),
    [string[]]$Checklist = @(),
    [string]$Decision = "Go with manual verification required."
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$repo = Get-FlowOSRepository

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("Readiness check update ($Phase phase): $State.")
$lines.Add("")
$lines.Add("Command evidence:")
$lines.Add('```text')
$lines.Add($Command)
$lines.Add('```')

if ($Warnings.Count -gt 0) {
    $lines.Add("")
    $lines.Add("Warnings:")
    foreach ($warning in $Warnings) {
        $lines.Add("- $warning")
    }
}

if ($Evidence.Count -gt 0) {
    $lines.Add("")
    $lines.Add("Verification evidence:")
    foreach ($e in $Evidence) {
        $lines.Add("- $e")
    }
}

$lines.Add("")
$lines.Add("Decision:")
$lines.Add("- $Decision")

if ($Checklist.Count -gt 0) {
    $lines.Add("")
    $lines.Add("Manual verification checklist:")
    $index = 1
    foreach ($item in $Checklist) {
        $lines.Add("$index. $item")
        $index++
    }
}

$body = $lines -join [Environment]::NewLine

# Guardrail: block malformed escaped/literal newline markers from being published.
if (Test-FlowOSLiteralNewlineMarkers -Text $body) {
    throw "Readiness summary body contains literal newline markers ('\\n' or '/n'). Fix formatting before publishing."
}

& gh issue comment "$Issue" --repo $repo.Repository --body $body | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish readiness summary for issue #$Issue."
}

Write-Host "Published readiness summary to issue #$Issue."
