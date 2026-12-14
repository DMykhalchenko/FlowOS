# SPDX-License-Identifier: Apache-2.0
#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/tooling/pr-body-check.ps1 — the PR-body check an outside contributor meets in GitHub (#12542 item 3).
.DESCRIPTION
    The control first: the untouched template must produce findings and a filled body must produce none, so the
    check has shown it can answer both ways. Then one case per rule, and a body that carries PowerShell
    subexpression syntax, which must stay text: the body is read from PR_BODY and never evaluated.

    Run with: pwsh tests/Scripts/Test-PrBodyCheck.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0
$script = (Resolve-Path (Join-Path $PSScriptRoot "../../scripts/tooling/pr-body-check.ps1")).Path
$template = Get-Content -Raw (Resolve-Path (Join-Path $PSScriptRoot "../../.github/pull_request_template.md")).Path
. $script

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) { Write-Host "FAIL: $Label" -ForegroundColor Red; $script:failures++ }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

function Find {
    param([string]$Text, [string]$Needle)
    return @((Test-PrBody -Text $Text) | Where-Object { $_ -like "*$Needle*" }).Count -gt 0
}

$filled = @'
## Summary

The guard now names the file it refused.

## Related Issues

Closes #123

## Scope / Impact

- [x] Tenant boundaries reviewed

## Validation

- [x] Tests pass
- Commands run / reason not run: `dotnet test tests/Unit` — 12 passed

## Traceability

- Trace IDs: TRC-EXAMPLE-001
- Design sources reviewed: N/A — a message text

## Found along the way

none

## Notes

None.
'@

$templateFindings = Test-PrBody -Text $template
Assert-True ($templateFindings.Count -ge 4) "the untouched template has findings (got $($templateFindings.Count))"
Assert-True (Find $template "Summary") "the template's placeholder Summary counts as empty"
Assert-True (Find $template "Trace IDs") "the template's empty Trace IDs line is a finding"
Assert-True (Find $template "Commands run") "the template's empty Commands run line is a finding"
Assert-True (Find $template "issue reference") "the template's comment-only Related Issues has no reference"

Assert-True ((Test-PrBody -Text $filled).Count -eq 0) "a filled body has no findings: $((Test-PrBody -Text $filled) -join ' | ')"

Assert-True (Find "" "empty") "an empty body is one finding"
Assert-True (Find ($filled -replace '(?m)^## Notes', '## Remarks') "## Notes") "a missing section is named"
Assert-True (Find ($filled -replace 'The guard now names the file it refused\.', '<!-- what changed -->') "Summary") "a Summary holding only a comment is empty"
Assert-True (Find ($filled -replace 'Trace IDs: TRC-EXAMPLE-001', "Trace IDs:`n  - TRC-EXAMPLE-001") "Trace IDs") "a value in a bullet under the label does not count"
Assert-True (Find ($filled -replace 'Closes #123', 'see the issue') "issue reference") "no reference is a finding"
Assert-True (-not (Find ($filled -replace 'Closes #123', 'Related: DMykhalchenko/flowos-ops#3342') "issue reference")) "Related: owner/repo#N is a reference"
Assert-True (-not (Find ($filled -replace 'Closes #123', 'Fixes #7') "issue reference")) "Fixes #N is a reference"

$hostile = $filled -replace 'The guard now names the file it refused\.', 'Text with $(Write-Output INJECTED) and `n a backtick'
$env:PR_BODY = $hostile
$out = & pwsh -NoProfile -File $script 2>&1 | Out-String
$code = $LASTEXITCODE
Remove-Item Env:PR_BODY
Assert-True ($code -eq 0) "a body with subexpression syntax passes as text (exit $code)"
Assert-True ($out -notmatch 'INJECTED') "nothing in the body is evaluated"

$env:PR_BODY = $template
$out = & pwsh -NoProfile -File $script 2>&1 | Out-String
$code = $LASTEXITCODE
Remove-Item Env:PR_BODY
Assert-True ($code -eq 1) "findings exit 1 (exit $code)"
Assert-True ($out -match '::error title=PR body::') "findings are GitHub error annotations"

$ui = @("src/Web/FlowOS.Web/Components/Pages/Home.razor")
function Board {
    param([string]$Lines, [string[]]$Files = $ui)
    return @((Test-PrBody -Text "$filled`n$Lines" -Files $Files) | Where-Object { $_ -match 'Board|Table' }).Count
}

Assert-True ((Board "") -eq 1) "a UI change without a Board line is a finding"
Assert-True ((Board "" @("docs/x.md", "src/Web/FlowOS.Web/Resources/A.resx")) -eq 0) "no UI file, no board rule"
Assert-True ((Board "<!-- Board: Home.html -->") -eq 1) "a Board line inside a comment does not count"
Assert-True ((Board "Board: Home.html") -eq 1) "a board without a Table line is a finding"
Assert-True ((Board "Board: Home.html`nTable: #8226 · / · совпадает") -eq 0) "Board and Table lines pass"
Assert-True ((Board "Board: Home.html`r`nTable: none - SiteFooter") -eq 0) "Table: none for a component passes"
Assert-True ((Board "Board: N/A - tooling only") -eq 0) "N/A with a reason passes"
Assert-True ((Board "Board: N/A") -eq 1) "N/A without a reason is a finding"
Assert-True ((Board "Board: StatesLight · global") -eq 0) "a global board needs no Table"

$env:PR_BODY = $filled
$env:PR_FILES = $ui[0]
$out = & pwsh -NoProfile -File $script 2>&1 | Out-String
$code = $LASTEXITCODE
Remove-Item Env:PR_BODY, Env:PR_FILES
Assert-True ($code -eq 1 -and $out -match 'Board') "the script reads the changed files from PR_FILES (exit $code)"

if ($failures -gt 0) { Write-Host "$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "All passed" -ForegroundColor Green
