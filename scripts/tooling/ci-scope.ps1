#Requires -Version 7.0
<#
.SYNOPSIS
    Decides how much of `dev.ps1 ci` a change needs (flowos-ops#2537, A1; the `none` scope flowos-ops#2878).
.DESCRIPTION
    Dot-source this file. `Get-CiScope` classifies a list of changed paths as `none`, `light` or `full`;
    `Resolve-CiScope` reads the list from git for a pull request.

    `light` skips exactly two things: every `FlowOS.Tests.Integration.*` test (the Integration.*
    projects: ~5 of the test step's ~6 minutes, container-backed or not — Integration.Web alone has 459
    tests without a container and runs ~4 minutes) and the Release publish check. Everything else still
    runs, deliberately: the Architecture and Component suites read `docs/`, `.claude/`, `.github/`,
    `AGENTS.md` and `src/` from the repository (measured 2026-10-23: 153 and 41 files find the repo
    root), so a documentation change can redden them and must still reach them. No integration test
    reads a documentation path, and an Architecture guard
    (LightCiScopeSkippedSuitesDoNotReadDocumentationTests) keeps it that way — that is what makes
    skipping them for a documentation-only change sound rather than hopeful.

    The rule is an ALLOWLIST of light paths, and everything else is `full`. A new top-level
    directory, a build file, a workflow, `dev.ps1` itself: unlisted, so full. Fail-safe is toward
    running more — the only way this can be wrong is by letting a path into the list, and that is
    one line in a reviewed file. Anything that is not a pull request, or whose changed paths cannot
    be read, is `full` too.

    Covered by tests/Scripts/Test-CiScope.ps1, which dot-sources THIS file.
#>

# Paths a change can touch without any container suite or the container's own build being able to
# notice. Anchored, matched against the repo-relative path with forward slashes.
$script:LightPathPatterns = @(
    '^docs/'
    '^\.claude/'
    '^[^/]+\.md$'
    '^\.github/ISSUE_TEMPLATE/'
    '^\.github/pull_request_template\.md$'
    '^(LICENSE|NOTICE)$'
)

# Files no build, no test and no stand can notice (flowos-ops#2878). A change made ONLY of these is
# scope `none`: `dev.ps1 ci` keeps its cheap checks (lint, secret scan) and skips build, tests, format
# and the publish check, and the deploy has nothing to ship. The living layer of the instructions
# (flowos-ops#2875) is read by an agent at session start, never by code: the guard test
# NoTestReadsALivingRulesFileTests keeps that true for every test project, which is what makes skipping
# ALL suites sound rather than hopeful. Anchored like the light list.
$script:NonePathPatterns = @(
    '^\.claude/rules/learned-[^/]+\.md$'
)

# `docs/` is NOT wholly light: FlowOS.Web.csproj embeds docs/changelog/*.md and the Containerfile COPYs
# docs/ui/icon-registry.solar.reference.json, so a change there alters the build and the container's
# own publish (found 2026-10-23, before this list existed). Rather than hand-copy those two paths and
# trust the next embed to remember, read them from the build files themselves: a `docs/...` path that a
# project file names in an attribute value, or that a Containerfile COPY/ADD or .containerignore line
# names, is a build input and keeps its change `full`. Comments are skipped — a prose mention of a docs
# path is not a consumer, and counting them made every `docs/` change heavy.
function Get-DocsBuildInput {
    param([Parameter(Mandatory = $true)][string]$Root)

    $buildFiles = @(& git -C $Root ls-files "*.csproj" "*.props" "*.targets" "Containerfile" "Containerfile.*" ".containerignore")
    if ($LASTEXITCODE -ne 0 -or $buildFiles.Count -eq 0) { return $null }

    $inputs = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $pathPattern = '(?<![A-Za-z0-9_.-])docs[/\\][^\s"''<>;,)(*?]*'

    foreach ($file in $buildFiles) {
        $text = Get-Content -LiteralPath (Join-Path $Root $file) -Raw
        $fragments = if ($file -match '\.(csproj|props|targets)$') {
            $withoutComments = [regex]::Replace($text, '<!--.*?-->', '', [System.Text.RegularExpressions.RegexOptions]::Singleline)
            [regex]::Matches($withoutComments, '="([^"]*)"') | ForEach-Object { $_.Groups[1].Value }
        }
        else {
            $text -split "`r?`n" | Where-Object { $_ -match '^\s*(COPY|ADD|!|[^#\s])' -and $_ -notmatch '^\s*#' }
        }

        foreach ($fragment in $fragments) {
            foreach ($match in [regex]::Matches($fragment, $pathPattern)) {
                $path = ($match.Value -replace '\\', '/').TrimEnd('.')
                if ($path.Length -gt 5) { [void]$inputs.Add($path) }
            }
        }
    }

    return @($inputs)
}

function Get-CiScope {
    param(
        [AllowEmptyCollection()]
        [string[]]$ChangedFiles = @(),
        [AllowEmptyCollection()]
        [string[]]$DocsBuildInputs = @()
    )

    $files = @($ChangedFiles | ForEach-Object { ($_ -replace '\\', '/').Trim() } | Where-Object { $_ })

    if ($files.Count -eq 0) {
        return [pscustomobject]@{ Scope = "full"; Reason = "no changed paths to classify"; Heavy = @() }
    }

    $beyondNone = @($files | Where-Object {
            $path = $_
            -not ($script:NonePathPatterns | Where-Object { $path -match $_ })
        })
    if ($beyondNone.Count -eq 0) {
        return [pscustomobject]@{ Scope = "none"; Reason = "all $($files.Count) path(s) are living-rules files no build, test or stand reads"; Heavy = @() }
    }

    $heavy = @($files | Where-Object {
            $path = $_
            $isBuildInput = $DocsBuildInputs | Where-Object { $path.StartsWith($_, [StringComparison]::Ordinal) }
            $isBuildInput -or -not ($script:LightPathPatterns | Where-Object { $path -match $_ })
        })

    if ($heavy.Count -gt 0) {
        $shown = ($heavy | Select-Object -First 3) -join ", "
        $more = if ($heavy.Count -gt 3) { " (+$($heavy.Count - 3) more)" } else { "" }
        return [pscustomobject]@{ Scope = "full"; Reason = "$($heavy.Count) of $($files.Count) path(s) outside the light list: $shown$more"; Heavy = $heavy }
    }

    return [pscustomobject]@{ Scope = "light"; Reason = "all $($files.Count) path(s) are documentation or process files"; Heavy = @() }
}

# For a pull request: the changes the checked-out merge commit adds to its base. `--no-renames` so a
# file moved out of `src/` into `docs/` lists BOTH paths. Any failure to read them is `full`.
function Resolve-CiScope {
    param(
        [string]$EventName,
        [string]$BaseSha
    )

    if ($EventName -ne "pull_request") {
        return [pscustomobject]@{ Scope = "full"; Reason = "event '$EventName' is not a pull request"; Heavy = @() }
    }
    if (-not $BaseSha) {
        return [pscustomobject]@{ Scope = "full"; Reason = "the pull request's base commit is unknown"; Heavy = @() }
    }

    & git fetch --no-tags --depth=1 origin $BaseSha 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) {
        return [pscustomobject]@{ Scope = "full"; Reason = "could not fetch the base commit $BaseSha"; Heavy = @() }
    }

    $changed = & git diff --name-only --no-renames $BaseSha HEAD 2>&1
    if ($LASTEXITCODE -ne 0) {
        return [pscustomobject]@{ Scope = "full"; Reason = "could not diff against the base commit $BaseSha"; Heavy = @() }
    }

    $buildInputs = Get-DocsBuildInput -Root (Get-Location).Path
    if ($null -eq $buildInputs) {
        return [pscustomobject]@{ Scope = "full"; Reason = "could not read the build files that name docs/ inputs"; Heavy = @() }
    }

    return Get-CiScope -ChangedFiles @($changed) -DocsBuildInputs $buildInputs
}
