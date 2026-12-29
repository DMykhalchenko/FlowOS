#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/tooling/help-check.ps1 — the help centre's two findings (D52-H3, #9893).
.DESCRIPTION
    Builds a throwaway git repository with one page, one article for it and a capture manifest, then pins:
    the page changing without its article is a finding (and the article, or «Help: none - …», clears it);
    the page changing after the screenshots is a finding; a manifest commit the checkout does not have is
    «cannot tell», never fine; an article with no pictures is a finding; -Strict is what makes findings exit 2.
    The control: an untouched repository reports nothing, so the instrument has shown it can say «no».

    Run with: pwsh tests/Scripts/Test-HelpCheck.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0
$script = (Resolve-Path (Join-Path $PSScriptRoot "../../scripts/tooling/help-check.ps1")).Path

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) { Write-Host "FAIL: $Label" -ForegroundColor Red; $script:failures++ }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

function Invoke-Check {
    param([string[]]$Arguments)
    $out = & pwsh -NoProfile -File $script -Root $repo @Arguments 2>&1 | Out-String
    return @{ Out = $out; Code = $LASTEXITCODE }
}

# Run from the pre-commit hook this process inherits GIT_DIR / GIT_INDEX_FILE / GIT_WORK_TREE, which make
# `git -C <temp> init` and `config` act on the REAL repository: core.bare=true lands in the shared config and
# every checkout fails «must be run in a work tree» (flowos-ops#2778; same cause as Test-CiScope.ps1).
foreach ($name in @("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE")) {
    Remove-Item -Path "Env:$name" -ErrorAction SilentlyContinue
}

function Invoke-TestGit { & git -C $repo @args 2>&1 | Out-Null }

