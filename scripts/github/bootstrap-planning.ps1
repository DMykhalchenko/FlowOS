param(
    [Parameter(Mandatory = $true)]
    [string]$Repo,
    [switch]$CreateProject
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
        throw "GitHub CLI (gh) is not installed. Install gh and run again."
    }
    Invoke-Gh -Args @("auth","status") | Out-Null
}

function Ensure-Label {
    param(
        [string]$Name,
        [string]$Color,
        [string]$Description
    )

    $exists = Invoke-Gh -Args @("label","list","--repo",$Repo,"--limit","500","--search",$Name) | Select-String -SimpleMatch $Name
    if (-not $exists) {
        Invoke-Gh -Args @("label","create",$Name,"--repo",$Repo,"--color",$Color,"--description",$Description) | Out-Null
        Write-Host "[created] label: $Name"
    } else {
        Write-Host "[exists]  label: $Name"
    }
}

function Ensure-Milestone {
    param(
        [string]$Title,
        [string]$DueDate,
        [string]$Description
    )

    $existing = Invoke-Gh -Args @("api","repos/$Repo/milestones?state=all&per_page=100") | ConvertFrom-Json

    if ($existing -isnot [System.Array]) {
        $apiMessage = if ($existing.PSObject.Properties["message"]) { $existing.message } else { "Unexpected response type." }
        throw "Failed to read milestones for '$Repo'. GitHub API response: $apiMessage"
    }

    $match = $existing |
        Where-Object { $_.PSObject.Properties["title"] -and $_.title -eq $Title } |
        Select-Object -First 1
    if ($match) {
        Write-Host "[exists]  milestone: $Title"
        return $match.title
    }

    $created = Invoke-Gh -Args @(
        "api",
        "repos/$Repo/milestones",
        "--method","POST",
        "--field","title=$Title",
        "--field","due_on=$DueDate",
        "--field","description=$Description"
    ) | ConvertFrom-Json
    Write-Host "[created] milestone: $Title"
    return $created.title
}

function Get-IssueNumberByTitle {
    param([string]$Title)

    $json = Invoke-Gh -Args @("issue","list","--repo",$Repo,"--state","all","--limit","500","--json","number,title") | ConvertFrom-Json
    $match = $json |
        Where-Object { $_.PSObject.Properties["title"] -and $_.title -eq $Title } |
        Select-Object -First 1
    if ($match) { return [int]$match.number }
    return $null
}

function Ensure-Issue {
    param(
        [string]$Title,
        [string]$Body,
        [string[]]$Labels,
        [string]$MilestoneTitle
    )

    $existingNumber = Get-IssueNumberByTitle -Title $Title
    if ($existingNumber) {
        Invoke-Gh -Args @("issue","edit","$existingNumber","--repo",$Repo,"--body",$Body,"--add-label",($Labels -join ","),"--milestone",$MilestoneTitle) | Out-Null
        Write-Host "[updated] issue #${existingNumber}: $Title"
        return $existingNumber
    }

    $created = Invoke-Gh -Args @("issue","create","--repo",$Repo,"--title",$Title,"--body",$Body,"--label",($Labels -join ","),"--milestone",$MilestoneTitle)
    $createdNumber = [int](($created -split "/" | Select-Object -Last 1))
    Write-Host "[created] issue #${createdNumber}: $Title"
    return $createdNumber
}

