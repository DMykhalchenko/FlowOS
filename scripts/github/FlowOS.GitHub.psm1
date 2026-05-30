Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Import-FlowOSEnv {
    [CmdletBinding()]
    param(
        [string]$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
    )

    $envFiles = @(
        (Join-Path $RepositoryRoot ".env.example"),
        (Join-Path $RepositoryRoot ".env")
    )

    foreach ($file in $envFiles) {
        if (-not (Test-Path $file)) { continue }
        foreach ($line in (Get-Content $file)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            if ($line.TrimStart().StartsWith("#")) { continue }
            if ($line -notmatch "^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$") { continue }
            $name = $Matches[1]
            $value = $Matches[2].Trim()
            [Environment]::SetEnvironmentVariable($name, $value, "Process")
        }
    }
}

function Test-FlowOSGhAuth {
    [CmdletBinding()]
    param()

    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "GitHub CLI (gh) is not installed. Install gh and rerun."
    }

    $statusOutput = & gh auth status 2>&1
    if ($LASTEXITCODE -ne 0) {
        $text = if ($statusOutput) { ($statusOutput | Out-String).Trim() } else { "Unknown auth error." }
        throw "gh is not authenticated. Run: gh auth login`n$text"
    }

    $statusText = $statusOutput | Out-String
    $missingScopes = @()
    foreach ($scope in @("repo","read:org","project","read:project")) {
        if ($statusText -notmatch [Regex]::Escape($scope)) {
            $missingScopes += $scope
        }
    }
    if ($missingScopes.Count -gt 0) {
        Write-Warning "Potential missing scopes: $($missingScopes -join ', '). If a command fails, run: gh auth refresh -h github.com -s repo,read:org,project,read:project"
    }
}

function Invoke-FlowOSGhJson {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Args
    )

    $output = & gh @Args 2>&1
    if ($LASTEXITCODE -ne 0) {
        $text = if ($output) { ($output | Out-String).Trim() } else { "Unknown gh error." }
        return [pscustomobject]@{
            Success = $false
            Error = "gh command failed: gh $($Args -join ' ')"
            Raw = $text
            Data = $null
        }
    }

    try {
        $json = $output | ConvertFrom-Json -Depth 20
        return [pscustomobject]@{
            Success = $true
            Error = $null
            Raw = ($output | Out-String)
            Data = $json
        }
    } catch {
        return [pscustomobject]@{
            Success = $false
            Error = "Failed to parse JSON response."
            Raw = ($output | Out-String)
            Data = $null
        }
    }
}

function Invoke-FlowOSGhGraphQL {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Query,
        [hashtable]$Variables = @{},
        [string]$SuccessPath
    )

    $args = @("api", "graphql", "-f", "query=$Query")
    foreach ($key in $Variables.Keys) {
        $args += @("-F", "$key=$($Variables[$key])")
    }

    $result = Invoke-FlowOSGhJson -Args $args
    if (-not $result.Success) { return $result }

    $data = $result.Data
    if ($data.errors) {
        return [pscustomobject]@{
            Success = $false
            Error = "GraphQL returned errors."
            Raw = $result.Raw
            Data = $data
        }
    }

    if ($SuccessPath) {
        $cursor = $data
        foreach ($segment in ($SuccessPath -split "\.")) {
            if (-not $cursor -or -not ($cursor.PSObject.Properties.Name -contains $segment)) {
                return [pscustomobject]@{
                    Success = $false
                    Error = "GraphQL response missing expected path '$SuccessPath'."
                    Raw = $result.Raw
                    Data = $data
                }
            }
            $cursor = $cursor.$segment
        }
        if ($null -eq $cursor) {
            return [pscustomobject]@{
                Success = $false
                Error = "GraphQL expected path '$SuccessPath' is null."
                Raw = $result.Raw
                Data = $data
            }
        }
    }

    return [pscustomobject]@{
        Success = $true
        Error = $null
        Raw = $result.Raw
        Data = $data
    }
}

