[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Epic","Feature","Task","Bug")]
    [string]$Type,
    [string]$ParentLink,
    [string]$TraceIds = "TRC-TBD-PROCESS-GOVERNANCE",
    [ValidateSet("S1","S2","S3","S4")]
    [string]$Severity = "S3",
    [ValidateSet("yes","no")]
    [string]$RegressionTestNeeded = "yes",
    [string]$OutFile
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$modulePath = Join-Path $PSScriptRoot "FlowOS.GitHub.psm1"
Import-Module $modulePath -Force

$body = switch ($Type) {
    "Epic" {
        New-FlowOSEpicIssueBody -TraceScope $TraceIds
    }
    "Feature" {
        if (-not $ParentLink) { throw "-ParentLink is required for Feature." }
        New-FlowOSFeatureIssueBody -ParentLink $ParentLink -TraceIds $TraceIds
    }
    "Task" {
        if (-not $ParentLink) { throw "-ParentLink is required for Task." }
        New-FlowOSTaskIssueBody -ParentLink $ParentLink -TraceIds $TraceIds
    }
    "Bug" {
        New-FlowOSBugIssueBody -Severity $Severity -RegressionTestNeeded $RegressionTestNeeded -TraceIds $TraceIds
    }
}

if ($OutFile) {
    if ($PSCmdlet.ShouldProcess($OutFile, "Write generated $Type issue body")) {
        Set-Content -Path $OutFile -Value $body
    }
    return
}

$body
