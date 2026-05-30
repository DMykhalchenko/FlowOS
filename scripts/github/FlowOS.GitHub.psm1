Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Format-FlowOSSafeAuthOutput {
    [CmdletBinding()]
    param(
        [AllowNull()]
        [object]$Output
    )

    $text = if ($null -eq $Output) { "" } else { ($Output | Out-String) }
    if ([string]::IsNullOrWhiteSpace($text)) { return "" }

    # Redact common GitHub token formats if they appear in output.
    $text = [Regex]::Replace($text, "gh[pousr]_[A-Za-z0-9_]{20,}", "[REDACTED_TOKEN]")
    $text = [Regex]::Replace($text, "(?i)(authorization:\s*bearer\s+)[^\s]+", '$1[REDACTED_TOKEN]')
    return $text.Trim()
}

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

    # Token compatibility aliases:
    # - GH_TOKEN/GITHUB_TOKEN are used by gh CLI for non-interactive auth.
    # - GITHUB_PAT_TOKEN is kept for local .env naming convenience.
    if (-not $env:GH_TOKEN -and $env:GITHUB_PAT_TOKEN) {
        [Environment]::SetEnvironmentVariable("GH_TOKEN", $env:GITHUB_PAT_TOKEN, "Process")
    }
    if (-not $env:GITHUB_TOKEN -and $env:GITHUB_PAT_TOKEN) {
        [Environment]::SetEnvironmentVariable("GITHUB_TOKEN", $env:GITHUB_PAT_TOKEN, "Process")
    }
}

function Get-FlowOSGhAuthDiagnostics {
    [CmdletBinding()]
    param()

    $lines = New-Object System.Collections.Generic.List[string]
    $hasPat = -not [string]::IsNullOrWhiteSpace($env:GITHUB_PAT_TOKEN)
    $hasGhToken = -not [string]::IsNullOrWhiteSpace($env:GH_TOKEN)
    $hasGithubToken = -not [string]::IsNullOrWhiteSpace($env:GITHUB_TOKEN)
    $patLen = if ($hasPat) { $env:GITHUB_PAT_TOKEN.Length } else { 0 }
    $ghLen = if ($hasGhToken) { $env:GH_TOKEN.Length } else { 0 }
    $githubLen = if ($hasGithubToken) { $env:GITHUB_TOKEN.Length } else { 0 }

    $lines.Add("Auth env summary:")
    $lines.Add("- GITHUB_PAT_TOKEN present: $hasPat (len=$patLen)")
    $lines.Add("- GH_TOKEN present: $hasGhToken (len=$ghLen)")
    $lines.Add("- GITHUB_TOKEN present: $hasGithubToken (len=$githubLen)")
    $lines.Add("")
    $lines.Add("gh auth status:")
    $statusOutput = & gh auth status 2>&1
    $lines.Add((Format-FlowOSSafeAuthOutput -Output $statusOutput))
    $lines.Add("")
    $lines.Add("gh api rate_limit:")
    $rateOutput = & gh api rate_limit 2>&1
    $lines.Add((Format-FlowOSSafeAuthOutput -Output $rateOutput))

    return ($lines -join [Environment]::NewLine)
}

