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
  RESX    A key is UNUSED when neither `"Key"` (with the quotes) nor `@Key` occurs in any
          .razor/.cs/.js/.html/.cshtml under src/Web. exact    = no dynamic prefix (`$"Prefix.{x}"`, `"Prefix." + x`) starts the key
                                  and the file is not ValidationMessages (found by the framework by name).
          probable = a dynamic prefix starts the key, or the file is ValidationMessages.
  CSS     scoped rule of X.razor.css, per class: live (token in X's own markup) / deep-live (a `::deep`
          rule whose token is in the markup of a component X renders) / borrowed (the token is only in other
          markup, the rule cannot apply there) / dead (token in no code file). `markup starved` is the borrowed
          set seen from the markup side: uses of a class whose only definition does not reach them.
          global (`wwwroot/css/*.css`): dead = token in no code file; multi-line comments are stripped first.
          exact = no dynamic prefix (`name-@x`, `name-{x}`) starts with the name; probable = one does.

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

# The corpus a key or a class is searched in is ALL of src/** (modules too: domain error codes and enum
# names reach resx and CSS from there), not only the Web project (#7641, owner 2026-10-15). The CSS
# definitions stay Web-only: they are what is being judged.
$codeExt = '\.(razor|cs|js|html|cshtml|json)$'
$files = @(Get-WebFile)
$code = @(Get-ChildItem -Path (Join-Path $Root 'src') -Recurse -File |
    Where-Object { $_.Name -match $codeExt -and $_.FullName -notmatch '[\\/](obj|bin|node_modules)[\\/]' -and $_.FullName -notmatch '[\\/]wwwroot[\\/]lib[\\/]' })

# Classes a framework puts on the page by itself: a search of the code can never find them, so they are
# not dead and are excluded from the counts, with the reason (they go with their framework, not earlier).
#   Blazor : validation-message, valid, invalid, modified, components-reconnect-*, blazor-*
#   Radzen : rz-*  (leave together with Radzen — D47, own pickers)
$frameworkClass = [regex]'^(rz-.*|validation-message|valid|invalid|modified|components-reconnect-.*|blazor-.*)$'
$allText = [System.Text.StringBuilder]::new()
foreach ($f in $code) { [void]$allText.AppendLine([System.IO.File]::ReadAllText($f.FullName)) }
$all = $allText.ToString()

# Dynamic fragments: `class="foo-@x"`, `$"foo-{x}"`, `"Foo." + x`, `$"Foo.{x}"`.
$dynClass = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($all, '(?<![A-Za-z0-9_-])([a-z][a-z0-9-]*-)(?:@|\{)')) { [void]$dynClass.Add($m.Groups[1].Value) }
$dynKey = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($all, '\$"([A-Za-z0-9_.\-]+\.)\{')) { [void]$dynKey.Add($m.Groups[1].Value) }
# the prefix may hold dots ("Conditions.Choice." + x); with a one-segment class it was missed and such keys read "exact"
foreach ($m in [regex]::Matches($all, '"([A-Za-z0-9_.]+\.)"\s*\+')) { [void]$dynKey.Add($m.Groups[1].Value) }

# A key can also be composed from a literal PREFIX that is itself a quoted string, with the suffix added
# somewhere else (`Localizer[ConfirmKey(x) + ".Title"]`, `$"{sharedKey}.Templated"`): the whole key never
# appears, but a proper dotted prefix of it does. Such a key is `probable`, not `exact`.
$literal = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($m in [regex]::Matches($all, '"([A-Za-z0-9_][A-Za-z0-9_.\-]*)"')) { [void]$literal.Add($m.Groups[1].Value) }
function Test-LiteralPrefix([string]$key) {
    $i = $key.LastIndexOf('.')
    while ($i -gt 0) {
        if ($literal.Contains($key.Substring(0, $i))) { return $true }
        $i = $key.LastIndexOf('.', $i - 1)
    }
    return $false
}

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
    Add-Line "GUARDS  Web guard files: $($webGuards.Count)   read markup as text (strict, the definition of record): $($strict.Count)   [wide, for reference: $($wide.Count)]"
    ($strict | ForEach-Object { Get-RelativePath $_.FullName } | Sort-Object) | Set-Content (Join-Path $OutDir 'guards-strict.txt')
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
            if ($all.Contains('"' + $k + '"') -or $all.Contains('@' + $k)) { continue }
            $dyn = $frameworkResolved -or (Test-LiteralPrefix $k) -or ($dynKey | Where-Object { $k.StartsWith($_, [StringComparison]::Ordinal) } | Select-Object -First 1)
            $unused += [pscustomobject]@{ Key = $k; Confidence = $(if ($dyn) { 'probable' } else { 'exact' }) }
        }
        $sure = @($unused | Where-Object Confidence -eq 'exact').Count
        Add-Line ("RESX    {0,-28} keys: {1,5}   unused: {2,4}   exact: {3,4}   probable: {4,4}" -f $r.Name, $keys.Count, $unused.Count, $sure, ($unused.Count - $sure))
        $unused | ForEach-Object { "$($r.Name)`t$($_.Key)`t$($_.Confidence)" } | Set-Content (Join-Path $OutDir ("resx-" + $r.Name + '.tsv'))
    }
}

