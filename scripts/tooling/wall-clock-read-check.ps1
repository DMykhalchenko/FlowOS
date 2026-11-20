#Requires -Version 7.0
<#
.SYNOPSIS
  Pre-commit text scan for direct DateTime(Offset).UtcNow/Now/Today reads (TIME-003, #9702).
.DESCRIPTION
  WallClockReadGuardTests only runs in the full architecture suite, i.e. in CI after the push. This is the same
  check on staged .cs/.razor files, before they leave the machine. It reads the detector from
  WallClockReadDetector.txt and the allowance from WallClockReadBaseline.txt — the files the test reads — so the
  two cannot drift. A staged file may not gain reads above its baseline count and a new file may not start with one.

  Cheap by construction: one `git diff --cached -U0`, and only a file whose ADDED lines match the pattern is
  read in full. Exit 0 = clean, 2 = a file gained a read. Override: FLOWOS_HOOK_WALLCLOCK_OFF=1.
.PARAMETER RepoRoot
  Repository whose staged files are checked (default: this script's repository).
.PARAMETER Path
  Check these repo-relative files from the working tree instead of the staged diff (used by the agreement test).
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [string[]]$Path,
    # flowos-ops#2888: check the detector file's own `sample:` lines against its `scope` / `skip` mask and exit.
    [switch]$CheckMask
)

$ErrorActionPreference = 'Stop'

$architectureDir = Join-Path $RepoRoot 'tests/Architecture/FlowOS.Tests.Architecture'
$detectorLines = Get-Content -LiteralPath (Join-Path $architectureDir 'WallClockReadDetector.txt') |
    Where-Object { $_.Length -gt 0 -and -not $_.StartsWith('#') }
$pattern = [regex]::new(
    (($detectorLines | Where-Object { $_.StartsWith('pattern: ') } | Select-Object -First 1).Substring(9)),
    [System.Text.RegularExpressions.RegexOptions]::CultureInvariant)
$exempt = @($detectorLines | Where-Object { $_.StartsWith('exempt: ') } | ForEach-Object { $_.Substring(8) })
$scope = [regex]::new(
    (($detectorLines | Where-Object { $_.StartsWith('scope: ') } | Select-Object -First 1).Substring(7)),
    [System.Text.RegularExpressions.RegexOptions]::CultureInvariant)
$skips = @($detectorLines | Where-Object { $_.StartsWith('skip: ') } |
    ForEach-Object { [regex]::new($_.Substring(6), [System.Text.RegularExpressions.RegexOptions]::CultureInvariant) })

$baseline = @{}
Get-Content -LiteralPath (Join-Path $architectureDir 'WallClockReadBaseline.txt') |
    Where-Object { $_.Length -gt 0 -and -not $_.StartsWith('#') } |
    ForEach-Object { $parts = $_.Split("`t"); $baseline[$parts[0]] = [int]$parts[1] }

function Get-ReadCount([string]$Source) {
    $count = 0
    foreach ($line in $Source.Split("`n")) {
        if ($line.TrimStart().StartsWith('//', [StringComparison]::Ordinal)) { continue }
        $count += $pattern.Matches($line).Count
    }
    $count
}

# Which files count is the detector file's mask (`scope` / `skip`), read here, by WallClockReadGuardTests and by the
# author-time rule of flowos-edit-guard.py — one place, three engines (flowos-ops#2888).
function Test-InMask([string]$Relative) {
    $scope.IsMatch($Relative) -and -not (@($skips | Where-Object { $_.IsMatch($Relative) }).Count -gt 0)
}

function Test-Scanned([string]$Relative) {
    (Test-InMask $Relative) -and $exempt -notcontains $Relative
}

if ($CheckMask) {
    $wrong = foreach ($line in ($detectorLines | Where-Object { $_.StartsWith('sample: ') })) {
        $parts = $line.Substring(8).Split(' ')
        if ((Test-InMask $parts[0]) -ne ($parts[1] -eq 'in')) { "$($parts[0]) expected $($parts[1])" }
    }
    if ($wrong) { $wrong | ForEach-Object { Write-Host "[TIME-006] mask disagrees with its sample: $_" }; exit 2 }
    Write-Host 'wall-clock mask: every sample agrees.'
    exit 0
}

if ($Path) {
    $candidates = @($Path | Where-Object { Test-Scanned $_ })
    $readSource = { param($p) [IO.File]::ReadAllText((Join-Path $RepoRoot $p)) }
}
else {
    $diff = & git -C $RepoRoot diff --cached -U0 --diff-filter=ACMR -- '*.cs' '*.razor'
    if ($LASTEXITCODE -ne 0) { throw 'wall-clock-read-check: could not read the staged diff.' }
    $candidates = [System.Collections.Generic.List[string]]::new()
    $current = $null
    foreach ($line in $diff) {
        if ($line.StartsWith('+++ b/')) { $current = $line.Substring(6); continue }
        if ($line.StartsWith('+') -and $null -ne $current -and $pattern.IsMatch($line) -and
            (Test-Scanned $current) -and -not $candidates.Contains($current)) {
            $candidates.Add($current)
        }
    }
    $readSource = { param($p) (& git -C $RepoRoot show ":$p") -join "`n" }
}

$gained = foreach ($file in $candidates) {
    $count = Get-ReadCount (& $readSource $file)
    $allowed = if ($baseline.ContainsKey($file)) { $baseline[$file] } else { 0 }
    if ($count -gt $allowed) { "${file}: $allowed -> $count" }
}

if ($gained) {
    Write-Host ('[TIME-003] These files read DateTime/DateTimeOffset .UtcNow/.Now/.Today directly, more than the baseline allows ' +
        '(a test that does this passes today and fails when the clock moves — see epic #8540):')
    $gained | ForEach-Object { Write-Host "  $_" }
    Write-Host 'Remediation: inject TimeProvider (use FakeTimeProvider in a test) or StudioTime for studio-local time.'
    exit 2
}
exit 0
