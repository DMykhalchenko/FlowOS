# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  Builds the route registry: every @page route -> boards by state -> release flag -> help article -> «is a board needed».

.DESCRIPTION
  Owner 2026-11-17 (point 6 of the consistency list, #10623). One file, docs/ui/redesign/route-registry.md, joins what was spread over four places:
    - the page files           (@page directives under src/Web)
    - board-index.md           (route -> phone / desktop / state boards)
    - screen-map-exceptions.md (routes without a board BY DECISION, with the reason)
    - docs/help/articles       (the article whose `route:` is this route)
    - the page's own Release flags (ReleaseFlags.<Name> in the .razor)
  A route that has no board, no exception and no verdict of its own gets «ПОТРІБНА / вирішити» — the registry never fills a blank with a guess. Verdicts of the routes that are not named in board-index
  (the point's «17») live in docs/ui/redesign/route-registry-verdicts.tsv: route<TAB>verdict<TAB>reason.

  -Write  (default) rewrites docs/ui/redesign/route-registry.md.
  -Check  rebuilds in memory and compares to the committed file; exit 2 on any difference, so a new page that is not in the registry is a finding. Report mode unless -Strict.
#>
[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [switch]$Check,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
$outPath = Join-Path $Root 'docs/ui/redesign/route-registry.md'

function Get-Key([string]$route) {
    $r = $route.ToLowerInvariant().Trim()
    $r = ($r -split '\?')[0]
    $r = [regex]::Replace($r, '\{[^}]*\}', '{}')
    if ($r.Length -gt 1) { $r = $r.TrimEnd('/') }
    return $r
}

# pages: key -> route (first spelling), files, flags
$pages = @{}
# Pages live in both web projects: scanning the host alone silently dropped every page moved to FlowOS.Web.UI.
$webRoots = @('src/Web/FlowOS.Web', 'src/Web/FlowOS.Web.UI') | ForEach-Object { Join-Path $Root $_ }
foreach ($file in Get-ChildItem -LiteralPath $webRoots -Filter '*.razor' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' }) {
    $text = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
    $routes = [regex]::Matches($text, '(?m)^\s*@page\s+"(?<route>/[^"]*)"')
    if ($routes.Count -eq 0) { continue }
    $flags = [regex]::Matches($text, 'ReleaseFlags\.(?<n>[A-Za-z0-9]+)') | ForEach-Object { $_.Groups['n'].Value } | Sort-Object -Unique
    $rel = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\', '/')
    foreach ($m in $routes) {
        $route = $m.Groups['route'].Value
        $key = Get-Key $route
        if (-not $pages.ContainsKey($key)) { $pages[$key] = [pscustomobject]@{ Route = $route; Files = [System.Collections.Generic.List[string]]::new(); Flags = [System.Collections.Generic.HashSet[string]]::new() } }
        if (-not $pages[$key].Files.Contains($rel)) { $pages[$key].Files.Add($rel) }
        foreach ($f in $flags) { [void]$pages[$key].Flags.Add($f) }
    }
}

# board-index rows: route cell -> boards by state
# After Split('|') cells[0] is empty; the route cell is cells[1] and the phone / desktop / state boards are cells[2..4].
$index = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $Root 'docs/ui/redesign/board-index.md') -Encoding UTF8) {
    if (-not $line.StartsWith('| `/')) { continue }
    $cells = $line.Split('|')
    if ($cells.Count -lt 6) { continue }
    $names = @(2..4 | ForEach-Object { , @([regex]::Matches($cells[$_], '\[`(?<b>[^`]+)`\]') | ForEach-Object { $_.Groups['b'].Value }) })
    $noBoard = $cells[2] -match 'нет доски'
    $note = ($cells[2] -replace '\s+', ' ').Trim()
    if ($note.Length -gt 110) { $note = $note.Substring(0, 110).TrimEnd() + '…' }
    foreach ($m in [regex]::Matches($cells[1], '`(?<r>[^`]*)`')) {
        foreach ($r in ($m.Groups['r'].Value -split ',\s*')) {
            if (-not $r.StartsWith('/')) { continue }
            $index[(Get-Key $r)] = [pscustomobject]@{ Phone = $names[0]; Desk = $names[1]; States = $names[2]; NoBoard = $noBoard; Note = $note }
        }
    }
}

# screen map: route -> board ids (two-column rows «| /route | W10-01, W10-02 |»)
$screenMap = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $Root 'docs/ui/redesign/flowos-screen-map-2026-10-13.md') -Encoding UTF8) {
    if ($line -match '^\|\s*(?<r>/[^|\s]*)\s*\|\s*(?<ids>[^|]+?)\s*\|\s*$') { $screenMap[(Get-Key $Matches['r'])] = $Matches['ids'] }
}