function Test-FlowOSGhAuth {
    [CmdletBinding()]
    param()

    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "GitHub CLI (gh) is not installed. Install gh and rerun."
    }

    Import-FlowOSEnv

    # If token-based auth is available from env, validate through API first.
    if ($env:GH_TOKEN -or $env:GITHUB_TOKEN) {
        $probe = & gh api rate_limit 2>&1
        if ($LASTEXITCODE -eq 0) {
            return
        }
    }

    $statusOutput = & gh auth status 2>&1
    if ($LASTEXITCODE -ne 0) {
        $text = if ($statusOutput) { (Format-FlowOSSafeAuthOutput -Output $statusOutput) } else { "Unknown auth error." }
        $diag = Get-FlowOSGhAuthDiagnostics
        throw "gh is not authenticated. Run: gh auth login`n$text`n`nDiagnostics:`n$diag"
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

function Test-FlowOSLiteralNewlineMarkers {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Text
    )

    # Detect escaped newline literals (\n) and standalone slash-n markers (/n).
    return ($Text -match '\\n|(^|\s)/n(\s|$)')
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
            $fieldValuesProp = $item.PSObject.Properties["fieldValues"]
            $fieldValues = @()
            if ($fieldValuesProp -and $null -ne $fieldValuesProp.Value) {
                $fieldValues = @($fieldValuesProp.Value)
            }
            foreach ($f in $fieldValues) {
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

function Get-FlowOSDeliveryDefaults {
    [CmdletBinding()]
    param()

    Import-FlowOSEnv
    return [pscustomobject]@{
        Quarter = if ($env:FLOWOS_DEFAULT_QUARTER) { $env:FLOWOS_DEFAULT_QUARTER } else { "2026-Q2" }
        MonthlyRefinement = if ($env:FLOWOS_DEFAULT_MONTHLY_REFINEMENT) { $env:FLOWOS_DEFAULT_MONTHLY_REFINEMENT } else { "2026-06" }
        IterationCurrent = if ($env:FLOWOS_DEFAULT_ITERATION_CURRENT) { $env:FLOWOS_DEFAULT_ITERATION_CURRENT } else { "M0 Quality Gates" }
        ReadinessNeedsRefinement = if ($env:FLOWOS_DEFAULT_READINESS_NEEDS_REFINEMENT) { $env:FLOWOS_DEFAULT_READINESS_NEEDS_REFINEMENT } else { "Needs Refinement" }
        ReadinessDesignNeeded = if ($env:FLOWOS_DEFAULT_READINESS_DESIGN_NEEDED) { $env:FLOWOS_DEFAULT_READINESS_DESIGN_NEEDED } else { "Design Needed" }
        ReadinessDesignReady = if ($env:FLOWOS_DEFAULT_READINESS_DESIGN_READY) { $env:FLOWOS_DEFAULT_READINESS_DESIGN_READY } else { "Design Ready" }
        ReadinessReady = if ($env:FLOWOS_DEFAULT_READINESS_READY) { $env:FLOWOS_DEFAULT_READINESS_READY } else { "Ready" }
        WorkTypeDesign = if ($env:FLOWOS_DEFAULT_WORK_TYPE_DESIGN) { $env:FLOWOS_DEFAULT_WORK_TYPE_DESIGN } else { "Design" }
        WorkTypeImplementation = if ($env:FLOWOS_DEFAULT_WORK_TYPE_IMPLEMENTATION) { $env:FLOWOS_DEFAULT_WORK_TYPE_IMPLEMENTATION } else { "Implementation" }
        WorkTypeProcess = if ($env:FLOWOS_DEFAULT_WORK_TYPE_PROCESS) { $env:FLOWOS_DEFAULT_WORK_TYPE_PROCESS } else { "Process/Automation" }
        Risk = if ($env:FLOWOS_DEFAULT_RISK) { $env:FLOWOS_DEFAULT_RISK } else { "Medium" }
    }
}

function Write-FlowOSPhaseManualSteps {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateSet("QuarterPlan", "MonthlyRefinement", "IterationPlanning", "Design", "Implementation", "PRReview", "Closeout")]
        [string]$Phase,
        [int]$Issue,
        [string]$Milestone,
        [string]$Iteration
    )

    $steps = New-Object System.Collections.Generic.List[string]
    switch ($Phase) {
        "QuarterPlan" {
            $steps.Add("Open GitHub Project Roadmap and verify milestone outcome rows for '$Milestone'.")
            $steps.Add("Verify each quarter outcome has at least one mapped Epic relation.")
        }
        "MonthlyRefinement" {
            $steps.Add("Review refined backlog and ensure each Feature/Task has canonical parent relation.")
            $steps.Add("Fill missing Trace IDs, milestone, owner role, and dependency links.")
        }
        "IterationPlanning" {
            $steps.Add("Assign Iteration '$Iteration' only to Ready implementation candidates.")
            $steps.Add("Set Status/Readiness/Priority/Size/Risk/Owner Role and verify dependencies.")
        }
        "Design" {
            $steps.Add("Confirm bounded context, workflow, aggregate, entities/value objects, events, commands/queries, typed errors, and tenant rules are documented.")
            $steps.Add("Do not start implementation before Design Ready or owner-approved waiver.")
        }
        "Implementation" {
            $steps.Add("Verify issue #$Issue is Ready/In Progress and linked to exact PR closing reference.")
            $steps.Add("Verify tests, traceability, and docs impact before merging.")
        }
        "PRReview" {
            $steps.Add("Confirm PR closes exact implementation issue and not parent epic unless epic is complete.")
            $steps.Add("Verify tenant/security/privacy impact and project health checks.")
        }
        "Closeout" {
            $steps.Add("Record done/carry-over/deferred decision for all unfinished iteration work.")
            $steps.Add("Update project health dashboard inputs for next refinement cycle.")
        }
    }
    return @($steps)
}

