param(
    [Parameter(Mandatory = $true)]
    [string]$Owner,

    [Parameter(Mandatory = $true)]
    [string]$Repo,

    [Parameter(Mandatory = $false)]
    [string]$ProjectTitle = "FlowOS Roadmap",

    [Parameter(Mandatory = $false)]
    [switch]$RunBootstrap,

    [Parameter(Mandatory = $false)]
    [switch]$SyncFieldValues
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$commonPath = Join-Path $PSScriptRoot "lib/github-common.ps1"
if (-not (Test-Path $commonPath)) {
    throw "Common script not found: $commonPath"
}
. $commonPath

function Get-Project {
    $payload = Invoke-Gh -Args @("project","list","--owner",$Owner,"--format","json") | ConvertFrom-Json
    $project = $payload.projects | Where-Object { $_.title -eq $ProjectTitle } | Select-Object -First 1
    if (-not $project) {
        throw "Project '$ProjectTitle' not found under owner '$Owner'."
    }
    return $project
}

function Get-FieldByName {
    param([int]$ProjectNumber, [string]$FieldName)
    $fields = Invoke-Gh -Args @("project","field-list","$ProjectNumber","--owner",$Owner,"--format","json") | ConvertFrom-Json
    return $fields.fields | Where-Object { $_.name -eq $FieldName } | Select-Object -First 1
}

function Ensure-SingleSelectField {
    param(
        [int]$ProjectNumber,
        [string]$Name,
        [string[]]$Options
    )

    $existing = Get-FieldByName -ProjectNumber $ProjectNumber -FieldName $Name
    if ($existing) {
        Write-Host "[exists]  field: $Name"
        return
    }

    # gh supports comma-separated options for single select creation.
    $opts = ($Options -join ",")
    Invoke-Gh -Args @(
        "project","field-create","$ProjectNumber",
        "--owner",$Owner,
        "--name",$Name,
        "--data-type","SINGLE_SELECT",
        "--single-select-options",$opts
    ) | Out-Null
    Write-Host "[created] field: $Name"
}

function Ensure-TextField {
    param(
        [int]$ProjectNumber,
        [string]$Name
    )

    $existing = Get-FieldByName -ProjectNumber $ProjectNumber -FieldName $Name
    if ($existing) {
        Write-Host "[exists]  field: $Name"
        return
    }

    Invoke-Gh -Args @(
        "project","field-create","$ProjectNumber",
        "--owner",$Owner,
        "--name",$Name,
        "--data-type","TEXT"
    ) | Out-Null
    Write-Host "[created] field: $Name"
}

function Get-ExistingProjectItemUrls {
    param([int]$ProjectNumber)
    $items = Invoke-Gh -Args @("project","item-list","$ProjectNumber","--owner",$Owner,"--format","json") | ConvertFrom-Json
    $urls = @{}
    foreach ($item in $items.items) {
        if ($item.content -and $item.content.url) {
            $urls[$item.content.url] = $true
        }
    }
    return $urls
}

function Get-RoadmapIssues {
    $repoFull = "$Owner/$Repo"
    $json = Invoke-Gh -Args @("issue","list","--repo",$repoFull,"--state","open","--limit","500","--json","number,title,labels,url") | ConvertFrom-Json

    # Prefer type labels (robust), then fallback to title prefixes.
    $typed = $json | Where-Object {
        $names = @($_.labels | ForEach-Object { $_.name })
        $names -contains "type:epic" -or $names -contains "type:feature" -or $names -contains "type:task"
    }
    if ($typed.Count -gt 0) { return $typed }

    return $json | Where-Object { $_.title -match '^\[(Epic|Feature|Task)\]' }
}

function Add-IssuesToProject {
    param(
        [int]$ProjectNumber,
        [hashtable]$ExistingUrls
    )

    $issues = Get-RoadmapIssues
    $added = 0
    $skipped = 0

    foreach ($issue in $issues) {
        if ($ExistingUrls.ContainsKey($issue.url)) {
            Write-Host "[exists]  project-item: #$($issue.number) $($issue.title)"
            $skipped++
            continue
        }

        Invoke-Gh -Args @("project","item-add","$ProjectNumber","--owner",$Owner,"--url",$issue.url) | Out-Null
        Write-Host "[added]  project-item: #$($issue.number) $($issue.title)"
        $added++
    }

    Write-Host "Items added: $added; already linked: $skipped"
}

function Get-ProjectItems {
    param([int]$ProjectNumber)
    $items = Invoke-Gh -Args @("project","item-list","$ProjectNumber","--owner",$Owner,"--format","json") | ConvertFrom-Json
    return @($items.items)
}

function Get-FieldOptionId {
    param(
        [int]$ProjectNumber,
        [string]$FieldName,
        [string]$OptionName
    )

    $fields = Invoke-Gh -Args @("project","field-list","$ProjectNumber","--owner",$Owner,"--format","json") | ConvertFrom-Json
    $field = $fields.fields | Where-Object { $_.name -eq $FieldName } | Select-Object -First 1
    if (-not $field) { return $null }
    if (-not $field.options) { return $null }
    $opt = $field.options | Where-Object { $_.name -eq $OptionName } | Select-Object -First 1
    if ($opt) { return $opt.id }
    return $null
}

function Get-FieldId {
    param(
        [int]$ProjectNumber,
        [string]$FieldName
    )

    $fields = Invoke-Gh -Args @("project","field-list","$ProjectNumber","--owner",$Owner,"--format","json") | ConvertFrom-Json
    $field = $fields.fields | Where-Object { $_.name -eq $FieldName } | Select-Object -First 1
    if ($field) { return $field.id }
    return $null
}

function Set-ItemSingleSelect {
    param(
        [string]$ProjectId,
        [string]$ItemId,
        [string]$FieldId,
        [string]$OptionId
    )
    if (-not $FieldId -or -not $OptionId) { return }
    Invoke-Gh -Args @(
        "project","item-edit",
        "--id",$ItemId,
        "--project-id",$ProjectId,
        "--field-id",$FieldId,
        "--single-select-option-id",$OptionId
    ) | Out-Null
}

function Set-ItemText {
    param(
        [string]$ProjectId,
        [string]$ItemId,
        [string]$FieldId,
        [string]$Text
    )
    if (-not $FieldId) { return }
    Invoke-Gh -Args @(
        "project","item-edit",
        "--id",$ItemId,
        "--project-id",$ProjectId,
        "--field-id",$FieldId,
        "--text",$Text
    ) | Out-Null
}

function Select-FirstMatchingLabelValue {
    param(
        [string[]]$Labels,
        [string]$Prefix
    )
    $match = $Labels | Where-Object { $_ -like "$Prefix*" } | Select-Object -First 1
    if (-not $match) { return $null }
    return $match.Substring($Prefix.Length)
}

function Sync-RoadmapFieldValues {
    param([int]$ProjectNumber, [string]$ProjectId)

    $repoFull = "$Owner/$Repo"
    $issues = Invoke-Gh -Args @("issue","list","--repo",$repoFull,"--state","open","--limit","500","--json","number,title,labels,milestone,url") | ConvertFrom-Json
    $issueByUrl = @{}
    foreach ($i in $issues) {
        $issueByUrl[$i.url] = $i
    }

    $priorityFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Priority"
    $sizeFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Size"
    $domainFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Domain"
    $riskFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Risk"
    $targetMsFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Target Milestone"
    $statusFieldId = Get-FieldId -ProjectNumber $ProjectNumber -FieldName "Status"

    $statusBacklogId = Get-FieldOptionId -ProjectNumber $ProjectNumber -FieldName "Status" -OptionName "Backlog"
    $riskLowId = Get-FieldOptionId -ProjectNumber $ProjectNumber -FieldName "Risk" -OptionName "Low"

    $items = Get-ProjectItems -ProjectNumber $ProjectNumber
    foreach ($item in $items) {
        if (-not $item.content -or -not $item.content.url) { continue }
        if (-not $issueByUrl.ContainsKey($item.content.url)) { continue }

        $issue = $issueByUrl[$item.content.url]
        $labelNames = @($issue.labels | ForEach-Object { $_.name })

        $priority = Select-FirstMatchingLabelValue -Labels $labelNames -Prefix "priority:"
        if ($priority) {
            $priorityOptionId = Get-FieldOptionId -ProjectNumber $ProjectNumber -FieldName "Priority" -OptionName $priority
            Set-ItemSingleSelect -ProjectId $ProjectId -ItemId $item.id -FieldId $priorityFieldId -OptionId $priorityOptionId
        }

        $size = Select-FirstMatchingLabelValue -Labels $labelNames -Prefix "size:"
        if ($size) {
            $sizeOptionId = Get-FieldOptionId -ProjectNumber $ProjectNumber -FieldName "Size" -OptionName $size
            Set-ItemSingleSelect -ProjectId $ProjectId -ItemId $item.id -FieldId $sizeFieldId -OptionId $sizeOptionId
        }

        $domain = Select-FirstMatchingLabelValue -Labels $labelNames -Prefix "domain:"
        if ($domain) {
            $domainOptionId = Get-FieldOptionId -ProjectNumber $ProjectNumber -FieldName "Domain" -OptionName $domain
            Set-ItemSingleSelect -ProjectId $ProjectId -ItemId $item.id -FieldId $domainFieldId -OptionId $domainOptionId
        }

        if ($issue.milestone -and $issue.milestone.title) {
            Set-ItemText -ProjectId $ProjectId -ItemId $item.id -FieldId $targetMsFieldId -Text $issue.milestone.title
        }

        # Default risk/status baseline for new planning import.
        Set-ItemSingleSelect -ProjectId $ProjectId -ItemId $item.id -FieldId $riskFieldId -OptionId $riskLowId
        Set-ItemSingleSelect -ProjectId $ProjectId -ItemId $item.id -FieldId $statusFieldId -OptionId $statusBacklogId

        Write-Host "[synced]  project-item: #$($issue.number) $($issue.title)"
    }
}

Ensure-Gh

if ($RunBootstrap) {
    $bootstrapPath = Join-Path $PSScriptRoot "bootstrap-planning.ps1"
    if (Test-Path $bootstrapPath) {
        Write-Host "Running bootstrap: $bootstrapPath"
        & $bootstrapPath -Repo "$Owner/$Repo"
        if ($LASTEXITCODE -ne 0) {
            throw "bootstrap-planning.ps1 failed."
        }
    } else {
        Write-Warning "bootstrap-planning.ps1 not found at $bootstrapPath. Continuing without bootstrap."
    }
}

$project = Get-Project
$projectNumber = [int]$project.number

Write-Host "Using project: $($project.title) (#$projectNumber)"

# Required custom fields from docs/process/project-management/github-project-management.md
Ensure-SingleSelectField -ProjectNumber $projectNumber -Name "Priority" -Options @("P0","P1","P2","P3")
Ensure-SingleSelectField -ProjectNumber $projectNumber -Name "Size" -Options @("XS","S","M","L","XL")
Ensure-SingleSelectField -ProjectNumber $projectNumber -Name "Domain" -Options @("platform","crm","scheduling","booking","attendance","memberships","payments","notifications","gamification","shop","analytics","auth","ui","integrations")
Ensure-TextField -ProjectNumber $projectNumber -Name "Target Milestone"
Ensure-SingleSelectField -ProjectNumber $projectNumber -Name "Risk" -Options @("Low","Medium","High")

$existingUrls = Get-ExistingProjectItemUrls -ProjectNumber $projectNumber
Add-IssuesToProject -ProjectNumber $projectNumber -ExistingUrls $existingUrls

if ($SyncFieldValues) {
    Sync-RoadmapFieldValues -ProjectNumber $projectNumber -ProjectId $project.id
} else {
    Write-Host "[skipped] field value sync (use -SyncFieldValues to enable)"
}

Write-Host "Roadmap setup complete."