# exceptions: route -> reason, decision
$exceptions = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $Root 'docs/ui/redesign/screen-map-exceptions.md') -Encoding UTF8) {
    if ($line -notmatch '^\|\s*(?<r>/[^|\s]*)\s*\|(?<why>[^|]*)\|(?<dec>[^|]*)\|') { continue }
    $exceptions[(Get-Key $Matches['r'])] = [pscustomobject]@{ Why = $Matches['why'].Trim(); Decision = $Matches['dec'].Trim() }
}

# verdicts of the routes not named in board-index
$verdicts = @{}
$verdictFile = Join-Path $Root 'docs/ui/redesign/route-registry-verdicts.tsv'
if (Test-Path -LiteralPath $verdictFile) {
    foreach ($line in Get-Content -LiteralPath $verdictFile -Encoding UTF8) {
        if ($line.StartsWith('#') -or [string]::IsNullOrWhiteSpace($line)) { continue }
        $p = $line.Split("`t")
        if ($p.Count -ge 3) { $verdicts[(Get-Key $p[0])] = [pscustomobject]@{ Verdict = $p[1].Trim(); Why = $p[2].Trim() } }
    }
}

# sunset dates: route -> «not before <date> (reason)». Hand-edited input: docs/ui/redesign/route-registry-sunset.tsv (route<TAB>date<TAB>reason).
$sunset = @{}
$sunsetFile = Join-Path $Root 'docs/ui/redesign/route-registry-sunset.tsv'
if (Test-Path -LiteralPath $sunsetFile) {
    foreach ($line in Get-Content -LiteralPath $sunsetFile -Encoding UTF8) {
        if ($line.StartsWith('#') -or [string]::IsNullOrWhiteSpace($line)) { continue }
        $p = $line.Split("`t")
        if ($p.Count -ge 3) { $sunset[(Get-Key $p[0])] = "не раньше $($p[1].Trim()): $($p[2].Trim())" }
    }
}

# conformance: route -> «what the live screen draws against its board» (#10655). Hand-edited input: docs/ui/redesign/route-registry-conformance.tsv (route<TAB>state<TAB>note); a route with no row reads «не проверено».
$conformance = @{}
$conformanceFile = Join-Path $Root 'docs/ui/redesign/route-registry-conformance.tsv'
if (Test-Path -LiteralPath $conformanceFile) {
    foreach ($line in Get-Content -LiteralPath $conformanceFile -Encoding UTF8) {
        if ($line.StartsWith('#') -or [string]::IsNullOrWhiteSpace($line)) { continue }
        $p = $line.Split("`t")
        if ($p.Count -ge 3) { $conformance[(Get-Key $p[0])] = "$($p[1].Trim()): $($p[2].Trim())" }
    }
}

# help articles: route -> slug
$help = @{}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'docs/help/articles') -Filter '*.md' -File) {
    $head = (Get-Content -LiteralPath $file.FullName -Encoding UTF8 -TotalCount 12) -join "`n"
    if ($head -match '(?m)^slug:\s*(?<s>\S+)' ) { $slug = $Matches['s'] } else { continue }
    if ($head -match '(?m)^route:\s*(?<r>/\S*)') { $help[(Get-Key $Matches['r'])] = $slug }
}

function Format-Boards($b) { if ($b.Count -eq 0) { '—' } else { ($b | ForEach-Object { "``$_``" }) -join ', ' } }

