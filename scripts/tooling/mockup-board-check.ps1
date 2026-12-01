# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  A row of docs/ui/redesign/board-index.md changed between «нет доски» and a board: name the mockup that has to change with it (flowos-ops#3128).

.DESCRIPTION
  MockupBoardGuardTests (tests/Architecture) holds every docs/ui/**/mockup*.html to its row: a mockup opens with `<!-- Board: canvas/X.html -->`, or with `<!-- No board: … -->` AND its spec is a
  «нет доски» row of the index. Flipping a row without its mockup turned main red on 2026-11-24 (#11407 gave components/Gallery its boards, the mockup still said «No board», fixed in #11409), and nothing at
  author time said a mockup depends on the row.

  This reads the change to board-index.md (-Staged: the staged diff; otherwise the diff against -Base, default origin/main), finds the rows whose «нет доски» marker appeared or disappeared, and for each names
  docs/ui/<dir>/mockup*.html with what its first line says now and what the row now needs. A row with no mockup is said to have none. Report mode: exit 0 unless -Strict (then 2 when a mockup disagrees with its row;
  1 on a tool error), the same contract as help-check.ps1.
#>
[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [string]$Base = 'origin/main',
    [switch]$Staged,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
$index = 'docs/ui/redesign/board-index.md'

$gitArgs = if ($Staged) { @('diff', '--cached', '-U0', '--', $index) } else { @('diff', '-U0', "$Base...HEAD", '--', $index) }
$diff = & git -C $Root @gitArgs 2>$null
if ($LASTEXITCODE -ne 0) { Write-Host "mockup-board-check: could not read the diff of $index (git exit $LASTEXITCODE) — nothing checked." -ForegroundColor DarkGray; if ($Strict) { exit 1 } else { exit 0 } }

# dir -> does the marker appear on the removed side / the added side of a changed row
$removed = @{}
$added = @{}
foreach ($line in @($diff)) {
    if ($line -match '^(?<sign>[-+])(?!\1\1)' -and $line -match '\]\(\.\./(?<dir>[^)]+)/spec\.md\)') {
        $dir = $Matches['dir']
        $hasMarker = $line.Contains('**нет доски**')
        if ($line[0] -eq '-') { $removed[$dir] = $hasMarker } else { $added[$dir] = $hasMarker }
    }
}

$findings = 0
foreach ($dir in (@($removed.Keys) + @($added.Keys) | Sort-Object -Unique)) {
    $was = $removed.ContainsKey($dir) -and $removed[$dir]
    $is = $added.ContainsKey($dir) -and $added[$dir]
    if ($was -eq $is) { continue }
    $needsBoard = $was -and -not $is
    $mockups = @(Get-ChildItem -LiteralPath (Join-Path $Root "docs/ui/$dir") -Filter '*mockup*.html' -File -ErrorAction SilentlyContinue)
    if ($mockups.Count -eq 0) {
        Write-Host "mockup-board-check: docs/ui/$dir — the row changed state and the component has no mockup, nothing to change." -ForegroundColor DarkGray
        continue
    }
    foreach ($mockup in $mockups) {
        $first = (Get-Content -LiteralPath $mockup.FullName -Encoding UTF8 | Where-Object { $_.Trim().Length -gt 0 } | Select-Object -First 1)
        $rel = "docs/ui/$dir/$($mockup.Name)"
        $opensBoard = $first -match '^\s*<!--\s*Board:\s*canvas/[A-Za-z0-9]+\.html'
        $opensNoBoard = $first -match '^\s*<!--\s*No board:\s*\S'
        if ($needsBoard -and $opensBoard) { continue }
        if (-not $needsBoard -and $opensNoBoard) { continue }
        $findings++
        if ($needsBoard) {
            Write-Host "mockup-board-check: $rel — the row of docs/ui/$dir/spec.md is no longer «нет доски», but the mockup still opens «No board». Change its first line to <!-- Board: canvas/<Board>.html --> (or delete the mockup): MockupBoardGuardTests fails on it otherwise (#3128)." -ForegroundColor Yellow
        }
        else {
            Write-Host "mockup-board-check: $rel — the row of docs/ui/$dir/spec.md is now «нет доски», but the mockup does not open `<!-- No board: <reason> -->`. Change its first line to say why there is no board: MockupBoardGuardTests fails on it otherwise (#3128)." -ForegroundColor Yellow
        }
    }
}

if ($Strict -and $findings -gt 0) { exit 2 }
exit 0