function Get-FlowOSRepository {
    [CmdletBinding()]
    param()

    Import-FlowOSEnv
    $repository = $env:FLOWOS_GITHUB_REPOSITORY
    if (-not $repository) {
        $owner = $env:FLOWOS_GITHUB_OWNER
        $repo = $env:FLOWOS_GITHUB_REPO
        if ($owner -and $repo) {
            $repository = "$owner/$repo"
        }
    }
    if (-not $repository -or $repository -notmatch "^[^/]+/[^/]+$") {
        throw "Repository is not configured. Set FLOWOS_GITHUB_REPOSITORY (or OWNER/REPO) in .env/.env.example."
    }

    $parts = $repository.Split("/")
    return [pscustomobject]@{
        Owner = $parts[0]
        Repo = $parts[1]
        Repository = $repository
    }
}

function Get-FlowOSIssue {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [int]$Issue
    )

    $repo = Get-FlowOSRepository
    $result = Invoke-FlowOSGhJson -Args @(
        "issue", "view", "$Issue",
        "--repo", $repo.Repository,
        "--json", "number,title,body,state,url,labels,milestone,projectItems"
    )
    if (-not $result.Success) {
        throw "Failed to read issue #$Issue. $($result.Error)`n$($result.Raw)"
    }
    return $result.Data
}

function Write-FlowOSManualStep {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Message
    )

    Write-Host "[MANUAL] $Message" -ForegroundColor Yellow
}

function New-FlowOSEpicIssueBody {
    [CmdletBinding()]
    param(
        [string]$TraceScope = "TRC-TBD-PROCESS-GOVERNANCE",
        [string]$CoverageGoal = "Define required business-chain coverage for this epic.",
        [string]$BusinessOutcome = "Describe the business outcome.",
        [string]$Scope = "In scope / out of scope.",
        [string]$AcceptanceCriteria = "- [ ] Define epic acceptance criteria."
    )

    return @"
## Business outcome
$BusinessOutcome

## Scope
$Scope

## Epic acceptance criteria
$AcceptanceCriteria

Trace Scope: $TraceScope
Coverage Goal: $CoverageGoal
"@
}

function New-FlowOSFeatureIssueBody {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$ParentLink,
        [string]$TraceIds = "TRC-TBD-PROCESS-GOVERNANCE",
        [string]$InvariantsCovered = "INV-X-001",
        [string]$EventsAffected = "None",
        [string]$FeatureSummary = "Describe the feature scope.",
        [string]$AcceptanceCriteria = "- [ ] Add acceptance criteria.",
        [string]$TenantRoleImpact = "Describe tenant/role impact.",
        [string]$TestPlan = "- [ ] Unit/integration/manual checks."
    )

    return @"
Parent relation: $ParentLink

## Feature summary
$FeatureSummary

## Acceptance criteria
$AcceptanceCriteria

## Tenant and role impact
$TenantRoleImpact

## Test plan
$TestPlan

Trace IDs: $TraceIds
Invariants Covered: $InvariantsCovered
Events Affected: $EventsAffected
"@
}

function New-FlowOSTaskIssueBody {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$ParentLink,
        [string]$TraceIds = "TRC-TBD-PROCESS-GOVERNANCE",
        [string]$CommandQueryScope = "N/A (process automation)",
        [string]$TaskObjective = "Describe the task objective.",
        [string]$DefinitionOfDone = "- [ ] Define concrete done criteria."
    )

    return @"
Parent issue link: $ParentLink

## Task objective
$TaskObjective

## Definition of done for this task
$DefinitionOfDone

Trace IDs: $TraceIds
Command/Query Scope: $CommandQueryScope
"@
}

function New-FlowOSBugIssueBody {
    [CmdletBinding()]
    param(
        [ValidateSet("S1","S2","S3","S4")]
        [string]$Severity = "S3",
        [ValidateSet("yes","no")]
        [string]$RegressionTestNeeded = "yes",
        [string]$Environment = "dev",
        [string]$Module = "platform",
        [string]$StepsToReproduce = "1. ...`n2. ...",
        [string]$ExpectedBehavior = "Describe expected behavior.",
        [string]$ActualBehavior = "Describe actual behavior.",
        [string]$TraceIds = "TRC-TBD-PROCESS-GOVERNANCE"
    )

    return @"
Severity: $Severity
Environment: $Environment
Module/feature: $Module

## Steps to reproduce
$StepsToReproduce

## Expected behavior
$ExpectedBehavior

## Actual behavior
$ActualBehavior

Regression Test Needed: $RegressionTestNeeded
Trace IDs: $TraceIds
"@
}

