# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  Reproducible counts for the E0 triage (FlowOS D44-R2 / E0): architecture guards that read markup as
  text, unused resx keys, unused CSS classes. Prints the numbers with their definitions and writes the
  per-item lists to -OutDir.

.DESCRIPTION
  One script, so that two people counting "the same thing" get the same number or can name the
  definition that differs.

  GUARDS  Files tests/Architecture/**/Web/*.cs that call a file-read API AND mention markup.
          strict = the text mentions `.razor` or `.css`; wide = also `wwwroot`, `.js`, `.cshtml`.
  RESX    A key is UNUSED when `"Key"` (with the quotes) occurs in no .razor/.cs/.js/.html/.cshtml/.json
          under src/Web. exact    = no dynamic prefix (`$"Prefix.{x}"`, `"Prefix." + x`) starts the key
                                  and the file is not ValidationMessages (found by the framework by name).
          probable = a dynamic prefix starts the key, or the file is ValidationMessages.
  CSS     Class names are collected from `.razor.css` (scoped) and `wwwroot/css/*.css` (global).
          A name is searched as a whole identifier token in every .razor/.cs/.js/.html/.cshtml.
          distinct: a scoped or global name that occurs in no code file at all.
              exact    = and no dynamic prefix (`name-@x`, `name-{x}`) starts with it
              probable = a dynamic prefix does
          own-file (scoped only): defined in X.razor.css but absent from X.razor / X.razor.cs.
              It also counts names a component borrows from a sibling or reaches with ::deep, so it is
              an upper bound and every entry is probable at best.

  Words: exact = "tochno", probable = "veroyatno" in the triage tables (owner's terms).
  Report only: nothing is changed or deleted.
#>
[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [string]$OutDir = (Join-Path $PSScriptRoot '..' '..' '.tmp' 'e0-triage'),
    [ValidateSet('all', 'guards', 'resx', 'css')][string]$Section = 'all'
)

$ErrorActionPreference = 'Stop'
$web = Join-Path $Root 'src/Web/FlowOS.Web'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Get-WebFile {
    Get-ChildItem -Path $web -Recurse -File |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin|lib)[\\/]' -and $_.FullName -notmatch '[\\/]wwwroot[\\/]lib[\\/]' }
}

function Get-RelativePath([string]$p) { $p.Substring($Root.Length + 1).Replace('\', '/') }

$codeExt = '\.(razor|cs|js|html|cshtml)$'
$files = @(Get-WebFile)
$code = @($files | Where-Object { $_.Name -match $codeExt })
$allText = [System.Text.StringBuilder]::new()
foreach ($f in $code) { [void]$allText.AppendLine([System.IO.File]::ReadAllText($f.FullName)) }
$all = $allText.ToString()

# Dynamic fragments: `class="foo-@x"`, `$"foo-{x}"`, `"Foo." + x`, `$"Foo.{x}"`.
$dynClass = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($all, '(?<![A-Za-z0-9_-])([a-z][a-z0-9-]*-)(?:@|\{)')) { [void]$dynClass.Add($m.Groups[1].Value) }
$dynKey = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($all, '\$"([A-Za-z0-9_.\-]+\.)\{')) { [void]$dynKey.Add($m.Groups[1].Value) }
foreach ($m in [regex]::Matches($all, '"([A-Za-z0-9_]+\.)"\s*\+')) { [void]$dynKey.Add($m.Groups[1].Value) }

$summary = New-Object System.Collections.Generic.List[string]
function Add-Line([string]$s) { $summary.Add($s); Write-Output $s }

if ($Section -in 'all', 'guards') {
    $readApi = 'ReadAllText|ReadAllLines|File\.Read|EnumerateFiles|ReadLines|ReadAllBytes|File\.Open|StreamReader'
    $webGuards = Get-ChildItem -Path (Join-Path $Root 'tests/Architecture') -Recurse -Filter *.cs -File |
        Where-Object { $_.FullName -match '[\\/]Web[\\/][^\\/]+\.cs$' -and $_.FullName -notmatch '[\\/](obj|bin)[\\/]' }
    $strict = @(); $wide = @()
    foreach ($g in $webGuards) {
        $t = [System.IO.File]::ReadAllText($g.FullName)
        if ($t -cnotmatch $readApi) { continue }
        if ($t -cmatch '\.razor|\.css') { $strict += $g }
        if ($t -cmatch '\.razor|\.css|wwwroot|\.js\b|\.cshtml') { $wide += $g }
    }
    Add-Line "GUARDS  Web guard files: $($webGuards.Count)   read markup as text - strict: $($strict.Count)   wide: $($wide.Count)"
    ($wide | ForEach-Object { Get-RelativePath $_.FullName } | Sort-Object) | Set-Content (Join-Path $OutDir 'guards.txt')
}

if ($Section -in 'all', 'resx') {
    $resx = Get-ChildItem -Path (Join-Path $web 'Resources') -Recurse -Filter *.resx -File
    foreach ($r in $resx) {
        $xml = [xml][System.IO.File]::ReadAllText($r.FullName)
        $keys = @($xml.root.data | ForEach-Object { $_.name })
        $frameworkResolved = $r.Name -like 'ValidationMessages*'
        $unused = @()
        foreach ($k in $keys) {
            if ($all.Contains('"' + $k + '"')) { continue }
            $dyn = $frameworkResolved -or ($dynKey | Where-Object { $k.StartsWith($_, [StringComparison]::Ordinal) } | Select-Object -First 1)
            $unused += [pscustomobject]@{ Key = $k; Confidence = $(if ($dyn) { 'probable' } else { 'exact' }) }
        }
        $sure = @($unused | Where-Object Confidence -eq 'exact').Count
        Add-Line ("RESX    {0,-28} keys: {1,5}   unused: {2,4}   exact: {3,4}   probable: {4,4}" -f $r.Name, $keys.Count, $unused.Count, $sure, ($unused.Count - $sure))
        $unused | ForEach-Object { "$($r.Name)`t$($_.Key)`t$($_.Confidence)" } | Set-Content (Join-Path $OutDir ("resx-" + $r.Name + '.tsv'))
    }
}

if ($Section -in 'all', 'css') {
    $tokenSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in [regex]::Matches($all, '[A-Za-z_][A-Za-z0-9_-]*')) { [void]$tokenSet.Add($m.Value) }
    $comment = [regex]'(?s)/\*.*?\*/'
    $selector = [regex]'([^{}]+)\{'
    $cls = [regex]'\.(-?[_a-zA-Z][_a-zA-Z0-9-]*)'
    function Get-CssClass([string]$path) {
        $css = $comment.Replace([System.IO.File]::ReadAllText($path), '')
        $css = [regex]::Replace($css, 'url\([^)]*\)', '')
        $out = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($s in $selector.Matches($css)) {
            foreach ($c in $cls.Matches($s.Groups[1].Value)) {
                if ($c.Groups[1].Value -notmatch '^\d+$') { [void]$out.Add($c.Groups[1].Value) }
            }
        }
        return , $out
    }
    function Get-Confidence([string]$name) {
        if ($dynClass | Where-Object { $name.StartsWith($_, [StringComparison]::Ordinal) } | Select-Object -First 1) { 'probable' } else { 'exact' }
    }

    $scopedFiles = @($files | Where-Object { $_.Name -like '*.razor.css' })
    $globalFiles = @($files | Where-Object { $_.Name -like '*.css' -and $_.Name -notlike '*.razor.css' -and $_.DirectoryName -like '*wwwroot*' })

    $scopedDistinct = New-Object 'System.Collections.Generic.HashSet[string]'
    $ownMiss = New-Object System.Collections.Generic.List[string]
    foreach ($f in $scopedFiles) {
        $c = Get-CssClass $f.FullName
        $own = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($p in @($f.FullName.Substring(0, $f.FullName.Length - 4), ($f.FullName.Substring(0, $f.FullName.Length - 4) + '.cs'))) {
            if (Test-Path -LiteralPath $p) { foreach ($m in [regex]::Matches([System.IO.File]::ReadAllText($p), '[A-Za-z_][A-Za-z0-9_-]*')) { [void]$own.Add($m.Value) } }
        }
        foreach ($n in $c) {
            [void]$scopedDistinct.Add($n)
            if (-not $own.Contains($n)) { $ownMiss.Add("$(Get-RelativePath $f.FullName)`t$n") }
        }
    }
    $globalDistinct = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($f in $globalFiles) { foreach ($n in (Get-CssClass $f.FullName)) { [void]$globalDistinct.Add($n) } }

    $scopedNowhere = @($scopedDistinct | Where-Object { -not $tokenSet.Contains($_) } | Sort-Object)
    $globalNowhere = @($globalDistinct | Where-Object { -not $tokenSet.Contains($_) } | Sort-Object)
    $sS = @($scopedNowhere | Where-Object { (Get-Confidence $_) -eq 'exact' }).Count
    $sG = @($globalNowhere | Where-Object { (Get-Confidence $_) -eq 'exact' }).Count
    Add-Line ("CSS     scoped distinct: {0,5}   in no code file: {1,4}   exact: {2,4}   probable: {3,4}" -f $scopedDistinct.Count, $scopedNowhere.Count, $sS, ($scopedNowhere.Count - $sS))
    Add-Line ("CSS     global distinct: {0,5}   in no code file: {1,4}   exact: {2,4}   probable: {3,4}" -f $globalDistinct.Count, $globalNowhere.Count, $sG, ($globalNowhere.Count - $sG))
    Add-Line ("CSS     scoped, absent from own .razor/.razor.cs (upper bound, includes ::deep and borrowed): {0}" -f $ownMiss.Count)
    $scopedNowhere | ForEach-Object { "scoped`t$_`t$(Get-Confidence $_)" } | Set-Content (Join-Path $OutDir 'css-scoped-nowhere.tsv')
    $globalNowhere | ForEach-Object { "global`t$_`t$(Get-Confidence $_)" } | Set-Content (Join-Path $OutDir 'css-global-nowhere.tsv')
    $ownMiss | Set-Content (Join-Path $OutDir 'css-scoped-own-miss.tsv')
}

$summary | Set-Content (Join-Path $OutDir 'summary.txt')
Write-Output "lists written to $OutDir"