function Ensure-ProjectV2 {
    param([string]$ProjectTitle)

    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { return }

    $owner = ($Repo -split "/")[0]
    $hasProjectCmd = ((& gh project --help 2>$null) -ne $null)
    if (-not $hasProjectCmd) {
        Write-Warning "gh project command is unavailable in this gh installation. Skipping Project v2 creation."
        return
    }

    try {
        $list = Invoke-Gh -Args @("project","list","--owner",$owner,"--format","json") | ConvertFrom-Json
    } catch {
        $msg = $_.Exception.Message
        if ($msg -match "missing required scopes \[read:project\]" -or $msg -match "missing required scopes \[project\]") {
            Write-Warning "Skipping project creation: GitHub token lacks project scopes. Run 'gh auth refresh -s read:project,project' and rerun with -CreateProject."
            return
        }
        throw
    }
    if (-not $list.PSObject.Properties["projects"]) {
        Write-Warning "Unexpected gh project list response. Skipping Project v2 creation."
        return
    }
    $exists = $list.projects |
        Where-Object { $_.PSObject.Properties["title"] -and $_.title -eq $ProjectTitle } |
        Select-Object -First 1
    if ($exists) {
        Write-Host "[exists]  project: $ProjectTitle"
        return
    }

    try {
        Invoke-Gh -Args @("project","create","--owner",$owner,"--title",$ProjectTitle) | Out-Null
        Write-Host "[created] project: $ProjectTitle"
    } catch {
        $msg = $_.Exception.Message
        if ($msg -match "missing required scopes \[project\]") {
            Write-Warning "Skipping project creation: token lacks 'project' scope. Run 'gh auth refresh -s read:project,project'."
            return
        }
        throw
    }
}

Ensure-Gh

# Milestones
$m0 = Ensure-Milestone -Title "M0 - Foundation & Pre-MVP Setup" -DueDate "2026-06-30T23:59:59Z" -Description "Foundation and pre-MVP setup."
$m1 = Ensure-Milestone -Title "M1 - Core Operations MVP" -DueDate "2026-08-31T23:59:59Z" -Description "Core operations MVP and first vertical slice."
$null = Ensure-Milestone -Title "M2 - Payments & Memberships" -DueDate "2026-10-31T23:59:59Z" -Description "Memberships and payments baseline."
$null = Ensure-Milestone -Title "M3 - Engagement, Shop, Analytics" -DueDate "2026-12-15T23:59:59Z" -Description "Engagement, mini shop, analytics."
$null = Ensure-Milestone -Title "M4 - SaaS Hardening" -DueDate "2027-02-28T23:59:59Z" -Description "SaaS hardening and operational readiness."

# Labels (docs/process/project-management/label-taxonomy.md)
$labels = @(
    @("type:epic","6f42c1","Cross-issue business objective."),
    @("type:feature","1d76db","Deliverable functional increment."),
    @("type:task","0e8a16","Implementation task."),
    @("type:bug","d73a4a","Defect issue."),
    @("type:chore","5319e7","Maintenance and housekeeping."),
    @("priority:P0","b60205","Highest priority."),
    @("priority:P1","d93f0b","High priority."),
    @("priority:P2","fbca04","Normal priority."),
    @("priority:P3","0e8a16","Lower priority."),
    @("severity:S1","b60205","Critical bug severity."),
    @("severity:S2","d93f0b","High bug severity."),
    @("severity:S3","fbca04","Medium bug severity."),
    @("severity:S4","0e8a16","Low bug severity."),
    @("domain:platform","0052cc","Platform domain."),
    @("domain:crm","0052cc","CRM domain."),
    @("domain:scheduling","0052cc","Scheduling domain."),
    @("domain:booking","0052cc","Booking domain."),
    @("domain:attendance","0052cc","Attendance domain."),
    @("domain:memberships","0052cc","Memberships domain."),
    @("domain:payments","0052cc","Payments domain."),
    @("domain:notifications","0052cc","Notifications domain."),
    @("domain:gamification","0052cc","Gamification domain."),
    @("domain:shop","0052cc","Shop domain."),
    @("domain:analytics","0052cc","Analytics domain."),
    @("domain:auth","0052cc","Auth domain."),
    @("domain:ui","0052cc","UI domain."),
    @("domain:integrations","0052cc","Integrations domain."),
    @("tenant","0366d6","Tenant isolation or tenant context impact."),
    @("security","b60205","Security-sensitive change."),
    @("gdpr","5319e7","Privacy/GDPR impact."),
    @("audit","0052cc","Audit trail/compliance impact."),
    @("tech-debt","c2e0c6","Technical debt."),
    @("good-first-issue","7057ff","Suitable for first contribution."),
    @("needs-decision","fef2c0","Requires explicit decision."),
    @("size:XS","bfd4f2","Very small effort."),
    @("size:S","bfd4f2","Small effort."),
    @("size:M","bfd4f2","Medium effort."),
    @("size:L","bfd4f2","Large effort."),
    @("size:XL","bfd4f2","Very large effort.")
)

