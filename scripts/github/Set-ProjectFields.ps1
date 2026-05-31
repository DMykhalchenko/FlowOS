[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$MapFile,
    [string]$ProjectName,
    [string]$Group,
    [switch]$WhatIf,
    [switch]$Confirm
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$modulePath = Join-Path $PSScriptRoot 'FlowOS.GitHub.psm1'
Import-Module $modulePath -Force
Import-FlowOSEnv
Test-FlowOSGhAuth

$defaults = Get-FlowOSBacklogDefaults
if (-not $MapFile) { $MapFile = $defaults.BacklogMapFile }
if (-not $ProjectName) { $ProjectName = $defaults.DefaultProjectRoadmap }

$map = Get-FlowOSTargetBacklogMap -MapFile $MapFile
$projects = Get-FlowOSProjectsV2
$project = $projects | Where-Object { $_.Title -ieq $ProjectName } | Select-Object -First 1
if (-not $project) {
    $available = ($projects | ForEach-Object { $_.Title } | Sort-Object -Unique) -join ', '
    throw "Project v2 named '$ProjectName' was not found. Available projects: $available"
}

$fields = Get-FlowOSProjectFields -ProjectId $project.Id
$workTypeField = $fields | Where-Object { $_.Name -ieq 'Work Type' -or $_.Name -ieq 'WorkType' }
if (-not $workTypeField) {
    Write-Warning "Project field 'Work Type' was not found in project '$ProjectName'."
}

$targets = @()
foreach ($group in $map.Groups) {
    if ($Group -and $group.Name -ine $Group) { continue }
    foreach ($relation in $group.Relations) {
        if ($group.RecommendedWorkType) {
            $targets += [pscustomobject]@{ Issue = $relation.Parent; WorkType = $group.RecommendedWorkType }
            foreach ($child in $relation.Children) {
                $targets += [pscustomobject]@{ Issue = $child; WorkType = $group.RecommendedWorkType }
            }
        }
    }
}

if ($targets.Count -eq 0 -or -not $workTypeField) {
    Write-Host 'No project field updates possible with current backlog map and project field definitions.'
    return
}

$successCount = 0
$failureCount = 0
foreach ($target in $targets | Sort-Object Issue -Unique) {
    $issueNumber = $target.Issue
    $recommended = $target.WorkType
    $items = Get-FlowOSIssueProjectItems -Issue $issueNumber
    if ($items.Count -eq 0) {
        Write-Warning "No project item found for issue #$issueNumber. Skipping."
        $failureCount++
        continue
    }

    $itemId = $items[0].Id
    $option = $workTypeField.Options | Where-Object { $_.Name -ieq $recommended } | Select-Object -First 1
    if (-not $option) {
        Write-Warning "Option '$recommended' not found for field '$($workTypeField.Name)' on project '$ProjectName'."
        $failureCount++
        continue
    }

    $fieldValue = @{ singleSelectOptionId = $option.Id }
    $result = Set-FlowOSProjectFieldValue -ProjectId $project.Id -ProjectItemId $itemId -FieldId $workTypeField.Id -Value $fieldValue
    if ($result.Success) {
        Write-Host "Requested Project field update for issue #$issueNumber: $($workTypeField.Name) = $recommended"
        $successCount++
    } elseif ($result.Skipped) {
        Write-Host "Skipped Project field update for issue #$issueNumber."
    } else {
        Write-Warning "Project field update failed for issue #$issueNumber: $($result.Message)"
        if ($result.ManualInstructions) { Write-Host "Manual instruction: $($result.ManualInstructions)" }
        $failureCount++
    }
}

Write-Host "Project field normalization summary: Success=$successCount, Failed=$failureCount"
