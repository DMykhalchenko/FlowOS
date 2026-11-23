# SPDX-License-Identifier: Apache-2.0
<#
.SYNOPSIS
  The help centre's two findings: «the page changed and the article did not» and «the page changed and the screenshot did not» (D52-H3, #9893).

.DESCRIPTION
  An article (docs/help/articles/<slug>.md) describes the pages named by its `route` and by its steps' `route`. Those pages are the .razor files whose @page directive is that route
  (params compared by position, {Slug} == {slug}), with their .razor.css and .razor.cs.

  -Changed   The DoD rule: a change that touches such a page must touch the article in the same change. Compares the working diff against -Base (default origin/main; -Staged
             compares what is staged). A change may state why the path did not change with a line «Help: none - <reason>» in the PR body (-Body <file>).
  -Staleness The screenshot rule: docs/.../wwwroot/help/shots/manifest.json records the commit of the stand each picture was photographed at (a row's own `commit`; the manifest's top-level one only for a row written before that, #11232). A page of an article that changed after that commit
             — `git log <commit>..HEAD -- <page files>` is not empty — is a finding: the page changed and the picture did not. An article with no pictures is a finding too, and a commit the
             checkout does not have is reported as «cannot tell», never as fine (unknown is not a claim).
  With neither switch both run. Report mode: exit 0 unless -Strict (then 2 when there are findings; 1 on a tool error), the same contract as the other report-mode tools here.
#>
[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path,
    [string]$Base = 'origin/main',
    [switch]$Changed,
    [switch]$Staleness,
    [switch]$Staged,
    [string]$Body,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
if (-not $Changed -and -not $Staleness) { $Changed = $true; $Staleness = $true }

function Get-NormalisedRoute([string]$route) {
    $r = $route.ToLowerInvariant().Trim()
    $r = ($r -split '\?')[0]
    $r = [regex]::Replace($r, '\{[^}]*\}', '{}')
    if ($r.Length -gt 1) { $r = $r.TrimEnd('/') }
    return $r
}

function Invoke-Git {
    $out = & git -C $Root @args 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return @($out)
}

# route -> repo-relative page files
$pageFiles = @{}
$webRoot = Join-Path $Root 'src/Web/FlowOS.Web'
foreach ($file in Get-ChildItem -LiteralPath $webRoot -Filter '*.razor' -Recurse -File) {
    $text = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
    foreach ($m in [regex]::Matches($text, '(?m)^\s*@page\s+"(?<route>/[^"]*)"')) {
        $key = Get-NormalisedRoute $m.Groups['route'].Value
        if (-not $pageFiles.ContainsKey($key)) { $pageFiles[$key] = New-Object System.Collections.Generic.List[string] }
        $rel = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\', '/')
        foreach ($candidate in @($rel, "$rel.css", "$rel.cs")) {
            if ((Test-Path -LiteralPath (Join-Path $Root $candidate)) -and -not $pageFiles[$key].Contains($candidate)) { $pageFiles[$key].Add($candidate) }
        }
    }
}

# slug -> the page files its routes name
$articles = @{}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'docs/help/articles') -Filter '*.md' -File) {
    $text = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
    $head = ($text -split '(?m)^---\s*$')[1]
    $routes = @([regex]::Matches($head, '(?m)^\s*(?:-\s+)?route:\s*(?<r>\S+)\s*$') | ForEach-Object { Get-NormalisedRoute $_.Groups['r'].Value } | Select-Object -Unique)
    $files = New-Object System.Collections.Generic.HashSet[string]
    foreach ($r in $routes) { if ($pageFiles.ContainsKey($r)) { foreach ($f in $pageFiles[$r]) { [void]$files.Add($f) } } }
    $articles[$file.BaseName] = @{ Path = "docs/help/articles/$($file.Name)"; Files = @($files) }
}

$findings = New-Object System.Collections.Generic.List[string]

if ($Changed) {
    $names = if ($Staged) { Invoke-Git diff --cached --name-only } else { Invoke-Git diff --name-only "$Base...HEAD" }
    if ($null -eq $names) {
        $findings.Add("cannot tell: no diff against '$Base' (is it fetched?) - the article rule was not checked")
    }
    else {
        $names = @($names | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        $acknowledged = $Body -and (Test-Path -LiteralPath $Body) -and ((Get-Content -LiteralPath $Body -Raw -Encoding UTF8) -match '(?m)^\s*Help:\s*none\b')
        foreach ($slug in ($articles.Keys | Sort-Object)) {
            $touchedPages = @($articles[$slug].Files | Where-Object { $names -contains $_ })
            if ($touchedPages.Count -gt 0 -and ($names -notcontains $articles[$slug].Path) -and -not $acknowledged) {
                $findings.Add("the page of «$slug» changed ($($touchedPages -join ', ')) but $($articles[$slug].Path) did not - update the article in the same change, or write 'Help: none - <reason>' in the PR body")
            }
        }
    }
}

if ($Staleness) {
    $manifestPath = Join-Path $Root 'src/Web/FlowOS.Web/wwwroot/help/shots/manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        $findings.Add('no screenshots yet: wwwroot/help/shots/manifest.json does not exist - run the capture (tests/UI HelpArticleCaptureTests)')
    }
    else {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $commit = $manifest.commit
        $have = @($manifest.shots | ForEach-Object { $_.slug } | Select-Object -Unique)
        foreach ($slug in ($articles.Keys | Sort-Object)) {
            if ($have -notcontains $slug) { $findings.Add("«$slug» has no screenshots in the manifest (window $($manifest.window))"); continue }
            # Every picture carries the commit it was taken at (a partial capture run keeps the other articles' rows as they were, #11232); a row from before that has only the manifest's, which is the last run's.
            $rows = @($manifest.shots | Where-Object { $_.slug -eq $slug })
            $commits = @($rows | ForEach-Object { if ($_.commit) { $_.commit } else { $commit } } | Where-Object { $_ } | Select-Object -Unique)
            if ($commits.Count -eq 0 -or @($rows | Where-Object { -not $_.commit -and -not $commit }).Count -gt 0) { $findings.Add("cannot tell: the manifest names no commit for a picture of «$slug», so it cannot be compared with its pages"); continue }
            $unknown = @($commits | Where-Object { & git -C $Root cat-file -e "$_^{commit}" 2>$null; $LASTEXITCODE -ne 0 })
            if ($unknown.Count -gt 0) { $findings.Add("cannot tell: commit $($unknown -join ', ') of the capture is not in this checkout - fetch it; «$slug» was not compared"); continue }
            if ($articles[$slug].Files.Count -eq 0) { continue }
            foreach ($taken in $commits) {
                $log = Invoke-Git log --format='%h %s' -n 3 "$taken..HEAD" -- @($articles[$slug].Files)
                if ($log -and @($log).Count -gt 0) {
                    $findings.Add("the page of «$slug» changed after its screenshots (commit $taken) and the pictures did not - retake: $(@($log)[0])")
                    break
                }
            }
        }
    }
}

if ($findings.Count -eq 0) { Write-Host 'help-check: no findings'; exit 0 }
Write-Host "help-check: $($findings.Count) finding(s)"
foreach ($f in $findings) { Write-Host "  - $f" }
if ($Strict) { exit 2 }
exit 0