foreach ($entry in $labels) {
    Ensure-Label -Name $entry[0] -Color $entry[1] -Description $entry[2]
}

# Epics (M0)
$epic1Body = @"
## Business outcome
Create tenant-aware platform foundation with enforceable module boundaries and baseline architecture constraints.

## Scope
In scope: solution skeleton, module boundaries, tenant context and query scoping.
Out of scope: business module implementation details.

## Epic acceptance criteria
- tenant-aware foundation with TenantId enforcement
- module boundaries align with docs/architecture/module-boundaries.md
- baseline tests cover tenant-scope safety

Trace Scope: TRC-001
Coverage Goal: tenant-safe base platform ready for module rollout.
"@
$epic1 = Ensure-Issue -Title "[Epic] Platform Foundation" -Body $epic1Body -Labels @("type:epic","domain:platform","priority:P0","tenant") -MilestoneTitle $m0

$epic2Body = @"
## Business outcome
Establish secure authentication and authorization baseline for tenant-scoped operations.

## Scope
In scope: local auth baseline, social auth placeholders, authorization baseline.
Out of scope: enterprise IAM extensions.

## Epic acceptance criteria
- auth/security baseline aligns with docs/architecture/security.md
- authorization model aligns with docs/architecture/authorization-model.md
- security/audit-sensitive paths documented

Trace Scope: TRC-001
Coverage Goal: secure onboarding and tenant-scoped authenticated access.
"@
$epic2 = Ensure-Issue -Title "[Epic] Auth and Security Baseline" -Body $epic2Body -Labels @("type:epic","domain:auth","priority:P0","security","audit") -MilestoneTitle $m0

$epic3Body = @"
## Business outcome
Set up repeatable delivery quality gates with tenant-sensitive testing and governance.

## Scope
In scope: CI baseline, testing conventions, process checks.
Out of scope: advanced performance benchmarking.

## Epic acceptance criteria
- CI baseline runs build/test
- tenant isolation checks included for critical flows
- process governance requirements enforced

Trace Scope: TRC-001
Coverage Goal: prevent foundational regressions in tenancy and architecture constraints.
"@
$epic3 = Ensure-Issue -Title "[Epic] Delivery and Quality Baseline" -Body $epic3Body -Labels @("type:epic","domain:platform","priority:P1") -MilestoneTitle $m0

# Epics (M1)
$epic4Body = @"
## Business outcome
Deliver end-to-end scheduling, booking, and attendance core flow for MVP.

## Scope
In scope: schedule/classes, booking lifecycle, attendance baseline.
Out of scope: deep memberships/payments integration.

## Epic acceptance criteria
- first vertical slice works end-to-end
- tenant isolation validated for read/write paths
- events and tests cover critical scenarios

Trace Scope: TRC-004, TRC-005, TRC-006
Coverage Goal: validate central operational flow before payments/memberships expansion.
"@
$epic4 = Ensure-Issue -Title "[Epic] Core Scheduling and Booking Slice" -Body $epic4Body -Labels @("type:epic","domain:scheduling","domain:booking","priority:P0","tenant") -MilestoneTitle $m1

$epic5Body = @"
## Business outcome
Provide event-driven notification/reminder baseline for core operations.

## Scope
In scope: request/sent/failure flow and retry safety baseline.
Out of scope: advanced campaign automation.