$repo = Join-Path ([IO.Path]::GetTempPath()) ("help-check-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $repo | Out-Null
try {
    Invoke-TestGit init -q -b main
    Invoke-TestGit config user.email t@example.com
    Invoke-TestGit config user.name t
    $pages = Join-Path $repo 'src/Web/FlowOS.Web/Components/Pages'
    New-Item -ItemType Directory -Path $pages, (Join-Path $repo 'docs/help/articles'), (Join-Path $repo 'src/Web/FlowOS.Web/wwwroot/help/shots') | Out-Null
    Set-Content (Join-Path $pages 'Thing.razor') "@page `"/thing/{Id}`"`n<p>one</p>"
    Set-Content (Join-Path $pages 'Thing.razor.css') ".a { color: red }"
    Set-Content (Join-Path $repo 'docs/help/articles/thing.md') @"
---
slug: thing
title: Як щось зробити
role: teaching
section: Розклад
route: /thing/{slug}
minutes: 1
updated: 2026-11-09
steps:
  - title: A
    text: "a"
    selector: ".a"
---
"@
    Invoke-TestGit add -A
    Invoke-TestGit commit -q -m base
    $base = (& git -C $repo rev-parse HEAD).Trim()
    $manifest = Join-Path $repo 'src/Web/FlowOS.Web/wwwroot/help/shots/manifest.json'
    Set-Content $manifest ('{"window":"2026-W46","commit":"' + $base + '","shots":[{"slug":"thing","step":1,"width":390,"theme":"light","file":"thing/1.jpg","imageWidth":1,"imageHeight":1,"marker":{"x":0,"y":0,"width":1,"height":1}}]}')
    Invoke-TestGit add -A
    Invoke-TestGit commit -q -m manifest

    $r = Invoke-Check @('-Base', $base, '-Strict')
    Assert-True ($r.Code -eq 0 -and $r.Out -match 'no findings') 'control: nothing changed, nothing found'

    Set-Content (Join-Path $pages 'Thing.razor') "@page `"/thing/{Id}`"`n<p>two</p>"
    Invoke-TestGit add -A
    Invoke-TestGit commit -q -m 'change the page'

    $r = Invoke-Check @('-Changed', '-Base', $base)
    Assert-True ($r.Out -match 'page of «thing» changed') 'a page changed without its article: a finding (the template route is matched to {Id} by position)'
    Assert-True ($r.Code -eq 0) 'report mode exits 0'
    $r = Invoke-Check @('-Changed', '-Base', $base, '-Strict')
    Assert-True ($r.Code -eq 2) '-Strict exits 2 on findings'

    $body = Join-Path $repo 'body.md'
    Set-Content $body "## Summary`nHelp: none - a copy fix`n"
    $r = Invoke-Check @('-Changed', '-Base', $base, '-Body', $body, '-Strict')
    Assert-True ($r.Code -eq 0) "'Help: none - <reason>' in the PR body acknowledges it"

    # flowos-ops#3486: the body an author fills is the template, so the template itself is the form that has to work.
    $template = Get-Content -Raw (Join-Path $PSScriptRoot '../../.github/pull_request_template.md')
    Set-Content $body $template
    $r = Invoke-Check @('-Changed', '-Base', $base, '-Body', $body, '-Strict')
    Assert-True ($r.Code -eq 2) 'the untouched template acknowledges nothing'
    Set-Content $body ($template -replace '(?m)^Help: <!--.*$', 'Help: none - a copy fix')
    $r = Invoke-Check @('-Changed', '-Base', $base, '-Body', $body, '-Strict')
    Assert-True ($r.Code -eq 0) 'the template filled on its own Help line acknowledges it'

    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'changed after its screenshots') 'a page changed after the screenshots: a finding'

    Add-Content (Join-Path $repo 'docs/help/articles/thing.md') "`n"
    Invoke-TestGit add -A
    Invoke-TestGit commit -q -m 'update the article'
    $r = Invoke-Check @('-Changed', '-Base', $base, '-Strict')
    Assert-True ($r.Code -eq 0) 'touching the article in the same change clears the finding'

    # #11232: the manifest's own commit is the LAST run's; a picture taken earlier carries its own and is measured from it.
    $head = (& git -C $repo rev-parse HEAD).Trim()
    $row = '"slug":"thing","step":1,"width":390,"theme":"light","file":"thing/1.jpg","imageWidth":1,"imageHeight":1,"marker":{"x":0,"y":0,"width":1,"height":1}'
    Set-Content $manifest ('{"window":"2026-W47","commit":"' + $head + '","shots":[{' + $row + ',"commit":"' + $head + '"}]}')
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'no findings') 'control: a picture taken at the current commit is not stale'
    Set-Content $manifest ('{"window":"2026-W47","commit":"' + $head + '","shots":[{' + $row + ',"commit":"' + $base + '"}]}')
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'changed after its screenshots' -and $r.Out -match $base.Substring(0, 7)) 'a picture taken at an old commit is measured from it, whatever commit the last run stamped on the manifest'
    Set-Content $manifest ('{"window":"2026-W47","shots":[{' + $row + '}]}')
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'cannot tell') 'a picture with no commit in a manifest with none is «cannot tell»'

    Set-Content $manifest '{"window":"2026-W46","commit":"0000000000000000000000000000000000000000","shots":[{"slug":"thing","step":1,"width":390,"theme":"light","file":"x","imageWidth":1,"imageHeight":1,"marker":{"x":0,"y":0,"width":1,"height":1}}]}'
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'cannot tell') 'a capture commit this checkout does not have is «cannot tell», not fine'

    Set-Content $manifest ('{"window":"2026-W46","commit":"' + $base + '","shots":[]}')
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'has no screenshots') 'an article with no pictures is a finding'

    Remove-Item $manifest
    $r = Invoke-Check @('-Staleness')
    Assert-True ($r.Out -match 'no screenshots yet') 'no manifest at all is a finding'
}
finally {
    Remove-Item -LiteralPath $repo -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { Write-Host "`n$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "`nAll help-check checks passed" -ForegroundColor Green