if ($Section -in 'all', 'css') {
    # Scoped CSS applies to the component's OWN markup, and through ::deep to markup of components it renders.
    # A class of X.razor.css is therefore:
    #   live       - its token is in X.razor / X.razor.cs
    #   deep-live  - not in X's own markup, but the rule is a `::deep` rule and the token is in the markup
    #                of a component X renders (directly or transitively)
    #   borrowed   - the token is in some other file's markup but the rule cannot apply there
    #   dead       - the token is in no code file at all
    # `markup starved` lists the borrowed names the other way round: markup that uses a class whose only
    # definition is a scoped rule that does not reach it. Report only; delete the rule, never the markup.
    $comment = [regex]'(?s)/\*.*?\*/'
    $ruleHead = [regex]'([^{}]+)\{'
    $clsRx = [regex]'\.(-?[_a-zA-Z][_a-zA-Z0-9-]*)'
    $identRx = [regex]'[A-Za-z_][A-Za-z0-9_-]*'
    $tagRx = [regex]'<([A-Z][A-Za-z0-9]*)\b'

    function Get-IdentSet([string]$path) {
        $h = New-Object 'System.Collections.Generic.HashSet[string]'
        if (Test-Path -LiteralPath $path) { foreach ($m in $identRx.Matches([System.IO.File]::ReadAllText($path))) { [void]$h.Add($m.Value) } }
        return , $h
    }
    # name -> razor files (component name == file stem)
    $razor = @($files | Where-Object { $_.Extension -eq '.razor' })
    $byStem = @{}
    foreach ($r in $razor) { $stem = [System.IO.Path]::GetFileNameWithoutExtension($r.Name); if (-not $byStem.ContainsKey($stem)) { $byStem[$stem] = @() }; $byStem[$stem] += $r.FullName }
    $children = @{}
    $idents = @{}
    foreach ($r in $razor) {
        $t = [System.IO.File]::ReadAllText($r.FullName)
        $set = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($m in $tagRx.Matches($t)) { if ($byStem.ContainsKey($m.Groups[1].Value)) { foreach ($p in $byStem[$m.Groups[1].Value]) { [void]$set.Add($p) } } }
        $children[$r.FullName] = $set
        $h = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($m in $identRx.Matches($t)) { [void]$h.Add($m.Value) }
        $cs = $r.FullName + '.cs'
        if (Test-Path -LiteralPath $cs) { foreach ($m in $identRx.Matches([System.IO.File]::ReadAllText($cs))) { [void]$h.Add($m.Value) } }
        $idents[$r.FullName] = $h
    }
    function Get-Descendant([string]$root) {
        $seen = New-Object 'System.Collections.Generic.HashSet[string]'
        $stack = New-Object System.Collections.Generic.Stack[string]
        $stack.Push($root)
        while ($stack.Count -gt 0) {
            $cur = $stack.Pop()
            if (-not $children.ContainsKey($cur)) { continue }
            foreach ($c in $children[$cur]) { if ($seen.Add($c)) { $stack.Push($c) } }
        }
        return , $seen
    }

    $tokenSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in $identRx.Matches($all)) { [void]$tokenSet.Add($m.Value) }
    function Get-Confidence([string]$name) {
        if ($dynClass | Where-Object { $name.StartsWith($_, [StringComparison]::Ordinal) } | Select-Object -First 1) { 'probable' } else { 'exact' }
    }

    $dead = New-Object System.Collections.Generic.List[string]
    $borrowed = New-Object System.Collections.Generic.List[string]
    $deepLive = New-Object System.Collections.Generic.List[string]
    $live = 0
    $scopedDefined = @{}   # class -> list of defining scoped files
    foreach ($f in @($files | Where-Object { $_.Name -like '*.razor.css' })) {
        $razorPath = $f.FullName.Substring(0, $f.FullName.Length - 4)
        $own = if ($idents.ContainsKey($razorPath)) { $idents[$razorPath] } else { New-Object 'System.Collections.Generic.HashSet[string]' }
        $desc = $null
        $css = [regex]::Replace($comment.Replace([System.IO.File]::ReadAllText($f.FullName), ''), 'url\([^)]*\)', '')
        $seen = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($rule in $ruleHead.Matches($css)) {
            $sel = $rule.Groups[1].Value
            $deepAt = $sel.IndexOf('::deep', [StringComparison]::Ordinal)
            foreach ($c in $clsRx.Matches($sel)) {
                $n = $c.Groups[1].Value
                if ($n -match '^\d+$') { continue }
                $afterDeep = ($deepAt -ge 0 -and $c.Index -gt $deepAt)
                $key = "$n|$afterDeep"
                if (-not $seen.Add($key)) { continue }
                if (-not $scopedDefined.ContainsKey($n)) { $scopedDefined[$n] = New-Object System.Collections.Generic.List[string] }
                $scopedDefined[$n].Add((Get-RelativePath $f.FullName))
                $rel = Get-RelativePath $f.FullName
                if ($own.Contains($n)) { $live++; continue }
                if ($afterDeep) {
                    if ($null -eq $desc) { $desc = Get-Descendant $razorPath }
                    $hit = $false
                    foreach ($d in $desc) { if ($idents.ContainsKey($d) -and $idents[$d].Contains($n)) { $hit = $true; break } }
                    if ($hit) { $deepLive.Add("$rel`t$n"); continue }
                }
                if ($tokenSet.Contains($n)) { $borrowed.Add("$rel`t$n`t$(Get-Confidence $n)") } else { $dead.Add("$rel`t$n`t$(Get-Confidence $n)") }
            }
        }
    }
    $deadSure = @($dead | Where-Object { $_.EndsWith("`texact") }).Count
    Add-Line ("CSS     scoped rules by class: live {0}   deep-live {1}   borrowed {2}   dead {3} (exact {4}, probable {5})" -f $live, $deepLive.Count, $borrowed.Count, $dead.Count, $deadSure, ($dead.Count - $deadSure))

    # markup starved: a class used in file Y's markup whose ONLY definition is a scoped rule of another component
    $globalNames = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($f in @($files | Where-Object { $_.Name -like '*.css' -and $_.Name -notlike '*.razor.css' -and $_.DirectoryName -like '*wwwroot*' })) {
        $css = [regex]::Replace($comment.Replace([System.IO.File]::ReadAllText($f.FullName), ''), 'url\([^)]*\)', '')
        foreach ($rule in $ruleHead.Matches($css)) { foreach ($c in $clsRx.Matches($rule.Groups[1].Value)) { [void]$globalNames.Add($c.Groups[1].Value) } }
    }
    $starved = New-Object System.Collections.Generic.List[string]
    foreach ($b in $borrowed) {
        $parts = $b.Split("`t"); $n = $parts[1]
        if ($globalNames.Contains($n)) { continue }
        $definedIn = @($scopedDefined[$n])
        foreach ($r in $razor) {
            $rp = Get-RelativePath $r.FullName
            if ($idents[$r.FullName].Contains($n) -and ($definedIn -notcontains ($rp + '.css'))) { $starved.Add("$n`tdefined only in: $($definedIn -join ', ')`tused in: $rp") }
        }
    }
    Add-Line ("CSS     markup starved (class used where its only definition is a scoped rule that does not reach it): {0} use(s) of {1} class(es)" -f $starved.Count, @($starved | ForEach-Object { ($_ -split "`t")[0] } | Sort-Object -Unique).Count)

    # global: a name is dead when it is in no code file (multi-line comments are stripped)
    $globalDead = @($globalNames | Where-Object { -not $tokenSet.Contains($_) -and $_ -notmatch '^\d+$' } | Sort-Object)
    $gSure = @($globalDead | Where-Object { (Get-Confidence $_) -eq 'exact' }).Count
    Add-Line ("CSS     global distinct: {0,5}   in no code file: {1,4}   exact: {2,4}   probable: {3,4}" -f $globalNames.Count, $globalDead.Count, $gSure, ($globalDead.Count - $gSure))

    $framework = @($globalDead | Where-Object { $frameworkClass.IsMatch($_) })
    $globalDead = @($globalDead | Where-Object { -not $frameworkClass.IsMatch($_) })
    $gSure = @($globalDead | Where-Object { (Get-Confidence $_) -eq 'exact' }).Count
    Add-Line ("CSS     global after excluding framework classes ({0}: Blazor, Radzen): in no code file: {1}   exact: {2}   probable: {3}" -f $framework.Count, $globalDead.Count, $gSure, ($globalDead.Count - $gSure))
    $framework | Set-Content (Join-Path $OutDir 'css-global-framework-excluded.txt')

    $dead | Set-Content (Join-Path $OutDir 'css-scoped-dead.tsv')
    $borrowed | Set-Content (Join-Path $OutDir 'css-scoped-borrowed.tsv')
    $deepLive | Set-Content (Join-Path $OutDir 'css-scoped-deep-live.tsv')
    $starved | Set-Content (Join-Path $OutDir 'css-markup-starved.tsv')
    $globalDead | ForEach-Object { "global`t$_`t$(Get-Confidence $_)" } | Set-Content (Join-Path $OutDir 'css-global-dead.tsv')
}

$summary | Set-Content (Join-Path $OutDir 'summary.txt')
Write-Output "lists written to $OutDir"