$rows = foreach ($key in ($pages.Keys | Sort-Object)) {
    $p = $pages[$key]
    $board = if ($index.ContainsKey($key)) {
        $i = $index[$key]
        if ($i.NoBoard -and $i.Phone.Count -eq 0) { 'нет доски в индексе' } else { 'есть' }
    } else { 'нет в индексе' }
    $phone = '—'; $desk = '—'; $states = '—'
    if ($index.ContainsKey($key)) { $phone = Format-Boards $index[$key].Phone; $desk = Format-Boards $index[$key].Desk; $states = Format-Boards $index[$key].States }
    $need = if ($verdicts.ContainsKey($key)) { "$($verdicts[$key].Verdict): $($verdicts[$key].Why)" }
            elseif ($exceptions.ContainsKey($key)) { "нет, по решению: $($exceptions[$key].Why) ($($exceptions[$key].Decision))" }
            elseif ($index.ContainsKey($key) -and ($index[$key].Phone.Count + $index[$key].Desk.Count + $index[$key].States.Count) -gt 0) { 'нет, доска есть' }
            elseif ($index.ContainsKey($key)) { "нет, по индексу: $($index[$key].Note)" }
            elseif ($screenMap.ContainsKey($key)) { "доска в карте экранов: $($screenMap[$key])" }
            else { 'ПОТРІБНА / вирішити' }
    $flagText = if ($p.Flags.Count -eq 0) { '—' } else { (($p.Flags | Sort-Object) | ForEach-Object { "``$_``" }) -join ', ' }
    $helpText = if ($help.ContainsKey($key)) { "``$($help[$key])``" } else { '—' }
    $file = $p.Files[0] -replace '^src/Web/FlowOS\.Web(\.UI)?/Components/Pages/', ''
    $sun = if ($sunset.ContainsKey($key)) { $sunset[$key] } else { '—' }
    $conf = if ($conformance.ContainsKey($key)) { $conformance[$key] } else { 'не проверено' }
    "| ``$($p.Route)`` | $phone | $desk | $states | $flagText | $helpText | $need | $sun | $conf | ``$file`` |"
}

$lines = @(
    '# Реестр маршрутов',
    '',
    'Trace ID: TRC-UI-ROUTE-REGISTRY-001 · #10623 · владелец 2026-11-17 (пункт 6). **Файл сгенерирован** `pwsh scripts/tooling/route-registry.ps1`; руками правится только `route-registry-verdicts.tsv` (вердикты маршрутов, которых нет в board-index).',
    '',
    "Маршрутов: **$($pages.Count)**. Колонки: маршрут · доски телефона · десктопа · состояний (из [`board-index.md`](board-index.md)) · release-флаги страницы (``ReleaseFlags.*`` в .razor) · статья справки (`route:` в `docs/help/articles`) · нужна ли доска · срок снятия редиректа (`route-registry-sunset.tsv`) · соответствие живого экрана доске (`route-registry-conformance.tsv`, #10655; «не проверено», пока нет строки) · файл страницы.",
    '',
    '`ПОТРІБНА / вирішити` — у маршрута нет ни доски, ни исключения, ни вердикта: пустое место не заполняется догадкой.',
    '',
    "Флаги — только те, что названы в самом `.razor` страницы (`ReleaseFlags.*`); флаг внутри общего компонента страницы здесь не виден. Справка — по `route:` статьи: сейчас статей **$($help.Count)** из **$($pages.Count)** маршрутов (см. #10626).",
    '',
    '| Маршрут | Телефон | Десктоп | Состояния | Флаги | Справка | Доска нужна? | Снятие | Соответствие | Страница |',
    '|---|---|---|---|---|---|---|---|---|---|'
) + @($rows) + @('')

$text = ($lines -join "`n")
if ($Check) {
    $current = if (Test-Path -LiteralPath $outPath) { (Get-Content -LiteralPath $outPath -Raw -Encoding UTF8).TrimEnd("`n") } else { '' }
    if ($current -ne $text.TrimEnd("`n")) {
        Write-Host 'route-registry: docs/ui/redesign/route-registry.md is out of date — run pwsh scripts/tooling/route-registry.ps1'
        if ($Strict) { exit 2 }
        exit 0
    }
    Write-Host "route-registry: up to date ($($pages.Count) routes)"
    exit 0
}

[IO.File]::WriteAllText($outPath, $text, [Text.UTF8Encoding]::new($false))
Write-Host "route-registry: wrote $outPath ($($pages.Count) routes)"
