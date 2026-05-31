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

function Write-FlowOSGraphQLDebug {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,

        [AllowNull()]
        [object]$Value
    )

    if ($env:FLOWOS_GITHUB_DEBUG_GRAPHQL -ne '1') {
        return
    }

    $debugDir = $env:FLOWOS_GITHUB_DEBUG_DIR
    if ([string]::IsNullOrWhiteSpace($debugDir)) {
        $debugDir = '.tmp/flowos-backlog-audit/debug'
    }

    New-Item -ItemType Directory -Path $debugDir -Force | Out-Null

    $safeName = ($Name -replace '[^a-zA-Z0-9_.-]+', '-').Trim('-')
    $path = Join-Path $debugDir $safeName

    if ($null -eq $Value) {
        Set-Content -LiteralPath $path -Value '' -Encoding utf8
        return
    }

    if ($Value -is [string]) {
        Set-Content -LiteralPath $path -Value $Value -Encoding utf8
        return
    }

    try {
        $Value | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $path -Encoding utf8
    }
    catch {
        Set-Content -LiteralPath $path -Value ([string]$Value) -Encoding utf8
    }
}

function Invoke-FlowOSGraphQL {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Query,

        [hashtable]$Variables = @{},

        [string]$SuccessPath
    )

    $debugId = [Guid]::NewGuid().ToString('N')

    $payload = @{
        query = $Query
    }

    if ($Variables -and $Variables.Count -gt 0) {
        $payload.variables = $Variables
    }

    $payloadJson = $payload | ConvertTo-Json -Depth 30 -Compress
    $tmp = New-TemporaryFile

    Write-FlowOSGraphQLDebug -Name "$debugId.query.graphql" -Value $Query
    Write-FlowOSGraphQLDebug -Name "$debugId.variables.json" -Value $Variables
    Write-FlowOSGraphQLDebug -Name "$debugId.payload.json" -Value $payload
    Write-FlowOSGraphQLDebug -Name "$debugId.payload.raw.json" -Value $payloadJson

    try {
        Set-Content -LiteralPath $tmp.FullName -Value $payloadJson -NoNewline -Encoding utf8

        $stdoutPath = [IO.Path]::GetTempFileName()
        $stderrPath = [IO.Path]::GetTempFileName()
        $stdoutText = ''
        $stderrText = ''
        $exitCode = 1

        try {
            $ghExe = (Get-Command gh -ErrorAction Stop).Source
            $commandText = "gh api graphql --input $($tmp.FullName)"
            Write-FlowOSGraphQLDebug -Name "$debugId.command.txt" -Value $commandText

            $process = Start-Process `
                -FilePath $ghExe `
                -ArgumentList @('api', 'graphql', '--input', $tmp.FullName) `
                -RedirectStandardOutput $stdoutPath `
                -RedirectStandardError $stderrPath `
                -NoNewWindow `
                -Wait `
                -PassThru

            $stdoutText = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
            $stderrText = if (Test-Path -LiteralPath $stderrPath) { Get-Content -LiteralPath $stderrPath -Raw } else { '' }
            $exitCode = $process.ExitCode
        }
        catch {
            $stderrText = $_.Exception.Message
            $exitCode = 1
        }
        finally {
            Remove-Item -LiteralPath $stdoutPath -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $stderrPath -Force -ErrorAction SilentlyContinue
        }

        Write-FlowOSGraphQLDebug -Name "$debugId.exitcode.txt" -Value ([string]$exitCode)
        Write-FlowOSGraphQLDebug -Name "$debugId.stdout.json" -Value $stdoutText
        Write-FlowOSGraphQLDebug -Name "$debugId.stderr.txt" -Value $stderrText

        $data = $null

        if (-not [string]::IsNullOrWhiteSpace($stdoutText)) {
            try {
                $data = $stdoutText | ConvertFrom-Json
                Write-FlowOSGraphQLDebug -Name "$debugId.parsed.json" -Value $data
            }
            catch {
                $errorMessage = "GraphQL response was not valid JSON: $($_.Exception.Message)"
                Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{
                    Success = $false
                    ExitCode = $exitCode
                    Error = $errorMessage
                })

                return [pscustomobject]@{
                    Success = $false
                    ExitCode = $exitCode
                    StdOut = $stdoutText
                    StdErr = $stderrText
                    Data = $null
                    Error = $errorMessage
                    Command = "gh api graphql --input <payload-file>"
                    DebugId = $debugId
                }
            }
        }

        $errors = @()
        if ($data -and ($data.PSObject.Properties.Name -contains 'errors') -and $data.errors) {
            $errors = @($data.errors)
        }

        if ($exitCode -ne 0 -or $errors.Count -gt 0) {
            $errorMessages = @(
                $errors | ForEach-Object {
                    if ($_.message) { [string]$_.message }
                }
            ) | Where-Object { $_ }

            if (-not $errorMessages -or $errorMessages.Count -eq 0) {
                if (-not [string]::IsNullOrWhiteSpace($stderrText)) {
                    $errorMessages = @($stderrText.Trim())
                }
                elseif (-not [string]::IsNullOrWhiteSpace($stdoutText)) {
                    $errorMessages = @($stdoutText.Trim())
                }
                else {
                    $errorMessages = @("GraphQL command failed with exit code $exitCode.")
                }
            }

            $errorText = ($errorMessages -join '; ')
            Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{
                Success = $false
                ExitCode = $exitCode
                Error = $errorText
                Errors = $errors
            })

            return [pscustomobject]@{
                Success = $false
                ExitCode = $exitCode
                StdOut = $stdoutText
                StdErr = $stderrText
                Data = $data
                Error = $errorText
                Errors = $errors
                Command = "gh api graphql --input <payload-file>"
                DebugId = $debugId
            }
        }

        if ($SuccessPath) {
            $cursor = $data

            foreach ($segment in ($SuccessPath -split '\.')) {
                if ($null -eq $cursor) {
                    $errorText = "GraphQL response missing expected path '$SuccessPath'."
                    Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{ Success = $false; ExitCode = $exitCode; Error = $errorText })
                    return [pscustomobject]@{
                        Success = $false
                        ExitCode = $exitCode
                        StdOut = $stdoutText
                        StdErr = $stderrText
                        Data = $data
                        Error = $errorText
                        Command = "gh api graphql --input <payload-file>"
                        DebugId = $debugId
                    }
                }

                if ($cursor.PSObject.Properties.Name -contains $segment) {
                    $cursor = $cursor.$segment
                }
                else {
                    $errorText = "GraphQL response missing expected path '$SuccessPath' at '$segment'."
                    Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{ Success = $false; ExitCode = $exitCode; Error = $errorText })
                    return [pscustomobject]@{
                        Success = $false
                        ExitCode = $exitCode
                        StdOut = $stdoutText
                        StdErr = $stderrText
                        Data = $data
                        Error = $errorText
                        Command = "gh api graphql --input <payload-file>"
                        DebugId = $debugId
                    }
                }
            }

            if ($null -eq $cursor) {
                $errorText = "GraphQL expected path '$SuccessPath' is null."
                Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{ Success = $false; ExitCode = $exitCode; Error = $errorText })
                return [pscustomobject]@{
                    Success = $false
                    ExitCode = $exitCode
                    StdOut = $stdoutText
                    StdErr = $stderrText
                    Data = $data
                    Error = $errorText
                    Command = "gh api graphql --input <payload-file>"
                    DebugId = $debugId
                }
            }
        }

        Write-FlowOSGraphQLDebug -Name "$debugId.result.json" -Value ([pscustomobject]@{
            Success = $true
            ExitCode = $exitCode
            Error = $null
        })

        return [pscustomobject]@{
            Success = $true
            ExitCode = $exitCode
            StdOut = $stdoutText
            StdErr = $stderrText
            Data = $data
            Error = $null
            Errors = @()
            Command = "gh api graphql --input <payload-file>"
            DebugId = $debugId
        }
    }
    finally {
        Remove-Item -LiteralPath $tmp.FullName -Force -ErrorAction SilentlyContinue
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

function Invoke-FlowOSGh {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Args,
        [switch]$ParseJson
    )

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = "gh"
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true

    foreach ($arg in $Args) {
        $psi.ArgumentList.Add($arg)
    }

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $psi
    $process.Start() | Out-Null
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $exitCode = $process.ExitCode

    $data = $null
    $errorMessage = $null
    if ($ParseJson -and -not [string]::IsNullOrWhiteSpace($stdout)) {
        try {
            $data = $stdout | ConvertFrom-Json -Depth 20
        } catch {
            $errorMessage = "Failed to parse JSON response: $($_.Exception.Message)"
        }
    }

    return [pscustomobject]@{
        Success = ($exitCode -eq 0 -and -not $errorMessage)
        ExitCode = $exitCode
        StdOut = $stdout.TrimEnd()
        StdErr = $stderr.TrimEnd()
        Data = $data
        Error = $errorMessage
        Command = "gh $($Args -join ' ')"
    }
}

function Invoke-FlowOSGraphQL {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Query,
        [hashtable]$Variables = @{},
        [string]$SuccessPath
    )

    $args = @("api", "graphql", "-f", "query=$Query")
    foreach ($key in $Variables.Keys) {
        $value = $Variables[$key]
        if ($value -is [string]) {
            $args += @("-f", "$key=$value")
        } else {
            $json = $value | ConvertTo-Json -Depth 20 -Compress
            $args += @("-f", "$key=$json")
        }
    }

    $result = Invoke-FlowOSGh -Args $args -ParseJson
    if (-not $result.Success) {
        return $result
    }

    $data = $result.Data
    if ($null -ne $data.errors) {
        return [pscustomobject]@{
            Success = $false
            ExitCode = $result.ExitCode
            StdOut = $result.StdOut
            StdErr = $result.StdErr
            Data = $data
            Error = "GraphQL returned errors: $((($data.errors | ConvertTo-Json -Compress)))"
            Command = $result.Command
        }
    }

    if ($SuccessPath) {
        $cursor = $data
        foreach ($segment in ($SuccessPath -split '\.')) {
            if (-not $cursor -or -not ($cursor.PSObject.Properties.Name -contains $segment)) {
                return [pscustomobject]@{
                    Success = $false
                    ExitCode = $result.ExitCode
                    StdOut = $result.StdOut
                    StdErr = $result.StdErr
                    Data = $data
                    Error = "GraphQL response missing expected path '$SuccessPath'."
                    Command = $result.Command
                }
            }
            $cursor = $cursor.$segment
        }
        if ($null -eq $cursor) {
            return [pscustomobject]@{
                Success = $false
                ExitCode = $result.ExitCode
                StdOut = $result.StdOut
                StdErr = $result.StdErr
                Data = $data
                Error = "GraphQL expected path '$SuccessPath' is null."
                Command = $result.Command
            }
        }
    }

    return [pscustomobject]@{
        Success = $true
        ExitCode = $result.ExitCode
        StdOut = $result.StdOut
        StdErr = $result.StdErr
        Data = $data
        Error = $null
        Command = $result.Command
    }
}

function Get-FlowOSRepositoryDefaults {
    [CmdletBinding()]
    param()

    Import-FlowOSEnv
    $repo = Get-FlowOSRepository
    return [pscustomobject]@{
        Owner = $repo.Owner
        Repo = $repo.Repo
        Repository = $repo.Repository
        ProjectOwnerType = if ($env:FLOWOS_PROJECT_OWNER_TYPE) { $env:FLOWOS_PROJECT_OWNER_TYPE } else { "user" }
        ProjectOwner = if ($env:FLOWOS_PROJECT_OWNER) { $env:FLOWOS_PROJECT_OWNER } else { $repo.Owner }
        BacklogMapFile = if ($env:FLOWOS_BACKLOG_MAP) { $env:FLOWOS_BACKLOG_MAP } else { "scripts/github/backlog-map.flowos.json" }
        RoadmapNormalizationReport = if ($env:FLOWOS_REPORT_ROADMAP_NORMALIZATION) { $env:FLOWOS_REPORT_ROADMAP_NORMALIZATION } else { "docs/process/project-management/reports/latest/roadmap-normalization.md" }
    }
}

function Get-FlowOSBacklogDefaults {
    [CmdletBinding()]
    param()

    Import-FlowOSEnv
    return [pscustomobject]@{
        DefaultMilestoneM0 = if ($env:FLOWOS_DEFAULT_MILESTONE) { $env:FLOWOS_DEFAULT_MILESTONE } else { "M0 - Foundation & Pre-MVP Setup" }
        DefaultProjectRoadmap = if ($env:FLOWOS_DEFAULT_PROJECT_ROADMAP) { $env:FLOWOS_DEFAULT_PROJECT_ROADMAP } else { "FlowOS Roadmap" }
        DefaultProjectM0 = if ($env:FLOWOS_DEFAULT_PROJECT_M0) { $env:FLOWOS_DEFAULT_PROJECT_M0 } else { "FlowOS M0 Delivery" }
        DefaultProjectM1 = if ($env:FLOWOS_DEFAULT_PROJECT_M1) { $env:FLOWOS_DEFAULT_PROJECT_M1 } else { "FlowOS M1 Preparation" }
        BacklogMapFile = if ($env:FLOWOS_BACKLOG_MAP) { $env:FLOWOS_BACKLOG_MAP } else { "scripts/github/backlog-map.flowos.json" }
        RoadmapNormalizationReport = if ($env:FLOWOS_REPORT_ROADMAP_NORMALIZATION) { $env:FLOWOS_REPORT_ROADMAP_NORMALIZATION } else { "docs/process/project-management/reports/latest/roadmap-normalization.md" }
    }
}

function Get-FlowOSTargetBacklogMap {
    [CmdletBinding()]
    param(
        [string]$MapFile
    )

    if (-not $MapFile) {
        $defaults = Get-FlowOSBacklogDefaults
        $MapFile = $defaults.BacklogMapFile
    }

    if (-not (Test-Path $MapFile)) {
        throw "Backlog map file not found: $MapFile"
    }

    $content = Get-Content -Path $MapFile -Raw
    return $content | ConvertFrom-Json -Depth 20
}

function Get-FlowOSIssueBodyMirrorRelations {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Issue
    )

    $issueObject = $null

    $parsed = 0
    if ([int]::TryParse([string]$Issue, [ref]$parsed)) {
        $issueObject = Get-FlowOSIssue -Issue $parsed
    } else {
        $hasNumberProp = $false
        try {
            $hasNumberProp = $Issue -and ($Issue | Get-Member -Name 'number' -MemberType NoteProperty,Property -ErrorAction SilentlyContinue)
        } catch {
            $hasNumberProp = $false
        }
        if ($hasNumberProp) {
            $issueObject = $Issue
        } else {
            throw "Get-FlowOSIssueBodyMirrorRelations requires an issue number or issue object."
        }
    }

    $body = if ($issueObject.body) { $issueObject.body } else { "" }
    $parent = $null
    $children = @()

    $body -split "\r?\n" | ForEach-Object {
        $line = $_.Trim()
        if ($line -match '(?i)^(Parent relation|Parent issue link|Parent Epic link):\s*(.+)$') {
            $parentText = $Matches[2].Trim()
            if ($parentText -match '#(\d+)') { $parent = [int]$Matches[1] }
            elseif ($parentText -match 'issues/(\d+)') { $parent = [int]$Matches[1] }
        }

        if ($line -match '(?i)^[-*]\s*.*#(\d+)') {
            $children += [int]$Matches[1]
        }
    }

    if (-not $parent) {
        if ($body -match '(?i)(Parent relation|Parent issue link|Parent Epic link):.*?(#(\d+)|issues/(\d+))') {
            if ($Matches[3]) { $parent = [int]$Matches[3] } elseif ($Matches[4]) { $parent = [int]$Matches[4] }
        }
    }

    $children = @($children | Sort-Object -Unique)
    return [pscustomobject]@{
        Success = $true
        Source = "BodyMirror"
        ParentIssue = $parent
        ChildIssues = @($children)
        BodyMirror = if ($body) { $true } else { $false }
        Error = $null
    }
}

function Get-FlowOSIssueNativeRelations {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [int]$Issue
    )

    $repo = Get-FlowOSRepository
    $query = @"
query(`$owner:String!, `$repo:String!, `$number:Int!) {
  repository(owner:`$owner, name:`$repo) {
    issue(number:`$number) {
      number
      parent { number }
      subIssues(first:100) { nodes { number } }
    }
  }
}
"@

    $result = Invoke-FlowOSGraphQL -Query $query -Variables @{ owner = $repo.Owner; repo = $repo.Repo; number = $Issue } -SuccessPath "data.repository.issue.number"
    if (-not $result.Success) {
        return [pscustomobject]@{
            Success = $false
            Source = "Native"
            ParentIssue = $null
            ChildIssues = @()
            Error = $result.Error
            Raw = $result.StdOut
            ErrorOutput = $result.StdErr
        }
    }

    $issueObject = $result.Data.data.repository.issue
    $parentIssue = $null
    if ($issueObject.parent -and $issueObject.parent.number) {
        $parentIssue = [int]$issueObject.parent.number
    }

    $childIssues = @()
    if ($issueObject.subIssues -and $issueObject.subIssues.nodes) {
        $childIssues = @($issueObject.subIssues.nodes | Where-Object { $_.number } | ForEach-Object { [int]$_.number } | Sort-Object -Unique)
    }

    return [pscustomobject]@{
        Success = $true
        Source = "Native"
        ParentIssue = $parentIssue
        ChildIssues = @($childIssues)
        BodyMirror = $false
        Error = $null
    }
}

function Get-FlowOSIssueRelations {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Issue,

        [ValidateSet('Native','BodyMirror','Hybrid')]
        [string]$Mode = 'Hybrid'
    )

    $issueNumber = $null
    $parsed = 0
    if ([int]::TryParse([string]$Issue, [ref]$parsed)) {
        $issueNumber = $parsed
    } elseif ($Issue.PSObject.Properties.Name -contains 'number') {
        $issueNumber = [int]$Issue.number
    }

    if ($Mode -in @('Native','Hybrid') -and $issueNumber) {
        $native = Get-FlowOSIssueNativeRelations -Issue $issueNumber
        if ($native.Success -or $Mode -eq 'Native') {
            return $native
        }
    }

    if ($Mode -in @('BodyMirror','Hybrid')) {
        return Get-FlowOSIssueBodyMirrorRelations -Issue $Issue
    }

    return [pscustomobject]@{
        Success = $false
        Source = $Mode
        ParentIssue = $null
        ChildIssues = @()
        BodyMirror = $false
        Error = "Unable to read issue relations in mode '$Mode'."
    }
}

function Get-FlowOSIssueMetadata {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [int]$Issue
    )

    $issueObject = Get-FlowOSIssue -Issue $Issue
    $relations = Get-FlowOSIssueRelations -Issue $issueObject

    $labels = @()
    if ($issueObject.labels) { $labels = @($issueObject.labels | ForEach-Object { $_.name }) }
    $assignees = @()
    if ($issueObject.assignees) { $assignees = @($issueObject.assignees | ForEach-Object { $_.login }) }

    return [pscustomobject]@{
        number = $issueObject.number
        title = $issueObject.title
        state = $issueObject.state
        milestone = $issueObject.milestone
        labels = $labels
        assignees = $assignees
        url = $issueObject.url
        body = $issueObject.body
        projectItems = if ($issueObject.projectItems) { $issueObject.projectItems } else { @() }
        relationSummary = $relations
    }
}

function Get-FlowOSIssueNodeId {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [int]$Issue
    )

    $repo = Get-FlowOSRepository
    $query = @"
query($owner:String!,$repo:String!,$number:Int!) {
  repository(owner:$owner, name:$repo) {
    issue(number:$number) { id }
  }
}
"@
    $variables = @{ owner = $repo.Owner; repo = $repo.Repo; number = $Issue }
    $result = Invoke-FlowOSGraphQL -Query $query -Variables $variables -SuccessPath "data.repository.issue.id"
    if (-not $result.Success) { throw "Failed to resolve issue node id for #$Issue. $($result.Error)" }
    return $result.Data.data.repository.issue.id
}

function Get-FlowOSProjectsV2 {
    [CmdletBinding()]
    param(
        [string]$Owner,
        [string]$OwnerType
    )

    $defaults = Get-FlowOSRepositoryDefaults
    if (-not $Owner) { $Owner = $defaults.ProjectOwner }
    if (-not $OwnerType) { $OwnerType = $defaults.ProjectOwnerType }

    $query = @"
query($login:String!) {
  user(login:$login) {
    projectsV2(first:100) { nodes { id title url } }
  }
  organization(login:$login) {
    projectsV2(first:100) { nodes { id title url } }
  }
}
"@

    $result = Invoke-FlowOSGraphQL -Query $query -Variables @{ login = $Owner }
    if (-not $result.Success) { throw "Failed to query projects v2 for '$Owner'. $($result.Error)" }

    $nodes = @()
    if ($OwnerType -eq "organization" -and $result.Data.data.organization) {
        $nodes = $result.Data.data.organization.projectsV2.nodes
    } elseif ($result.Data.data.user) {
        $nodes = $result.Data.data.user.projectsV2.nodes
    } elseif ($result.Data.data.organization) {
        $nodes = $result.Data.data.organization.projectsV2.nodes
    }

    return @($nodes | ForEach-Object {
        [pscustomobject]@{
            Id = $_.id
            Title = $_.title
            Url = $_.url
            Owner = $Owner
            OwnerType = if ($result.Data.data.organization) { "organization" } else { "user" }
        }
    })
}

function Get-FlowOSProjectFields {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$ProjectId
    )

    $query = @"
query($projectId:ID!) {
  node(id:$projectId) {
    ... on ProjectV2 {
      fields(first:100) {
        nodes {
          id
          name
          __typename
          ... on ProjectV2SingleSelectField {
            options(first:100) { nodes { id name } }
          }
        }
      }
    }
  }
}
"@

    $result = Invoke-FlowOSGraphQL -Query $query -Variables @{ projectId = $ProjectId }
    if (-not $result.Success) { throw "Failed to read project v2 fields. $($result.Error)" }

    $nodes = $result.Data.data.node.fields.nodes
    return @($nodes | ForEach-Object {
        [pscustomobject]@{
            Id = $_.id
            Name = $_.name
            Type = $_.__typename
            Options = if ($_.__typename -eq 'ProjectV2SingleSelectField' -and $_.options -and $_.options.nodes) { @($_.options.nodes | ForEach-Object { [pscustomobject]@{ Id = $_.id; Name = $_.name } }) } else { @() }
        }
    })
}

function Get-FlowOSIssueProjectItems {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [int]$Issue
    )

    $issue = Get-FlowOSIssue -Issue $Issue
    if (-not $issue.projectItems) { return @() }
    return @($issue.projectItems | ForEach-Object {
        [pscustomobject]@{
            Id = $_.id
            Title = $_.title
            Url = $_.url
            FieldValues = if ($_.fieldValues) { @($_.fieldValues) } else { @() }
        }
    })
}

function Set-FlowOSProjectFieldValue {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [string]$ProjectId,
        [Parameter(Mandatory = $true)]
        [string]$ProjectItemId,
        [Parameter(Mandatory = $true)]
        [string]$FieldId,
        [Parameter(Mandatory = $true)]
        [hashtable]$Value
    )

    $caps = Test-FlowOSGitHubCapabilities
    if ($caps.ProjectItemMutation -ne 'Supported') {
        return [pscustomobject]@{
            Success = $false
            ManualVerificationRequired = $true
            Message = "Project item mutation is not supported in this environment."
            ManualInstructions = "Use GitHub Project UI to update field '$FieldId' on item '$ProjectItemId'."
        }
    }

    $action = "Set project field '$FieldId' on item '$ProjectItemId'"
    if (-not $PSCmdlet.ShouldProcess($ProjectItemId, $action)) {
        return [pscustomobject]@{
            Success = $false
            Skipped = $true
            Message = "Operation skipped by WhatIf or confirmation."
        }
    }

    $query = @"
mutation($projectId:ID!, $itemId:ID!, $fieldId:ID!, $fieldValue:ProjectV2FieldValue!) {
  updateProjectV2ItemFieldValue(input:{projectId:$projectId,itemId:$itemId,fieldId:$fieldId,value:$fieldValue}) {
    projectV2Item { id }
  }
}
"@

    $result = Invoke-FlowOSGraphQL -Query $query -Variables @{ projectId = $ProjectId; itemId = $ProjectItemId; fieldId = $FieldId; fieldValue = $Value }
    if (-not $result.Success) {
        return [pscustomobject]@{
            Success = $false
            ManualVerificationRequired = $true
            Message = "Failed to set project field value. $($result.Error)"
            Raw = $result.StdOut
            ErrorOutput = $result.StdErr
        }
    }

    return [pscustomobject]@{
        Success = $true
        Message = "Project field value update requested. Verify item id $ProjectItemId in GitHub Project."
        Raw = $result.StdOut
    }
}

function Add-FlowOSSubIssue {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [int]$ParentIssue,
        [Parameter(Mandatory = $true)]
        [int]$ChildIssue
    )

    $caps = Test-FlowOSGitHubCapabilities
    if ($caps.SubIssueMutation -ne 'Supported') {
        $parentId = $null
        $childId = $null
        try {
            $parentId = Get-FlowOSIssueNodeId -Issue $ParentIssue
            $childId = Get-FlowOSIssueNodeId -Issue $ChildIssue
        } catch {
            # ignore; we still provide manual steps
        }

        $manualCommand = if ($parentId -and $childId) {
            @"
Run: gh api graphql -f query='mutation { addSubIssue(input:{parentId:"$parentId", childId:"$childId"}) { clientMutationId } }'
"@.Trim()
        } else {
            "Use the GitHub UI to add issue #$ChildIssue as a sub-issue of issue #$ParentIssue, or obtain node ids and run the gh api graphql mutation manually."
        }

        return [pscustomobject]@{
            Success = $false
            ManualVerificationRequired = $true
            Message = "Sub-issue mutation is unavailable in this environment."
            ManualInstructions = $manualCommand
        }
    }

    $action = "Add issue #$ChildIssue as a sub-issue of #$ParentIssue"
    if (-not $PSCmdlet.ShouldProcess("#$ChildIssue", $action)) {
        return [pscustomobject]@{
            Success = $false
            Skipped = $true
            Message = "Operation skipped by WhatIf or confirmation."
        }
    }

    $repo = Get-FlowOSRepository
    $query = @"
query($owner:String!,$repo:String!,$parentNumber:Int!,$childNumber:Int!) {
  repository(owner:$owner, name:$repo) {
    parent: issue(number:$parentNumber) { id }
    child: issue(number:$childNumber) { id }
  }
}
"@
    $variables = @{ owner = $repo.Owner; repo = $repo.Repo; parentNumber = $ParentIssue; childNumber = $ChildIssue }
    $ids = Invoke-FlowOSGraphQL -Query $query -Variables $variables -SuccessPath "data.repository.parent.id"
    if (-not $ids.Success) {
        return [pscustomobject]@{
            Success = $false
            Message = "Failed to resolve issue node ids for relationship mutation. $($ids.Error)"
            Raw = $ids.StdOut
            ErrorOutput = $ids.StdErr
        }
    }

    $parentId = $ids.Data.data.repository.parent.id
    $childId = $ids.Data.data.repository.child.id

    $mutation = @"
mutation($parentId:ID!, $childId:ID!) {
  addSubIssue(input:{parentId:$parentId, childId:$childId}) {
    clientMutationId
  }
}
"@
    $mutationResult = Invoke-FlowOSGraphQL -Query $mutation -Variables @{ parentId = $parentId; childId = $childId }
    if (-not $mutationResult.Success) {
        return [pscustomobject]@{
            Success = $false
            Message = "Failed to add sub-issue mutation. $($mutationResult.Error)"
            Raw = $mutationResult.StdOut
            ErrorOutput = $mutationResult.StdErr
        }
    }

    return [pscustomobject]@{
        Success = $true
        ParentIssue = $ParentIssue
        ChildIssue = $ChildIssue
        Message = "Requested sub-issue addition. Verify on GitHub Project or issue relations view."
    }
}

function Test-FlowOSGitHubCapabilities {
    [CmdletBinding()]
    param()

    $query = @'
query {
  queryType: __type(name: "Query") { fields { name } }
  issueType: __type(name: "Issue") { fields { name } }
  projectV2Type: __type(name: "ProjectV2") { name }
  projectV2FieldType: __type(name: "ProjectV2Field") { name }
  mutationType: __type(name: "Mutation") { fields { name } }
}
'@

    $result = Invoke-FlowOSGraphQL -Query $query
    Write-FlowOSGraphQLDebug -Name 'capabilities.graphql-result.json' -Value $result

    if (-not $result.Success) {
        $capabilities = [pscustomobject]@{
            ProjectsV2Query = 'ManualVerificationRequired'
            ProjectFieldsQuery = 'ManualVerificationRequired'
            ProjectItemMutation = 'ManualVerificationRequired'
            SubIssueMutation = 'ManualVerificationRequired'
            IssueRelationSupport = 'ManualVerificationRequired'
            Error = $result.Error
            DebugId = $result.DebugId
        }
        Write-FlowOSGraphQLDebug -Name 'capabilities.final.json' -Value $capabilities
        return $capabilities
    }

    $queryFields = @()
    if ($result.Data.data.queryType -and $result.Data.data.queryType.fields) {
        $queryFields = @($result.Data.data.queryType.fields | ForEach-Object { [string]$_.name })
    }

    $issueFields = @()
    if ($result.Data.data.issueType -and $result.Data.data.issueType.fields) {
        $issueFields = @($result.Data.data.issueType.fields | ForEach-Object { [string]$_.name })
    }

    $mutationFields = @()
    if ($result.Data.data.mutationType -and $result.Data.data.mutationType.fields) {
        $mutationFields = @($result.Data.data.mutationType.fields | ForEach-Object { [string]$_.name })
    }

    Write-FlowOSGraphQLDebug -Name 'capabilities.query-fields.txt' -Value (($queryFields | Sort-Object) -join [Environment]::NewLine)
    Write-FlowOSGraphQLDebug -Name 'capabilities.issue-fields.txt' -Value (($issueFields | Sort-Object) -join [Environment]::NewLine)
    Write-FlowOSGraphQLDebug -Name 'capabilities.mutation-fields.txt' -Value (($mutationFields | Sort-Object) -join [Environment]::NewLine)
    Write-FlowOSGraphQLDebug -Name 'capabilities.subissue-fields.txt' -Value (($mutationFields | Where-Object { $_ -match 'SubIssue|Issue' } | Sort-Object) -join [Environment]::NewLine)

    $projectV2Supported = if ($queryFields -contains 'projectV2' -and $result.Data.data.projectV2Type) { 'Supported' } else { 'Unsupported' }
    $projectFieldsSupported = if ($result.Data.data.projectV2FieldType) { 'Supported' } else { 'Unsupported' }
    $projectItemMutationSupported = if (($mutationFields -contains 'updateProjectV2ItemFieldValue') -or ($mutationFields -contains 'addProjectV2ItemById')) { 'Supported' } else { 'Unsupported' }
    $subIssueMutationSupported = if ($mutationFields -contains 'addSubIssue') { 'Supported' } else { 'Unsupported' }
    $issueRelationSupport = if (($issueFields -contains 'parent') -and ($issueFields -contains 'subIssues')) { 'Supported' } else { 'Unsupported' }

    $capabilities = [pscustomobject]@{
        ProjectsV2Query = $projectV2Supported
        ProjectFieldsQuery = $projectFieldsSupported
        ProjectItemMutation = $projectItemMutationSupported
        SubIssueMutation = $subIssueMutationSupported
        IssueRelationSupport = $issueRelationSupport
        Error = $null
        DebugId = $result.DebugId
    }

    Write-FlowOSGraphQLDebug -Name 'capabilities.final.json' -Value $capabilities
    return $capabilities
}

function Export-FlowOSBacklogState {
    [CmdletBinding()]
    param(
        [ValidateSet('open','closed','all')]
        [string]$State = 'open',
        [string]$OutDirectory = '.',
        [switch]$IncludeBodies
    )

    $repo = Get-FlowOSRepository
    $fields = @('number','title','state','labels','assignees','milestone','url','projectItems')
    if ($IncludeBodies) { $fields += 'body' }

    $typeFiles = @{
        Epic = 'open-epics.json'
        Feature = 'open-features.json'
        Task = 'open-tasks.json'
        Bug = 'open-bugs.json'
    }

    if (-not (Test-Path $OutDirectory)) {
        New-Item -ItemType Directory -Path $OutDirectory -Force | Out-Null
    }

    foreach ($type in $typeFiles.Keys) {
        $outputPath = Join-Path $OutDirectory $typeFiles[$type]
        $args = @('issue', 'list', '--repo', $repo.Repository, '--state', $State, '--label', "type:$type", '--limit', '1000', '--json', ($fields -join ','))
        $result = Invoke-FlowOSGh -Args $args -ParseJson
        if (-not $result.Success) {
            throw "Failed to export $type backlog state. $($result.Error)`n$($result.StdErr)"
        }

        Set-Content -Path $outputPath -Value ($result.Data | ConvertTo-Json -Depth 20)
    }

    $milestonesResult = Invoke-FlowOSGh -Args @('api', "repos/$($repo.Owner)/$($repo.Repo)/milestones?state=all&per_page=100") -ParseJson
    if (-not $milestonesResult.Success) {
        throw "Failed to export milestones. $($milestonesResult.Error)`n$($milestonesResult.StdErr)"
    }
    Set-Content -Path (Join-Path $OutDirectory 'milestones.json') -Value ($milestonesResult.Data | ConvertTo-Json -Depth 20)

    $labelsResult = Invoke-FlowOSGh -Args @('api', "repos/$($repo.Owner)/$($repo.Repo)/labels?per_page=100") -ParseJson
    if (-not $labelsResult.Success) {
        throw "Failed to export labels. $($labelsResult.Error)`n$($labelsResult.StdErr)"
    }
    Set-Content -Path (Join-Path $OutDirectory 'labels.json') -Value ($labelsResult.Data | ConvertTo-Json -Depth 20)

    return [pscustomobject]@{
        OutDirectory = (Resolve-Path $OutDirectory).Path
        State = $State
        IncludeBodies = $IncludeBodies.IsPresent
        Files = $typeFiles.Values + @('milestones.json','labels.json')
    }
}

function Test-FlowOSBacklogHierarchy {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$BacklogMap,
        [switch]$Strict,
        [ValidateSet('Native','BodyMirror','Hybrid')]
        [string]$RelationMode = 'Hybrid',
        [switch]$AcceptBodyMirrorFallback
    )

    $missing = @()
    $fallbackUsed = $false
    $nativeReadFailed = $false

    foreach ($group in $BacklogMap.Groups) {
        foreach ($relation in $group.Relations) {
            foreach ($child in $relation.Children) {
                $relationInfo = Get-FlowOSIssueRelations -Issue $child -Mode $RelationMode

                if ($relationInfo.Source -in @('Fallback','BodyMirror')) { $fallbackUsed = $true }
                if (-not $relationInfo.Success -and $relationInfo.Source -eq 'Native') { $nativeReadFailed = $true }

                if (-not $relationInfo.Success -or -not $relationInfo.ParentIssue -or $relationInfo.ParentIssue -ne $relation.Parent) {
                    $missing += [pscustomobject]@{
                        Parent = $relation.Parent
                        Child = $child
                        ActualParent = $relationInfo.ParentIssue
                        Source = $relationInfo.Source
                        Error = $relationInfo.Error
                    }
                }
            }
        }
    }

    $state = 'PASS'
    if (@($missing).Count -gt 0) {
        if ($fallbackUsed -and -not $AcceptBodyMirrorFallback) {
            $state = 'MANUAL_VERIFICATION_REQUIRED'
        } else {
            $state = 'BLOCKED'
        }
    } elseif ($fallbackUsed -and -not $AcceptBodyMirrorFallback) {
        $state = 'MANUAL_VERIFICATION_REQUIRED'
    }

    return [pscustomobject]@{
        State = $state
        MissingRelations = @($missing)
        FallbackUsed = $fallbackUsed
        NativeReadFailed = $nativeReadFailed
        RelationMode = $RelationMode
        AcceptBodyMirrorFallback = $AcceptBodyMirrorFallback.IsPresent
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
    "Invoke-FlowOSGh",
    "Invoke-FlowOSGhJson",
    "Invoke-FlowOSGhGraphQL",
    "Get-FlowOSRepository",
    "Get-FlowOSRepositoryDefaults",
    "Get-FlowOSBacklogDefaults",
    "Get-FlowOSTargetBacklogMap",
    "Get-FlowOSIssue",
    "Get-FlowOSIssueMetadata",
    "Get-FlowOSIssueRelations",
    "Get-FlowOSIssueNodeId",
    "Get-FlowOSProjectsV2",
    "Get-FlowOSProjectFields",
    "Get-FlowOSIssueProjectItems",
    "Set-FlowOSProjectFieldValue",
    "Add-FlowOSSubIssue",
    "Export-FlowOSBacklogState",
    "Test-FlowOSGitHubCapabilities",
    "Test-FlowOSBacklogHierarchy",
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
