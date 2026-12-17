# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
    Recomputes the UI coupling inventory of docs/architecture/ui-rcl-inventory.md (net11 task 1.1, #11825).

.DESCRIPTION
    Counts what the Razor UI of src/Web/FlowOS.Web is injected with and which JavaScript it touches, and
    prints the tables as Markdown. Text scan only (git grep): nothing is compiled, so a type that is
    injected through a base class or a constructor of a non-razor class is not seen (stated in the document).

    -Out <file>  writes the generated block between the markers of that file instead of printing it.
#>
[CmdletBinding()]
param([string]$Out)

$ErrorActionPreference = 'Stop'
Set-Location (git rev-parse --show-toplevel)
$web = 'src/Web/FlowOS.Web'

# Types that tie a component to the host process, not to the UI. Named, so a reader can dispute a line.
$platform = @(
    'IJSRuntime', 'IJSObjectReference', 'IPublicOrigin', 'IHttpContextAccessor', 'IDataProtectionProvider',
    'IAuthenticationSchemeProvider', 'IConfiguration', 'IHostEnvironment', 'IWebHostEnvironment',
    'PublicBookingCircuitClientIp', 'IServiceProvider', 'IServiceScopeFactory', 'AuthenticationStateProvider',
    'UserManager', 'IOptions', 'IOptionsMonitor', 'IOptionsSnapshot', 'IMemoryCache', 'IDistributedCache')
# Neutral framework types a Razor class library already has (Microsoft.AspNetCore.Components / Extensions).
$neutral = @('IStringLocalizer', 'NavigationManager', 'ILogger', 'ILoggerFactory', 'TimeProvider', 'IStringLocalizerFactory')

function Short([string]$t) {
    $t = $t -replace '\?$', ''
    $t = $t -replace '<.*$', ''
    ($t -split '\.')[-1]
}

# --- 1. injected types ---------------------------------------------------------------------------
$injects = @{}
$injectFiles = @{}
foreach ($line in (git grep -nE '@inject +[A-Za-z0-9_<>.,? ]+ +[A-Za-z0-9_]+\s*$' -- "$web/*.razor")) {
    if ($line -notmatch '^(?<f>[^:]+):\d+:\s*@inject\s+(?<t>\S+(?:<[^>]*>)?)\s+\S+\s*$') { continue }
    $t = Short $Matches.t
    $injects[$t] = 1 + [int]$injects[$t]
    if (-not $injectFiles.ContainsKey($t)) { $injectFiles[$t] = [System.Collections.Generic.HashSet[string]]::new() }
    [void]$injectFiles[$t].Add($Matches.f)
}
foreach ($line in (git grep -nA1 -E '^\s*\[Inject\]' -- "$web/*.razor" "$web/*.razor.cs" "$web/*.cs")) {
    if ($line -notmatch '(?:public|private|protected|internal)\s+(?:required\s+)?(?<t>[A-Za-z0-9_<>.,?]+)\s+\w+\s*\{') { continue }
    $t = Short $Matches.t
    $injects[$t] = 1 + [int]$injects[$t]
}

# One scan of every type declaration under src/: name -> the places that declare it.
$index = @{}
foreach ($line in (git grep -nE '\b(interface|class|record|struct|enum)\s+[A-Z][A-Za-z0-9_]*' -- 'src/*.cs')) {
    if ($line -notmatch '^(?<f>[^:]+):\d+:.*?\b(?:interface|class|record|struct|enum)\s+(?<n>[A-Z][A-Za-z0-9_]*)') { continue }
    if (-not $index.ContainsKey($Matches.n)) { $index[$Matches.n] = [System.Collections.Generic.HashSet[string]]::new() }
    [void]$index[$Matches.n].Add($Matches.f)
}
function Origin([string]$path) {
    if ($path -like 'src/Modules/*') { return 'module:' + ($path -split '/')[2] }
    if ($path -like 'src/BuildingBlocks/*') { return 'buildingblocks' }
    if ($path -like 'src/Web/*') { return 'web' }
    'other'
}
function DeclaredIn([string]$t) {
    if (-not $index.ContainsKey($t)) { return 'framework' }
    $o = @($index[$t] | ForEach-Object { Origin $_ } | Sort-Object -Unique)
    if ($o.Count -gt 1 -and ($o -contains 'web')) { return 'web' }
    $o -join '+'
}

$rows = foreach ($t in ($injects.Keys | Sort-Object)) {
    $where = DeclaredIn $t
    $kind =
    if ($t -match '^I[A-Za-z0-9]+Client$' -or $where -like 'module:*') { 'c-data' }
    elseif ($platform -contains $t) { 'b-platform' }
    elseif ($neutral -contains $t) { 'a-neutral' }
    elseif ($where -eq 'buildingblocks') { 'c-data' }
    elseif ($where -eq 'web') { 'a-ui' }
    else { 'b-platform' }
    [pscustomobject]@{ Type = $t; Count = $injects[$t]; Where = $where; Kind = $kind }
}

# --- 2. the I*Client interfaces: which module types their file mentions ----------------------------
function InterfaceBody([string]$text, [string]$name) {
    $m = [regex]::Match($text, "\binterface\s+$name\b[^{]*\{")
    if (-not $m.Success) { return '' }
    $depth = 1; $i = $m.Index + $m.Length
    while ($i -lt $text.Length -and $depth -gt 0) {
        if ($text[$i] -eq '{') { $depth++ } elseif ($text[$i] -eq '}') { $depth-- }
        $i++
    }
    $text.Substring($m.Index, $i - $m.Index)
}

$clientRows = foreach ($f in (git grep -lE '\binterface\s+I[A-Za-z0-9]+Client\b' -- "$web/*.cs")) {
    $text = Get-Content -Raw $f
    foreach ($nm in [regex]::Matches($text, '\binterface\s+(I[A-Za-z0-9]+Client)\b')) {
        $name = $nm.Groups[1].Value
        $body = InterfaceBody $text $name
        $ids = [regex]::Matches($body, '\b[A-Z][A-Za-z0-9_]*\b') | ForEach-Object Value | Sort-Object -Unique
        $mods = [System.Collections.Generic.SortedSet[string]]::new()
        $bb = 0
        foreach ($id in $ids) {
            if ($id -eq $name -or -not $index.ContainsKey($id)) { continue }
            $origins = @($index[$id] | ForEach-Object { Origin $_ } | Sort-Object -Unique)
            if ($origins -contains 'web') { continue }
            foreach ($o in $origins) { if ($o -like 'module:*') { [void]$mods.Add($o.Substring(7)) } elseif ($o -eq 'buildingblocks') { $bb++ } }
        }
        [pscustomobject]@{ Client = $name; File = $f.Substring($web.Length + 1); Injected = [int]$injects[$name]; Modules = ($mods -join ', '); ModuleCount = $mods.Count; BuildingBlocks = $bb }
    }
}

# --- 3. JavaScript ---------------------------------------------------------------------------------
$jsUsers = git grep -lE 'IJSRuntime|IJSObjectReference|OptionalJsModule|JSRuntime' -- "$web/*.razor" "$web/*.cs"
$razorJs = @($jsUsers | Where-Object { $_ -like '*.razor' -or $_ -like '*.razor.cs' }).Count
$csJs = @($jsUsers | Where-Object { $_ -notlike '*.razor' -and $_ -notlike '*.razor.cs' }).Count
$jsFiles = @(git ls-files "$web/wwwroot/js" | Where-Object { $_ -like '*.js' })
$scriptTag = @(); $moduleImport = @(); $fromJs = @(); $unreferenced = @()
foreach ($f in $jsFiles) {
    $n = [IO.Path]::GetFileName($f)
    git grep -qE "src=`"(/)?js/$([regex]::Escape($n))" -- "$web/*.razor" "$web/*.cs"
    if ($LASTEXITCODE -eq 0) { $scriptTag += $n; continue }
    $bare = [IO.Path]::GetFileNameWithoutExtension($n)
    git grep -qE "js/$([regex]::Escape($n))|ImportAsync\([^)]*`"$([regex]::Escape($bare))`"" -- "$web/*.razor" "$web/*.cs"
    if ($LASTEXITCODE -eq 0) { $moduleImport += $n; continue }
    git grep -qE "const\s+string\s+\w*Module\w*\s*=\s*`"$([regex]::Escape($bare))`"" -- "$web/*.razor" "$web/*.cs"
    if ($LASTEXITCODE -eq 0) { $moduleImport += $n; continue }
    git grep -qE "(from|import)\s*\(?\s*['`"]\./$([regex]::Escape($n))" -- "$web/wwwroot/js"
    if ($LASTEXITCODE -eq 0) { $fromJs += $n } else { $unreferenced += $n }
}

# --- output ----------------------------------------------------------------------------------------
$sb = [System.Text.StringBuilder]::new()
function Line([string]$s = '') { [void]$sb.AppendLine($s) }

Line '### Summary (generated)'
Line
Line '| Measure | Count |'
Line '|---|---|'
Line "| Distinct injected types (``@inject`` and ``[Inject]`` in ``src/Web/FlowOS.Web``) | $(@($rows).Count) |"
Line "| Injections in total | $(($rows | Measure-Object Count -Sum).Sum) |"
foreach ($g in ($rows | Group-Object Kind | Sort-Object Name)) {
    $label = @{ 'a-neutral' = 'a · framework-neutral (Razor class library has them)'; 'a-ui' = 'a · UI service declared in Web'; 'b-platform' = 'b · platform / host'; 'c-data' = 'c · data (`I*Client` or a module / shared-kernel type)' }[$g.Name]
    Line "| $label | $($g.Count) types, $(($g.Group | Measure-Object Count -Sum).Sum) injections |"
}
Line "| ``I*Client`` interfaces declared in Web | $(@($clientRows).Count) |"
Line "| ``I*Client`` injected at least once | $(@($clientRows | Where-Object Injected -gt 0).Count) |"
Line "| ``I*Client`` whose interface body names a module type | $(@($clientRows | Where-Object ModuleCount -gt 0).Count) |"
Line "| ``I*Client`` whose interface body names only Web and shared-kernel types | $(@($clientRows | Where-Object { $_.ModuleCount -eq 0 -and $_.BuildingBlocks -gt 0 }).Count) |"
Line "| ``I*Client`` whose interface body names neither | $(@($clientRows | Where-Object { $_.ModuleCount -eq 0 -and $_.BuildingBlocks -eq 0 }).Count) |"
Line "| Modules named by at least one client interface | $(@($clientRows | ForEach-Object { $_.Modules -split ', ' } | Where-Object { $_ } | Sort-Object -Unique).Count) |"
Line "| Files using the JS runtime: razor / other C# | $razorJs / $csJs |"
Line "| ``wwwroot/js/*.js`` files | $($jsFiles.Count) |"
Line "| … loaded by a ``<script src>`` in a razor file (host shell, not the component) | $($scriptTag.Count) |"
Line "| … imported as a module by C# (``js/<name>`` or ``OptionalJsModule.ImportAsync`` with the bare name, no script tag) | $($moduleImport.Count) |"
Line "| … imported only by another JS file | $($fromJs.Count) |"
Line "| … named nowhere in razor, C# or JS (``$($unreferenced -join ', ')``) | $($unreferenced.Count) |"
Line

foreach ($k in 'a-neutral', 'a-ui', 'b-platform') {
    Line "### $k (generated)"
    Line
    Line '| Type | Injections | Declared in |'
    Line '|---|---|---|'
    foreach ($r in ($rows | Where-Object Kind -eq $k | Sort-Object Count -Descending)) { Line "| ``$($r.Type)`` | $($r.Count) | $($r.Where) |" }
    Line
}

Line '### c-data: types that are not `I*Client` (generated)'
Line
Line '| Type | Injections | Declared in |'
Line '|---|---|---|'
foreach ($r in ($rows | Where-Object { $_.Kind -eq 'c-data' -and $_.Type -notmatch '^I[A-Za-z0-9]+Client$' } | Sort-Object Count -Descending)) { Line "| ``$($r.Type)`` | $($r.Count) | $($r.Where) |" }
Line

Line '### c-data: modules named in `I*Client` signatures (generated)'
Line
Line '| Module | Clients naming it |'
Line '|---|---|'
$perModule = @{}
foreach ($r in $clientRows) { foreach ($m in ($r.Modules -split ', ' | Where-Object { $_ })) { $perModule[$m] = 1 + [int]$perModule[$m] } }
foreach ($e in ($perModule.GetEnumerator() | Sort-Object Value -Descending)) { Line "| $($e.Key) | $($e.Value) |" }
Line

Line '### c-data: the `I*Client` interfaces (generated)'
Line
Line '| Client | File | Injected | Module types in its signatures | Shared-kernel types |'
Line '|---|---|---|---|---|'
foreach ($r in ($clientRows | Sort-Object File, Client)) {
    $m = if ($r.ModuleCount -eq 0) { '—' } else { $r.Modules }
    Line "| ``$($r.Client)`` | $($r.File) | $($r.Injected) | $m | $($r.BuildingBlocks) |"
}
Line

$text = $sb.ToString()
if (-not $Out) { $text; return }

$begin = '<!-- ui-rcl-inventory:begin -->'
$end = '<!-- ui-rcl-inventory:end -->'
$doc = Get-Content -Raw $Out
$pattern = "(?s)$([regex]::Escape($begin)).*?$([regex]::Escape($end))"
if ($doc -notmatch $pattern) { throw "$Out has no $begin ... $end block" }
$new = [regex]::Replace($doc, $pattern, { param($m) "$begin`n$text$end" })
[IO.File]::WriteAllText((Resolve-Path $Out), $new)
Write-Host "wrote $Out"