function Test-FlowOSIssueReadiness {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Issue,
        [switch]$Strict
    )

    $blockers = New-Object System.Collections.Generic.List[string]
    $warnings = New-Object System.Collections.Generic.List[string]
    $manual = New-Object System.Collections.Generic.List[string]

    if (-not $Issue -or -not $Issue.number) {
        $blockers.Add("Issue not found.")
    }

    $labels = @()
    if ($Issue.labels) { $labels = @($Issue.labels | ForEach-Object { $_.name }) }
    $body = if ($Issue.body) { $Issue.body } else { "" }

    if (-not $Issue.milestone) {
        if ($body -notmatch "(?im)\bno-milestone\b") {
            $blockers.Add("Missing milestone and no explicit no-milestone justification.")
        }
    }

    if (-not ($labels | Where-Object { $_ -like "type:*" } | Select-Object -First 1)) {
        $blockers.Add("Missing type:* label.")
    }
    if (-not ($labels | Where-Object { $_ -like "priority:*" } | Select-Object -First 1)) {
        $blockers.Add("Missing priority:* label.")
    }
    if (-not ($labels | Where-Object { $_ -like "domain:*" } | Select-Object -First 1)) {
        $blockers.Add("Missing domain:* label.")
    }

    if ($body -notmatch "(?im)^Trace IDs:\s*(.+)$") {
        $blockers.Add("Missing Trace IDs: (or explicit N/A).")
    } elseif ($Matches[1].Trim() -eq "") {
        $blockers.Add("Trace IDs: is empty.")
    }

    if ($body -notmatch "(?im)(Acceptance Criteria|Definition of Done|DoD)") {
        $blockers.Add("Missing acceptance criteria or DoD section.")
    }

    if ($body -match "(?im)(Test Expectations|Testing|Tests added/updated):\s*$") {
        $warnings.Add("Test expectations heading appears empty.")
    } elseif ($body -notmatch "(?im)(Test Expectations|Testing|Tests added/updated|Regression Test Needed|Commands run)") {
        if ($Strict) {
            $blockers.Add("Missing test expectations evidence in issue body.")
        } else {
            $warnings.Add("No explicit test expectations found.")
        }
    }

    if (-not $Issue.projectItems -or @($Issue.projectItems).Count -eq 0) {
        $warnings.Add("Project metadata unavailable or no project item attached.")
        $manual.Add("Verify Project assignment and fields manually: Project, Status, Readiness, Iteration.")
    } else {
        $hasStatus = $false
        $hasReadiness = $false
        $hasIteration = $false
        foreach ($item in @($Issue.projectItems)) {
            foreach ($field in @($item.status, $item.PSObject.Properties["status"])) {
                if ($field) { $hasStatus = $true; break }
            }
            foreach ($f in @($item.fieldValues)) {
                if ($f.name -eq "Readiness") { $hasReadiness = $true }
                if ($f.name -eq "Iteration") { $hasIteration = $true }
            }
        }
        if (-not $hasStatus) { $warnings.Add("Status field not verifiable from current issue payload.") }
        if (-not $hasReadiness) { $warnings.Add("Readiness field not verifiable from current issue payload.") }
        if (-not $hasIteration) { $warnings.Add("Iteration field not verifiable from current issue payload.") }
        if ((-not $hasStatus) -or (-not $hasReadiness) -or (-not $hasIteration)) {
            $manual.Add("Open issue in GitHub Project and verify Status/Readiness/Iteration.")
        }
    }

    $state = "PASS"
    if ($blockers.Count -gt 0) {
        $state = "BLOCKED"
    } elseif ($warnings.Count -gt 0 -or $manual.Count -gt 0) {
        $state = "WARN"
    }

    return [pscustomobject]@{
        State = $state
        Blockers = @($blockers)
        Warnings = @($warnings)
        ManualSteps = @($manual)
    }
}

