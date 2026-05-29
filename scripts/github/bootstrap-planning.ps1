param(
    [Parameter(Mandatory = $true)]
    [string]$Repo
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Ensure-Gh {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "GitHub CLI (gh) is not installed. Install gh and run again."
    }
}

function Ensure-Label {
    param(
        [string]$Name,
        [string]$Color,
        [string]$Description
    )

    $exists = gh label list --repo $Repo --limit 200 --search $Name | Select-String -SimpleMatch $Name
    if ($exists) {
        return
    }

    gh label create $Name --repo $Repo --color $Color --description $Description | Out-Null
}

function Ensure-Milestone {
    param(
        [string]$Title,
        [string]$DueDate,
        [string]$Description
    )

    $existing = gh api "repos/$Repo/milestones?state=all&per_page=100" | ConvertFrom-Json
    if ($existing.title -contains $Title) {
        return
    }

    gh api "repos/$Repo/milestones" `
        --method POST `
        --field title="$Title" `
        --field due_on="$DueDate" `
        --field description="$Description" | Out-Null
}

Ensure-Gh

# Milestones from docs/process/project-management/milestones-roadmap.md
Ensure-Milestone -Title "M0 - Foundation & Pre-MVP Setup" -DueDate "2026-06-30T23:59:59Z" -Description "Foundation and pre-MVP setup."
Ensure-Milestone -Title "M1 - Core Operations MVP" -DueDate "2026-08-31T23:59:59Z" -Description "Core operations MVP and first vertical slice."
Ensure-Milestone -Title "M2 - Payments & Memberships" -DueDate "2026-10-31T23:59:59Z" -Description "Memberships and payments baseline."
Ensure-Milestone -Title "M3 - Engagement, Shop, Analytics" -DueDate "2026-12-15T23:59:59Z" -Description "Engagement, mini shop, analytics."
Ensure-Milestone -Title "M4 - SaaS Hardening" -DueDate "2027-02-28T23:59:59Z" -Description "SaaS hardening and operational readiness."

# Core labels from docs/process/project-management/label-taxonomy.md
Ensure-Label -Name "type:epic" -Color "6f42c1" -Description "Cross-issue business objective."
Ensure-Label -Name "type:feature" -Color "1d76db" -Description "Deliverable functional increment."
Ensure-Label -Name "type:task" -Color "0e8a16" -Description "Implementation task."
Ensure-Label -Name "type:bug" -Color "d73a4a" -Description "Defect issue."
Ensure-Label -Name "type:chore" -Color "5319e7" -Description "Maintenance and housekeeping."
Ensure-Label -Name "priority:P0" -Color "b60205" -Description "Highest priority."
Ensure-Label -Name "priority:P1" -Color "d93f0b" -Description "High priority."
Ensure-Label -Name "priority:P2" -Color "fbca04" -Description "Normal priority."
Ensure-Label -Name "priority:P3" -Color "0e8a16" -Description "Lower priority."
Ensure-Label -Name "tenant" -Color "0366d6" -Description "Tenant isolation or tenant context impact."
Ensure-Label -Name "security" -Color "b60205" -Description "Security-sensitive change."
Ensure-Label -Name "gdpr" -Color "5319e7" -Description "Privacy/GDPR impact."
Ensure-Label -Name "audit" -Color "0052cc" -Description "Audit trail/compliance impact."

Write-Host "Bootstrap complete for repo $Repo"