function Test-FlowOSDeliveryLifecycleReadiness {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateSet("QuarterPlan", "MonthlyRefinement", "IterationPlanning", "Design", "Implementation", "PRReview", "Closeout")]
        [string]$Phase,
        [psobject]$Issue,
        [string]$Milestone,
        [string]$Iteration,
        [switch]$Strict
    )

    $blockers = New-Object System.Collections.Generic.List[string]
    $warnings = New-Object System.Collections.Generic.List[string]
    $manual = New-Object System.Collections.Generic.List[string]
    $defaults = Get-FlowOSDeliveryDefaults

    if (($Phase -in @("Implementation", "PRReview", "Design")) -and -not $Issue) {
        $blockers.Add("Issue is required for phase $Phase.")
    }

    if (($Phase -in @("QuarterPlan", "MonthlyRefinement")) -and [string]::IsNullOrWhiteSpace($Milestone)) {
        $warnings.Add("Milestone not provided; using manual verification only.")
    }
    if ($Phase -eq "IterationPlanning" -and [string]::IsNullOrWhiteSpace($Iteration)) {
        $warnings.Add("Iteration not provided; expected iteration like '$($defaults.IterationCurrent)'.")
    }

    if ($Issue) {
        $base = Test-FlowOSIssueReadiness -Issue $Issue -Strict:$Strict
        foreach ($b in $base.Blockers) { $blockers.Add($b) }
        foreach ($w in $base.Warnings) { $warnings.Add($w) }
        foreach ($m in $base.ManualSteps) { $manual.Add($m) }
    } else {
        $warnings.Add("Issue-level checks skipped for phase-level report.")
    }

    if ($Phase -eq "Implementation" -and $Issue) {
        $body = if ($Issue.body) { $Issue.body } else { "" }
        if ($body -notmatch "(?im)Design Ready|Implementation readiness") {
            $warnings.Add("Issue body does not explicitly capture design/implementation readiness markers.")
        }
    }

    $issueNumber = $null
    if ($Issue) { $issueNumber = $Issue.number }
    foreach ($step in (Write-FlowOSPhaseManualSteps -Phase $Phase -Issue $issueNumber -Milestone $Milestone -Iteration $Iteration)) {
        $manual.Add($step)
    }

    $state = "PASS"
    if ($blockers.Count -gt 0) {
        $state = "BLOCKED"
    } elseif ($warnings.Count -gt 0 -or $manual.Count -gt 0) {
        $state = "WARN"
    }

    return [pscustomobject]@{
        State = $state
        Phase = $Phase
        Blockers = @($blockers | Select-Object -Unique)
        Warnings = @($warnings | Select-Object -Unique)
        ManualSteps = @($manual | Select-Object -Unique)
        RecommendedNextAction = if ($state -eq "BLOCKED") { "Resolve blockers before execution." } elseif ($state -eq "WARN") { "Complete manual verification steps and proceed deliberately." } else { "Proceed with current phase." }
    }
}

function New-FlowOSPlanningReport {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateSet("QuarterPlan", "MonthlyRefinement", "IterationPlanning", "Design", "Implementation", "PRReview", "Closeout")]
        [string]$Phase,
        [psobject]$Issue,
        [string]$Milestone,
        [string]$Iteration,
        [switch]$Strict
    )

    $result = Test-FlowOSDeliveryLifecycleReadiness -Phase $Phase -Issue $Issue -Milestone $Milestone -Iteration $Iteration -Strict:$Strict

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("# FlowOS Planning Report")
    $lines.Add("")
    $lines.Add("- Phase: $Phase")
    if ($Milestone) { $lines.Add("- Milestone: $Milestone") }
    if ($Iteration) { $lines.Add("- Iteration: $Iteration") }
    if ($Issue) { $lines.Add("- Issue: #$($Issue.number)") }
    $lines.Add("- State: $($result.State)")
    $lines.Add("")
    $lines.Add("## Blockers")
    if ($result.Blockers.Count -eq 0) { $lines.Add("- none") } else { foreach ($b in $result.Blockers) { $lines.Add("- $b") } }
    $lines.Add("")
    $lines.Add("## Warnings")
    if ($result.Warnings.Count -eq 0) { $lines.Add("- none") } else { foreach ($w in $result.Warnings) { $lines.Add("- $w") } }
    $lines.Add("")
    $lines.Add("## Manual Steps")
    if ($result.ManualSteps.Count -eq 0) { $lines.Add("- none") } else { foreach ($m in $result.ManualSteps) { $lines.Add("- $m") } }
    $lines.Add("")
    $lines.Add("## Candidate Actions")
    $lines.Add("- $($result.RecommendedNextAction)")
    $lines.Add("- If mutation tooling is unavailable, use repository scripts and follow manual verification checklist.")

    return ($lines -join [Environment]::NewLine)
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
    "Write-FlowOSManualStep",
    "Test-FlowOSLiteralNewlineMarkers",
    "Get-FlowOSDeliveryDefaults",
    "Test-FlowOSDeliveryLifecycleReadiness",
    "New-FlowOSPlanningReport",
    "Write-FlowOSPhaseManualSteps"
)
