#Requires -Version 7.0
<#
.SYNOPSIS
  One-shot ledger of every deferral marker in tracked code: TODO / FIXME / HACK / Workaround: / shortcut:.
.DESCRIPTION
  flowos-edit-guard refuses a NEW marker without an issue reference, but nothing lists the ones already there
  or the `shortcut:` ones, so a deferral can quietly become permanent. This reads and reports only; it changes
  nothing. Convention for a deliberate shortcut: `shortcut: <the limit>, <when to upgrade>`.
  A row is tagged `no-ref` when a TODO/FIXME/HACK/Workaround names no issue (#N or owner/repo#N), and
  `no-trigger` when a `shortcut:` names no upgrade condition (nothing after a comma). Exit 0 always (a report, not a gate); -Strict
  exits 2 when any row carries a tag.
.PARAMETER RepoRoot
  Repository to scan (default: this script's repository).
.PARAMETER Strict
  Exit 2 when any row is tagged.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
$pattern = '(//|/\*|#|<!--|@\*) ?.*\b(TODO|FIXME|HACK|Workaround:)|(//|/\*|#|<!--|@\*) ?shortcut:'
$extensions = '*.cs', '*.razor', '*.py', '*.ps1', '*.sh', '*.js', '*.ts', '*.css', '*.yml', '*.yaml'
$issueRef = '(?:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+)?#\d+'

$hits = git -C $RepoRoot grep -nE $pattern -- @extensions ':!.claude/hooks/*.test.py' ':!.claude/hooks/flowos-edit-guard.py' ':!scripts/tooling/debt-ledger.ps1'
if ($LASTEXITCODE -gt 1) { throw 'git grep failed' }

$rows = foreach ($hit in $hits) {
    if ($hit -notmatch '^(?<file>[^:]+):(?<line>\d+):(?<text>.*)$') { continue }
    $file = $Matches.file
    $line = [int]$Matches.line
    $text = $Matches.text.Trim()
    $marker = [regex]::Match($text, '\b(TODO|FIXME|HACK|Workaround:)|(?:^|//|/\*|#|<!--|@\*) ?(shortcut:)').Value.Trim(' /*#<!-@').TrimEnd(':')
    $tags = @()
    if ($marker -ne 'shortcut' -and $text -notmatch $issueRef) { $tags += 'no-ref' }
    if ($marker -eq 'shortcut' -and $text -notmatch 'shortcut:[^,]+,\s*\S') { $tags += 'no-trigger' }
    [pscustomobject]@{ File = $file; Line = $line; Marker = $marker; Tags = $tags; Text = $text }
}

$rows = @($rows)
foreach ($group in $rows | Group-Object File) {
    Write-Output $group.Name
    foreach ($r in $group.Group) {
        $tag = if ($r.Tags.Count) { '  [' + ($r.Tags -join ',') + ']' } else { '' }
        Write-Output ("  {0}  {1}{2}  {3}" -f $r.Line, $r.Marker, $tag, $r.Text)
    }
}
$tagged = @($rows | Where-Object { $_.Tags.Count }).Count
Write-Output ("{0} markers, {1} tagged (no-ref / no-trigger)." -f $rows.Count, $tagged)
if ($Strict -and $tagged -gt 0) { exit 2 }