function Test-FlowOSIssueProcessGuardParity {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Issue
    )

    $missing = New-Object System.Collections.Generic.List[string]
    $warnings = New-Object System.Collections.Generic.List[string]

    if (-not $Issue -or -not $Issue.number) {
        $missing.Add("Issue not found.")
    }

    $title = if ($Issue.title) { $Issue.title } else { "" }
    $body = if ($Issue.body) { $Issue.body } else { "" }
    $labels = @()
    if ($Issue.labels) { $labels = @($Issue.labels | ForEach-Object { $_.name }) }

    $hasTypeLabel = $labels | Where-Object { $_ -like "type:*" } | Select-Object -First 1
    $hasPriorityLabel = $labels | Where-Object { $_ -like "priority:*" } | Select-Object -First 1
    if (-not $hasTypeLabel) { $missing.Add("type:* label") }
    if (-not $hasPriorityLabel) { $missing.Add("priority:* label") }

    if (-not $Issue.milestone -and $body -notmatch "(?i)no-milestone") {
        $missing.Add("Milestone (or explicit no-milestone justification)")
    }

    $isEpic = $title.StartsWith("[Epic]")
    $isFeature = $title.StartsWith("[Feature]")
    $isTask = $title.StartsWith("[Task]")
    $isBug = $title.StartsWith("[Bug]")

    if ($isEpic) {
        if ($body -notmatch "(?i)Trace Scope:") { $missing.Add("Epic Trace Scope") }
        if ($body -notmatch "(?i)Coverage Goal:") { $missing.Add("Epic Coverage Goal") }
    }

    if ($isFeature) {
        if ($body -notmatch "(?i)(Parent relation|Parent Epic link)") { $missing.Add("Feature Parent relation") }
        if ($body -notmatch "(?i)Trace IDs:") { $missing.Add("Feature Trace IDs") }
        if ($body -notmatch "(?i)Invariants Covered:") { $missing.Add("Feature Invariants Covered") }
        if ($body -notmatch "(?i)Events Affected:") { $missing.Add("Feature Events Affected") }
    }

    if ($isTask) {
        if ($body -notmatch "(?i)(Parent relation|Parent issue link)") { $missing.Add("Task Parent relation") }
        if ($body -notmatch "(?i)Trace IDs:") { $missing.Add("Task Trace IDs") }
        if ($body -notmatch "(?i)Command/Query Scope:") { $missing.Add("Task Command/Query Scope") }
    }

    if ($isBug) {
        $severityLabel = $labels | Where-Object { $_ -match "(?i)^severity:S[1-4]$" } | Select-Object -First 1
        $severityBody = $body -match "(?is)Severity[\s\S]*S[1-4]"
        if (-not $severityLabel -and -not $severityBody) { $missing.Add("Bug severity (label or form field S1-S4)") }
        if ($body -notmatch "(?i)Regression Test Needed") { $missing.Add("Bug Regression Test Needed") }
    }

    if (-not $isEpic -and -not $isFeature -and -not $isTask -and -not $isBug) {
        $warnings.Add("Issue title prefix is not one of [Epic]/[Feature]/[Task]/[Bug]; type-specific guard checks were not applied.")
    }

    $state = "PASS"
    if ($missing.Count -gt 0) {
        $state = "BLOCKED"
    } elseif ($warnings.Count -gt 0) {
        $state = "WARN"
    }

    return [pscustomobject]@{
        State = $state
        Missing = @($missing)
        Warnings = @($warnings)
    }
}

Export-ModuleMember -Function @(
    "Import-FlowOSEnv",
    "Test-FlowOSGhAuth",
    "Invoke-FlowOSGhJson",
    "Invoke-FlowOSGhGraphQL",
    "Get-FlowOSRepository",
    "Get-FlowOSIssue",
    "New-FlowOSEpicIssueBody",
    "New-FlowOSFeatureIssueBody",
    "New-FlowOSTaskIssueBody",
    "New-FlowOSBugIssueBody",
    "Test-FlowOSIssueProcessGuardParity",
    "Test-FlowOSIssueReadiness",
    "Write-FlowOSManualStep"
)
