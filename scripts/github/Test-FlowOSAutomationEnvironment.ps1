[CmdletBinding()]
param(
    [switch]$Json,
    [string]$OutJson
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$modulePath = Join-Path $PSScriptRoot 'FlowOS.GitHub.psm1'
Import-Module $modulePath -Force
Import-FlowOSEnv

function Write-FlowOSResult {
    param(
        [string]$State,
        [string[]]$Lines
    )
    Write-Host "Automation environment check: $State"
    foreach ($line in $Lines) { Write-Host $line }
}

function Resolve-FlowOSEnvironmentState {
    param(
        [string[]]$Warnings,
        [string[]]$Blockers
    )
    if ($Blockers.Count -gt 0) { return 'BLOCKED' }
    if ($Warnings.Count -gt 0) { return 'WARN' }
    return 'PASS'
}

function Parse-GitRemoteRepository {
    param(
        [string]$RemoteUrl
    )
    if (-not $RemoteUrl) { return $null }
    $remote = $RemoteUrl.Trim()
    if ($remote -match 'github.com[:/](?<owner>[^/]+)/(?<repo>[^/.]+)') {
        return "$($Matches.owner)/$($Matches.repo)"
    }
    return $null
}

$lines = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]
$blockers = New-Object System.Collections.Generic.List[string]

$ghCommand = Get-Command gh -ErrorAction SilentlyContinue
if (-not $ghCommand) {
    $blockers.Add('GitHub CLI (gh) is not installed.')
} else {
    $lines.Add("gh CLI found: $($ghCommand.Source)")
}

$repoRoot = $null
$gitCommand = Get-Command git -ErrorAction SilentlyContinue
if ($gitCommand) {
    try {
        $root = (& git rev-parse --show-toplevel 2>&1).Trim()
        if ($LASTEXITCODE -eq 0 -and $root) { $repoRoot = $root }
    } catch {
        $repoRoot = $null
    }
}

if (-not $repoRoot) {
    $current = (Get-Location).Path
    if (Test-Path (Join-Path $current '.git')) {
        $repoRoot = $current
        $warnings.Add('Repository root was inferred from current directory, not git metadata.')
    }
}

if ($repoRoot) {
    $lines.Add("Repository root: $repoRoot")
    $envExamplePath = Join-Path $repoRoot '.env.example'
    if (Test-Path $envExamplePath) {
        $lines.Add('Found .env.example')
    } else {
        $warnings.Add('.env.example was not found in repository root.')
    }
    $envPath = Join-Path $repoRoot '.env'
    if (Test-Path $envPath) {
        $lines.Add('Local .env file detected')
    } else {
        $lines.Add('Local .env file is missing; this is optional but recommended for local overrides.')
    }
} else {
    $warnings.Add('Repository root could not be detected automatically.')
}

$repoIdentity = $null
if ($repoRoot -and $gitCommand) {
    try {
        $remoteUrl = (& git -C $repoRoot remote get-url origin 2>&1).Trim()
        if ($LASTEXITCODE -eq 0 -and $remoteUrl) {
            $repoIdentity = Parse-GitRemoteRepository -RemoteUrl $remoteUrl
            if ($repoIdentity) {
                $lines.Add("Git remote origin detected: $repoIdentity")
            } else {
                $warnings.Add("Unable to parse Git remote origin URL: $remoteUrl")
            }
        }
    } catch {
    }
}

if (-not $repoIdentity) {
    $repoIdentity = $env:FLOWOS_GITHUB_REPOSITORY
    if ($repoIdentity) {
        $lines.Add("Repository identity from env: $repoIdentity")
    }
}

if ($repoIdentity -and $repoIdentity -ne 'DMykhalchenko/FlowOS') {
    $warnings.Add("Current repository appears to be '$repoIdentity'. Expected 'DMykhalchenko/FlowOS'.")
}

$authStatus = $null
$authOutput = $null
if ($ghCommand) {
    try {
        $authOutput = & gh auth status 2>&1
        if ($LASTEXITCODE -ne 0) {
            $blockers.Add('gh auth status failed. Authenticate with gh auth login.')
        } else {
            $lines.Add('gh auth status: OK')
            $authText = $authOutput -join "`n"
            $requiredScopes = @('repo','read:org','project','read:project')
            $missing = @()
            foreach ($scope in $requiredScopes) {
                if ($authText -notmatch [Regex]::Escape($scope)) {
                    $missing += $scope
                }
            }
            if ($missing.Count -gt 0) {
                $warnings.Add("Potential missing gh scopes: $($missing -join ', '). Refresh with gh auth refresh -h github.com -s repo,read:org,project,read:project")
            } else {
                $lines.Add('Required gh scopes appear to be present.')
            }
        }
    } catch {
        $blockers.Add('Unexpected error while running gh auth status.')
    }
}

if ($repoRoot -and $ghCommand -and -not $blockers.Count) {
    try {
        $rateOutput = & gh api rate_limit 2>&1
        if ($LASTEXITCODE -eq 0) {
            $lines.Add('gh API rate limit query succeeded.')
        } else {
            $warnings.Add('gh API rate limit query failed or returned non-zero status.')
        }
    } catch {
        $warnings.Add('Unable to query gh API rate limit.')
    }
}

$state = Resolve-FlowOSEnvironmentState -Warnings $warnings -Blockers $blockers
$report = [pscustomobject]@{
    script = 'Test-FlowOSAutomationEnvironment.ps1'
    state = $state
    ghInstalled = ($null -ne $ghCommand)
    repositoryRoot = $repoRoot
    repositoryIdentity = $repoIdentity
    envExampleExists = (if ($repoRoot) { Test-Path (Join-Path $repoRoot '.env.example') } else { $false })
    envExists = (if ($repoRoot) { Test-Path (Join-Path $repoRoot '.env') } else { $false })
    authStatus = if ($authOutput) { $authOutput -join "`n" } else { $null }
    warnings = $warnings
    blockers = $blockers
    startedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    finishedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
}

Write-FlowOSResult -State $state -Lines @($lines + $warnings + $blockers)

if ($Json -or $OutJson) {
    $outputPath = if ($OutJson) { $OutJson } else { Join-Path $PSScriptRoot 'Test-FlowOSAutomationEnvironment.json' }
    Set-Content -Path $outputPath -Value ($report | ConvertTo-Json -Depth 10) -Encoding utf8
    Write-Host "JSON report written to $outputPath"
}

if ($state -eq 'BLOCKED') { exit 2 }
exit 0
