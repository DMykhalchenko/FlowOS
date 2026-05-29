param(
    [Parameter(Mandatory = $true)]
    [string]$Owner,

    [Parameter(Mandatory = $true)]
    [string]$Repo,

    [Parameter(Mandatory = $false)]
    [string]$ProjectTitle = "FlowOS Roadmap",

    [Parameter(Mandatory = $false)]
    [switch]$RunBootstrap
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Invoke-Gh {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Args
    )

    $output = & gh @Args 2>&1
    if ($LASTEXITCODE -ne 0) {
        $text = if ($output) { ($output | Out-String).Trim() } else { "Unknown gh error." }
        throw "gh command failed: gh $($Args -join ' ')`n$text"
    }
    return $output
}

function Ensure-Gh {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "GitHub CLI (gh) is not installed."
    }
    Invoke-Gh -Args @("auth","status") | Out-Null
}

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

Write-Host "Roadmap setup complete."
