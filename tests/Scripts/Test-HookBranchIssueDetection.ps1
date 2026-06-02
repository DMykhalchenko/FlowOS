#Requires -Version 7.0
<#
.SYNOPSIS
    Validates hook branch issue number detection logic.
.DESCRIPTION
    Tests the regex-based branch name parsing used by pre-commit and pre-push hooks
    to auto-detect the linked issue number without requiring FLOWOS_HOOK_ISSUE to be set.
    Run with: pwsh tests/Scripts/Test-HookBranchIssueDetection.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

function Assert-Equal {
    param($Expected, $Actual, $Label)
    if ($Expected -ne $Actual) {
        Write-Host "FAIL: $Label — expected '$Expected', got '$Actual'" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

function Get-IssueNumberFromBranch {
    param([string]$Branch)
    if ($Branch -match '-(\d+)$') { return $Matches[1] }
    return $null
}

Assert-Equal "248" (Get-IssueNumberFromBranch "task/enforce-agent-pr-creation-through-issue-aware-tool-248") "task branch with issue number"
Assert-Equal "249" (Get-IssueNumberFromBranch "task/extend-git-hooks-with-flowos-tool-actions-249") "task branch 249"
Assert-Equal "99"  (Get-IssueNumberFromBranch "feat/slug-99") "short feat branch"
Assert-Equal "1"   (Get-IssueNumberFromBranch "fix/a-1") "minimal fix branch"
Assert-Equal $null (Get-IssueNumberFromBranch "main") "main branch returns null"
Assert-Equal $null (Get-IssueNumberFromBranch "develop") "develop branch returns null"
Assert-Equal $null (Get-IssueNumberFromBranch "feat/no-issue") "branch without trailing number"
Assert-Equal $null (Get-IssueNumberFromBranch "") "empty branch returns null"
Assert-Equal "10"  (Get-IssueNumberFromBranch "codex/issue-250-state-export-10") "codex branch with number at end"

if ($failures -gt 0) {
    Write-Host "`n$failures test(s) failed." -ForegroundColor Red
    exit 1
}
else {
    Write-Host "`nAll tests passed." -ForegroundColor Green
    exit 0
}
