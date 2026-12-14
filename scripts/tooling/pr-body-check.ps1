# SPDX-License-Identifier: Apache-2.0
#Requires -Version 7.0
<#
.SYNOPSIS
    Checks a pull request body against .github/pull_request_template.md, in GitHub, without the flowos CLI.
.DESCRIPTION
    FlowOS#12542 item 3: an outside contributor has no `flowos pr validate`, so the body rules it enforces
    must also run as a GitHub check. This is the subset that needs nothing but the body text:
      - every required section heading is present;
      - `## Summary` says something (an HTML comment alone, the template's placeholder, is empty);
      - a `Trace IDs:` line and a `Commands run / reason not run:` line with text on the same line;
      - an issue reference: `Closes|Fixes|Resolves #N` or `Related: #N` (also `owner/repo#N`);
      - when the PR changes a UI file (`src/Web/**` .razor/.css/.js, listed in PR_FILES): a `Board:` line and a
        `Table:` line (FlowOS#12826). It reads their form only; that the board and the #8226 row are the right
        ones stays with the `board-gate` hook and the reviewer.
    It does not judge whether a referenced issue exists or what the trace ids mean: that stays in
    `flowos pr validate`, which reads the tracker.

    The body comes from the PR_BODY environment variable, never from the command line: the workflow sets it
    from the event, so text in a body cannot become shell or PowerShell code.

    Exit 0: no findings. Exit 1: findings, each printed as a GitHub `::error::` annotation.
    Covered by tests/Scripts/Test-PrBodyCheck.ps1.
#>
param(
    [string]$Body = $env:PR_BODY
)

$ErrorActionPreference = "Stop"

$requiredSections = @("Summary", "Related Issues", "Scope / Impact", "Validation", "Traceability", "Notes")

function Get-Section {
    param([string]$Text, [string]$Name)
    $pattern = '(?ms)^##[ \t]+' + [regex]::Escape($Name) + '[ \t]*\r?$(.*?)(?=^##[ \t]|\z)'
    $m = [regex]::Match($Text, $pattern)
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

function Test-PrBody {
    param([string]$Text, [string[]]$Files = @())
    $findings = [System.Collections.Generic.List[string]]::new()
    if ([string]::IsNullOrWhiteSpace($Text)) {
        $findings.Add("The PR body is empty. Fill in .github/pull_request_template.md (CONTRIBUTING.md → Pull requests).")
        return , $findings
    }

    foreach ($name in $requiredSections) {
        if ($null -eq (Get-Section -Text $Text -Name $name)) {
            $findings.Add(('Missing section `## {0}` (see .github/pull_request_template.md).' -f $name))
        }
    }

    $summary = Get-Section -Text $Text -Name "Summary"
    if ($null -ne $summary) {
        $withoutComments = [regex]::Replace($summary, '(?s)<!--.*?-->', '')
        if ([string]::IsNullOrWhiteSpace($withoutComments)) {
            $findings.Add('`## Summary` is empty: say what changed and why.')
        }
    }

    foreach ($label in @("Trace IDs", "Commands run / reason not run")) {
        $line = [regex]::Match($Text, '(?m)^[ \t]*(?:[-*][ \t]+)?' + [regex]::Escape($label) + ':[ \t]*(.*)$')
        if (-not $line.Success) {
            $findings.Add(('Missing a `{0}:` line (see .github/pull_request_template.md).' -f $label))
        }
        elseif ([string]::IsNullOrWhiteSpace([regex]::Replace($line.Groups[1].Value, '<!--.*?-->', ''))) {
            $findings.Add(('`{0}:` has nothing after it. Write the value on the same line, or `N/A` with a reason.' -f $label))
        }
    }

    $reference = '(?mi)(?:\b(?:closes|fixes|resolves)\b[ \t]+|\brelated:[ \t]*)(?:[\w.-]+/[\w.-]+)?#\d+'
    # The template's own comment shows `Closes #123` as an example: a reference inside a comment is not one.
    if (-not [regex]::IsMatch([regex]::Replace($Text, '(?s)<!--.*?-->', ''), $reference)) {
        $findings.Add('No issue reference: write `Closes #N` for the issue this PR completes, or `Related: #N`.')
    }

    foreach ($f in (Test-BoardLines -Text $Text -Files $Files)) { $findings.Add($f) }

    return , $findings
}

function Test-BoardLines {
    param([string]$Text, [string[]]$Files)
    if (@($Files | Where-Object { $_ -match '^src/Web/.*\.(razor|css|js)$' }).Count -eq 0) { return }
    $visible = [regex]::Replace($Text, '(?s)<!--.*?-->', '')
    $board = [regex]::Match($visible, '(?m)^[ \t]*Board:[ \t]*(\S.*?)[ \t]*\r?$')
    if (-not $board.Success) {
        'This PR changes UI files: add a `Board:` line naming the board files from docs/ui/redesign/board-index.md, or `Board: N/A - <reason>` when no pixel changes.'
        return
    }
    $value = $board.Groups[1].Value
    if ($value -match '^N/?A\b') {
        if ($value -notmatch '[\u2014\u2013-]\s*\S{3,}') { '`Board: N/A` needs a reason after a dash: `Board: N/A - tooling only`.' }
        return
    }
    # A token-wide change names its boards once and has no route rows.
    if ($value -match '^\S.*\u00b7\s*global$') { return }
    if ($visible -notmatch '(?m)^[ \t]*Table:[ \t]*(#8226[ \t]*\u00b7[ \t]*\S+[ \t]*\u00b7[ \t]*\S|none[ \t]*[\u2014\u2013-][ \t]*\S)') {
        'This PR changes UI files: add `Table: #8226 · <route> · <state>` for each changed route (the table is issue #8226), or `Table: none - <component>` when no route changes.'
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    $found = Test-PrBody -Text $Body -Files @("$env:PR_FILES" -split "\r?\n" | Where-Object { $_ })
    foreach ($f in $found) { Write-Host "::error title=PR body::$f" }
    if ($found.Count -gt 0) {
        Write-Host "$($found.Count) finding(s). Edit the PR description; this check re-runs on every edit."
        exit 1
    }
    Write-Host "PR body: every required section and line is present."
    exit 0
}
