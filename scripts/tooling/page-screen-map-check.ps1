# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  Reports every @page route that is neither in the screen map nor in the exceptions list.

.DESCRIPTION
  D44-A3 (5) / DEC-345: a page with @page must appear in
  docs/ui/redesign/flowos-screen-map-2026-10-13.md, or in the list of routes that have no
  board by decision (docs/ui/redesign/screen-map-exceptions.md, one route per row with the
  reason and the DEC). Route parameters are compared by position, not by name ({SlotId} == {id}).
  The comparison is exact: no wildcard or prefix covers a route, so a new page cannot hide behind
  a neighbour's entry (#7646).

  Report mode: exits 0 unless -Strict is given, so it does not gate CI yet.
#>
[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [string]$Map = 'docs/ui/redesign/flowos-screen-map-2026-10-13.md',
    [string]$Exceptions = 'docs/ui/redesign/screen-map-exceptions.md',
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'

function Get-NormalisedRoute([string]$route) {
    $r = $route.ToLowerInvariant().Trim()
    $r = [regex]::Replace($r, '\{[^}]*\}', '{}')
    if ($r.Length -gt 1) { $r = $r.TrimEnd('/') }
    return $r
}

# Route-shaped tokens in a markdown file, normalised.
function Get-RouteToken([string]$path) {
    $text = Get-Content -LiteralPath $path -Raw -Encoding UTF8
    $exact = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in [regex]::Matches($text, '(?<![\w/])/[A-Za-z0-9_\-./{}]*')) {
        $t = $m.Value
        [void]$exact.Add((Get-NormalisedRoute $t.TrimEnd('.')))
    }
    return $exact
}

$pages = Get-ChildItem -Path (Join-Path $Root 'src/Web') -Recurse -Filter *.razor -File |
    Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' } |
    ForEach-Object {
        $file = $_
        Select-String -LiteralPath $file.FullName -Pattern '^@page\s+"([^"]+)"' |
            ForEach-Object { [pscustomobject]@{ Route = $_.Matches[0].Groups[1].Value; File = $file.FullName.Substring($Root.Length + 1).Replace('\', '/') } }
    }

$mapTokens = Get-RouteToken (Join-Path $Root $Map)
$exceptionsPath = Join-Path $Root $Exceptions
$exc = if (Test-Path -LiteralPath $exceptionsPath) { Get-RouteToken $exceptionsPath } else { New-Object 'System.Collections.Generic.HashSet[string]' }

function Test-Covered([string]$route, $set) { return $set.Contains($route) }

$missing = @()
foreach ($p in $pages) {
    $n = Get-NormalisedRoute $p.Route
    if (-not (Test-Covered $n $mapTokens) -and -not (Test-Covered $n $exc)) { $missing += $p }
}

"@page directives:        $($pages.Count)"
"not in map/exceptions:   $($missing.Count)"
$missing | Sort-Object Route | ForEach-Object { "  {0,-60} {1}" -f $_.Route, $_.File }

if ($Strict -and $missing.Count -gt 0) { exit 2 }
exit 0
