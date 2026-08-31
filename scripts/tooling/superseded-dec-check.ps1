<#
.SYNOPSIS
    Flags files that cite a SUPERSEDED decision without citing the decision that superseded it (#4852).

.DESCRIPTION
    Documentation drift is mostly not detectable by machine — a prose sentence about how the code
    behaves goes stale silently and no grep can adjudicate it. Exactly ONE shape of it is decidable,
    and this script checks that one:

        a file cites DEC-A; the decision log says DEC-A was superseded by DEC-B; the file never
        mentions DEC-B.

    That is a pure reference question. It needs no judgement about what the file means, which is why
    it is worth automating when the general problem is not.

    Why this shape matters more than its narrowness suggests: a supersession is precisely the moment
    when every file quoting the old decision becomes wrong at once, silently, in a codebase where
    nobody has a list of them. Measured on #4852 — DEC-088 -> DEC-093 had SEVEN stale citations
    across docs, domain code and tests. Manual milestone review had found one of them.

    NOT detected, and deliberately out of scope (see documentation-governance.md -> Drift detection):
      * a doc sentence asserting code state that the code no longer matches, citing no DEC at all;
      * a decision applied to one document and not to its sibling, where neither is superseded;
      * a superseded decision whose citation is CORRECT because the file is narrating history.
    The third is a false positive this script accepts by design — see -Acknowledge below.

.PARAMETER Acknowledge
    Treat a file as clean when it mentions the superseding DEC *or* any issue number recorded on
    either side of the supersession (e.g. `#4402` for DEC-088 -> DEC-093). A file narrating the
    correction by its issue number is not drift, and demanding the DEC id specifically would train
    people to paste an id rather than to state the correction. On by default; -Acknowledge:$false
    demands the DEC id itself.

.PARAMETER Path
    Roots to scan. Defaults to docs, src, tests, pro.

.EXAMPLE
    pwsh ./scripts/tooling/superseded-dec-check.ps1              # report; exit 2 on findings
    pwsh ./scripts/tooling/superseded-dec-check.ps1 -Quiet       # exit code only
#>
[CmdletBinding()]
param(
    [string[]] $Path = @('docs', 'src', 'tests', 'pro'),
    [switch]   $Quiet,
    [bool]     $Acknowledge = $true
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$logPath  = Join-Path $repoRoot 'docs/domain/decision-log.md'
if (-not (Test-Path $logPath)) { Write-Error "decision-log.md not found at $logPath"; exit 1 }

$lines = Get-Content -LiteralPath $logPath

# Split the log into entries: header line index -> DEC id.
$entries = @()
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^##\s+(DEC-\d+)\s*$') {
        $entries += [pscustomobject]@{ Id = $Matches[1]; Start = $i }
    }
}
for ($e = 0; $e -lt $entries.Count; $e++) {
    $end = if ($e + 1 -lt $entries.Count) { $entries[$e + 1].Start - 1 } else { $lines.Count - 1 }
    $entries[$e] | Add-Member -NotePropertyName End -NotePropertyValue $end
}

# Collect supersession pairs from BOTH directions the log actually uses:
#   "Status: Superseded by DEC-B" / "Superseded by: DEC-B"  on the superseded entry
#   "- Supersedes: DEC-A"                                    on the superseding entry
$pairs = @{}   # superseded id -> superseding id
foreach ($entry in $entries) {
    $body = ($lines[$entry.Start..$entry.End] -join "`n")
    foreach ($m in [regex]::Matches($body, 'Superseded by:?\s*\*{0,2}\s*(DEC-\d+)')) {
        $pairs[$entry.Id] = $m.Groups[1].Value
    }
    foreach ($m in [regex]::Matches($body, 'Supersedes:\s*\*{0,2}\s*(DEC-\d+)')) {
        $pairs[$m.Groups[1].Value] = $entry.Id
    }
}

if ($pairs.Count -eq 0) {
    if (-not $Quiet) { Write-Host 'No supersessions recorded in decision-log.md — nothing to check.' }
    exit 0
}

