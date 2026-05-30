[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Epic", "Feature", "Task", "Bug")]
    [string]$Type,
    [Parameter(Mandatory = $true)]
    [ValidateSet("Discovery", "Design", "Implementation", "Testing", "Documentation", "ProcessAutomation")]
    [string]$WorkType,
    [string]$ParentLink,
    [string]$TraceIds = "TRC-TBD-PROCESS-GOVERNANCE",
    [string]$OutFile
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force

$workTypeDisplay = if ($WorkType -eq "ProcessAutomation") { "Process/Automation" } else { $WorkType }

$baseBody = switch ($Type) {
    "Epic" { New-FlowOSEpicIssueBody -TraceScope $TraceIds }
    "Feature" {
        if (-not $ParentLink) { throw "-ParentLink is required for Feature." }
        New-FlowOSFeatureIssueBody -ParentLink $ParentLink -TraceIds $TraceIds
    }
    "Task" {
        if (-not $ParentLink) { throw "-ParentLink is required for Task." }
        New-FlowOSTaskIssueBody -ParentLink $ParentLink -TraceIds $TraceIds
    }
    "Bug" { New-FlowOSBugIssueBody -TraceIds $TraceIds }
}

$lifecycle = @"

## Delivery lifecycle metadata
Planning phase: TBD (Quarterly Planning / Monthly Refinement / Iteration Planning)
Work type: $workTypeDisplay
Design status: TBD (`Design Needed` / `Design Ready`)
Implementation readiness: TBD (`Needs Refinement` / `Ready`)

## Test expectations
- [ ] Unit tests
- [ ] Integration tests
- [ ] Manual verification notes

## Documentation impact
- [ ] No documentation update required
- [ ] Documentation update required (list docs and sections)
"@

$body = "$baseBody`n$lifecycle"

if ($OutFile) {
    if ($PSCmdlet.ShouldProcess($OutFile, "Write generated $Type delivery issue body")) {
        Set-Content -Path $OutFile -Value $body
    }
    return
}

$body
