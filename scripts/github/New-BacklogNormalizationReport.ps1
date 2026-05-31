[CmdletBinding()]
param(
    [string]$MapFile,
    [string]$OutFile,
    [switch]$Archive
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$modulePath = Join-Path $PSScriptRoot 'FlowOS.GitHub.psm1'
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$defaults = Get-FlowOSBacklogDefaults
if (-not $MapFile) { $MapFile = $defaults.BacklogMapFile }
if (-not $OutFile) { $OutFile = $defaults.RoadmapNormalizationReport }

$map = Get-FlowOSTargetBacklogMap -MapFile $MapFile
$capabilities = Test-FlowOSGitHubCapabilities
$relations = Test-FlowOSBacklogHierarchy -BacklogMap $map

$report = New-Object System.Collections.Generic.List[string]
$report.Add('# FlowOS Backlog Normalization Report')
$report.Add('')
$report.Add("Generated: $(Get-Date -Format 'u')")
$report.Add('')
$report.Add('## Command evidence')
$report.Add('- `flowos-github auth check --capabilities`')
$report.Add('- `flowos-github state export`')
$report.Add('- `flowos-github backlog normalize`')
$report.Add('- `flowos-github relation repair`')
$report.Add('')
$report.Add('## Target hierarchy')
foreach ($group in $map.Groups) {
    $report.Add("### $($group.Name)")
    if ($group.Description) { $report.Add("- $($group.Description)") }
    if ($group.RecommendedMilestone) { $report.Add("- Recommended milestone: $($group.RecommendedMilestone)") }
    if ($group.RecommendedWorkType) { $report.Add("- Recommended work type: $($group.RecommendedWorkType)") }
    foreach ($relation in $group.Relations) {
        $report.Add("- #$($relation.Parent) -> $([string]::Join(', ', ($relation.Children | ForEach-Object { "#$($_)" })))")
    }
    $report.Add('')
}
$report.Add('## Relation verification status')
$report.Add("- State: $($relations.State)")
$report.Add('')
if ($relations.MissingRelations.Count -gt 0) {
    $report.Add('### Missing relations')
    foreach ($missing in $relations.MissingRelations) {
        $report.Add("- Parent #$($missing.Parent) -> Child #$($missing.Child); actual parent: $($missing.ActualParent)")
    }
    $report.Add('')
}
$report.Add('## Capability verification')
foreach ($property in $capabilities.PSObject.Properties) {
    $report.Add("- $($property.Name): $($property.Value)")
}
$report.Add('')
$report.Add('## Milestone distribution notes')
foreach ($group in $map.Groups) {
    if ($group.RecommendedMilestone) { $report.Add("- $($group.Name): $($group.RecommendedMilestone)") }
}
$report.Add('')
$report.Add('## Open decisions')
if ($map.OpenDecisions.Count -gt 0) {
    foreach ($decision in $map.OpenDecisions) {
        $report.Add("- #$($decision.Issue): $($decision.Notes)")
    }
} else {
    $report.Add('- none')
}
$report.Add('')
$report.Add('## Manual verification required')
if ($relations.State -eq 'MANUAL_VERIFICATION_REQUIRED' -or $capabilities.ProjectsV2Query -eq 'ManualVerificationRequired' -or $capabilities.ProjectFieldsQuery -eq 'ManualVerificationRequired' -or $capabilities.SubIssueMutation -eq 'ManualVerificationRequired') {
    $report.Add('- Backlog relation verification or GitHub Project v2 capability is not fully automatic in this session.')
    $report.Add('- Follow printed manual instructions from command output to complete verification.')
} else {
    $report.Add('- None identified in automation output.')
}
$report.Add('')
$report.Add('## Recommended next actions')
$report.Add('- Review missing relations and resolve safe ones with `flowos-github relation repair --apply --confirm`.')
$report.Add('- For ManualOnly items, apply via GitHub UI or `flowos-github relation apply --plan <plan.json> --confirm`.')
$report.Add('- Normalize milestones using `flowos-github milestone normalize --apply --confirm`.')
$report.Add('- Verify Project v2 field updates and use `Set-ProjectFields.ps1` when supported.')

$parent = Split-Path -Path $OutFile -Parent
if ($parent -and -not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
Set-Content -Path $OutFile -Value ($report -join "`n")
Write-Host "Normalization report written to $OutFile"

if ($Archive) {
    $archiveDir = Join-Path $parent 'archive'
    if (-not (Test-Path $archiveDir)) { New-Item -ItemType Directory -Path $archiveDir -Force | Out-Null }
    $archivePath = Join-Path $archiveDir "roadmap-normalization-$(Get-Date -Format 'yyyyMMddHHmmss').md"
    Set-Content -Path $archivePath -Value ($report -join "`n")
    Write-Host "Archive copy written to $archivePath"
}