# Only the entry's IDENTITY lines - the header block down to and including Owner/Status/Supersedes -
# not its whole body. A supersession entry's body cites many issues incidentally (DEC-093 names #4476,
# #4531, #3181, #3182 while discussing consequences); accepting any of them as an acknowledgement
# excuses a file that merely shares a subject, which is how the first version of this script silently
# passed SubscriptionPlan.cs - the very file #4852 was filed about.
function Get-EntryIdentity([string] $id) {
    $entry = $entries | Where-Object { $_.Id -eq $id } | Select-Object -First 1
    if ($null -eq $entry) { return '' }
    $stop = $entry.Start
    for ($i = $entry.Start; $i -le $entry.End; $i++) {
        if ($lines[$i] -match '^\s*-\s*(Context|Decision|Options|Consequences|Why)\b') { break }
        $stop = $i
    }
    return ($lines[$entry.Start..$stop] -join "`n")
}

$roots = $Path | ForEach-Object { Join-Path $repoRoot $_ } | Where-Object { Test-Path $_ }
$files = Get-ChildItem -Path $roots -Recurse -File -Include *.md, *.cs, *.razor, *.css, *.js |
         Where-Object { $_.FullName -ne (Resolve-Path $logPath).Path }

$findings = @()
foreach ($old in $pairs.Keys | Sort-Object) {
    $new = $pairs[$old]

    # Issue numbers recorded on either side of the supersession count as an acknowledgement.
    $aliases = [System.Collections.Generic.HashSet[string]]::new()
    [void]$aliases.Add($new)
    if ($Acknowledge) {
        # ONLY the superseding entry's identity issues. Not the superseded entry's: a file citing the
        # OLD decision's originating issue is quoting the decision that was overturned - that is the
        # drift itself, not an acknowledgement of the correction. Accepting it passed SubscriptionPlan.cs
        # (cites DEC-088 and #4333, DEC-088's own owner-input issue), which is the file #4852 was filed
        # about. Measured on the pre-fix tree: 6 findings with that leniency, 8 without it.
        $identity = Get-EntryIdentity $new
        foreach ($m in [regex]::Matches($identity, '#(\d{3,6})')) { [void]$aliases.Add('#' + $m.Groups[1].Value) }
    }

    foreach ($file in $files) {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        if ($null -eq $text -or $text -notmatch [regex]::Escape($old)) { continue }
        $acknowledged = $false
        foreach ($alias in $aliases) {
            if ($text -match [regex]::Escape($alias)) { $acknowledged = $true; break }
        }
        if ($acknowledged) { continue }
        $lineNo = (Select-String -LiteralPath $file.FullName -SimpleMatch $old |
                   Select-Object -First 1).LineNumber
        $findings += [pscustomobject]@{
            File        = [IO.Path]::GetRelativePath($repoRoot, $file.FullName).Replace('\', '/')
            Line        = $lineNo
            Superseded  = $old
            Superseding = $new
        }
    }
}

if (-not $Quiet) {
    if ($findings.Count -eq 0) {
        Write-Host "OK - no file cites a superseded decision without its replacement ($($pairs.Count) supersession(s) checked)."
    }
    else {
        Write-Host ''
        Write-Host "Superseded-decision citations without their replacement: $($findings.Count)" -ForegroundColor Yellow
        Write-Host ''
        foreach ($f in $findings | Sort-Object Superseded, File) {
            Write-Host ("  {0}:{1}" -f $f.File, $f.Line) -ForegroundColor Yellow
            Write-Host ("      cites {0}, superseded by {1}, which it never mentions" -f $f.Superseded, $f.Superseding)
        }
        Write-Host ''
        Write-Host 'Each is either drift to fix, or a deliberate historical reference - in which case say so'
        Write-Host 'in the file by naming the superseding decision or its issue. Silence is what this checks for.'
    }
}

if ($findings.Count -gt 0) { exit 2 } else { exit 0 }