## Epic acceptance criteria
- notifications are triggered from core domain events
- retry/failure visibility baseline available
- payload conventions remain localization-ready

Trace Scope: TRC-009
Coverage Goal: reliable reminder and follow-up flow for M1.
"@
$epic5 = Ensure-Issue -Title "[Epic] Notifications and Reminders Baseline" -Body $epic5Body -Labels @("type:epic","domain:notifications","priority:P1","tenant") -MilestoneTitle $m1

# Seed feature/task issues
Ensure-Issue -Title "[Feature] Solution skeleton and module boundaries" -MilestoneTitle $m0 -Labels @("type:feature","domain:platform","priority:P0","size:M") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic1
Trace IDs: TRC-001
Invariants Covered: INV-TEN-001, INV-TEN-002, INV-X-001
Events Affected: TenantCreated
"@ | Out-Null

Ensure-Issue -Title "[Task] Implement tenant context abstraction and scoped query policy" -MilestoneTitle $m0 -Labels @("type:task","domain:platform","priority:P0","tenant","size:M") -Body @"
Parent issue link: https://github.com/$Repo/issues/$epic1
Trace IDs: TRC-001
Command/Query Scope: CreateTenant, GetTenantSettings
"@ | Out-Null

Ensure-Issue -Title "[Feature] OpenIddict baseline with local and social auth placeholders" -MilestoneTitle $m0 -Labels @("type:feature","domain:auth","priority:P0","security","size:M") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic2
Trace IDs: TRC-001
Invariants Covered: INV-TEN-003, INV-X-001
Events Affected: TenantActivated
"@ | Out-Null

Ensure-Issue -Title "[Feature] CI baseline with tenant isolation test gate" -MilestoneTitle $m0 -Labels @("type:feature","domain:platform","priority:P1","size:S") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic3
Trace IDs: TRC-001
Invariants Covered: INV-X-001
Events Affected: TenantCreated
"@ | Out-Null

Ensure-Issue -Title "[Feature] Scheduling aggregate and class availability flow" -MilestoneTitle $m1 -Labels @("type:feature","domain:scheduling","priority:P0","tenant","size:L") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic4
Trace IDs: TRC-004
Invariants Covered: INV-SCH-001, INV-SCH-002, INV-X-001
Events Affected: ScheduleCreated, BookingOpened
"@ | Out-Null

Ensure-Issue -Title "[Feature] Booking lifecycle with capacity and cancellation rules" -MilestoneTitle $m1 -Labels @("type:feature","domain:booking","priority:P0","tenant","size:L") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic4
Trace IDs: TRC-005
Invariants Covered: INV-BKG-001, INV-BKG-002, INV-BKG-003, INV-X-001
Events Affected: BookingCreated, BookingConfirmed, BookingCancelled
"@ | Out-Null

Ensure-Issue -Title "[Feature] Attendance marking with idempotency checks" -MilestoneTitle $m1 -Labels @("type:feature","domain:attendance","priority:P1","tenant","size:M") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic4
Trace IDs: TRC-006
Invariants Covered: INV-ATT-001, INV-ATT-002, INV-X-001
Events Affected: AttendanceMarked
"@ | Out-Null

Ensure-Issue -Title "[Feature] Notification request/sent/failure pipeline baseline" -MilestoneTitle $m1 -Labels @("type:feature","domain:notifications","priority:P1","tenant","size:M") -Body @"
Parent Epic link: https://github.com/$Repo/issues/$epic5
Trace IDs: TRC-009
Invariants Covered: INV-NTF-001, INV-NTF-002, INV-X-002
Events Affected: NotificationRequested, NotificationSent, NotificationFailed
"@ | Out-Null

if ($CreateProject) {
    Ensure-ProjectV2 -ProjectTitle "FlowOS Delivery"
} else {
    Write-Host "[skipped] project creation (use -CreateProject to enable)"
}

Write-Host "GitHub planning bootstrap completed for $Repo"
