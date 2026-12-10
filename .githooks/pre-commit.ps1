$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$devScript = Join-Path $repoRoot "dev.ps1"
. (Join-Path $repoRoot "scripts/tooling/hook-tool-path.ps1")

$flowosCmd = Get-Command "flowos" -ErrorAction SilentlyContinue

# flowos-ops#1563: WHICH python, decided by asking one rather than by trusting a name on PATH.
#
# On Windows 11 the App Execution Aliases are on by default, so `python3` resolves to a Microsoft
# Store STUB — `%LOCALAPPDATA%\Microsoft\WindowsApps\python3.exe`, which prints "Python was not
# found" and exits 9009. `Get-Command python3` finds it, so the `python` fallback was never reached
# even though the real interpreter was on PATH the whole time. Every commit on that host was blocked,
# and blocked as a LEAK FINDING with no findings printed (measured on DESKTOP-1B0B89L, 2026-09-01).
#
# `py` is last rather than absent: on Windows it is the launcher that is actually reliable when the
# aliases have made a mess of the other two, and on a POSIX host it simply is not found.
function Resolve-PythonInterpreter {
    foreach ($name in @("python3", "python", "py")) {
        $candidate = Get-Command $name -ErrorAction SilentlyContinue
        if (-not $candidate) { continue }
        # The probe IS the check — a name that resolves is not an interpreter that runs.
        try { & $candidate.Source "--version" *> $null } catch { continue }
        if ($LASTEXITCODE -eq 0) { return $candidate }
    }
    return $null
}

function Invoke-FlowOSTool {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    if (-not $flowosCmd) {
        Write-Host "FlowOS pre-commit: skipping flowos check; run ./dev.ps1 tools to install the CLI." -ForegroundColor Yellow
        return
    }

    & flowos @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS tool command failed: flowos $($Arguments -join ' ')"
    }
}

function Get-BranchIssueNumber {
    try {
        $branch = & git rev-parse --abbrev-ref HEAD 2>$null
        if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($branch)) { return $null }
        if ($branch -match '-(\d+)$') { return $Matches[1] }
    }
    catch {
        return $null
    }
    return $null
}

function Invoke-OptionalGitHubCheck {
    if ($env:FLOWOS_HOOK_GITHUB_CHECKS -ne "1") {
        Write-Host "FlowOS pre-commit: GitHub metadata checks skipped (set FLOWOS_HOOK_GITHUB_CHECKS=1 to opt in)." -ForegroundColor DarkGray
        return
    }

    $issueNumber = $env:FLOWOS_HOOK_ISSUE
    $prNumber = $env:FLOWOS_HOOK_PR

    if (-not $issueNumber -and -not $prNumber) {
        $issueNumber = Get-BranchIssueNumber
        if ($issueNumber) {
            Write-Host "FlowOS pre-commit: detected issue #$issueNumber from branch name."
        }
    }

    if ($issueNumber) {
        Write-Host "FlowOS pre-commit: auditing issue #$issueNumber"
        Invoke-FlowOSTool -Arguments @("audit", $issueNumber)
    }
    elseif ($prNumber) {
        Write-Host "FlowOS pre-commit: validating PR #$prNumber"
        Invoke-FlowOSTool -Arguments @("pr", "validate", $prNumber)
    }
    else {
        Write-Host "FlowOS pre-commit: GitHub metadata checks opted in but no issue or PR number available (set FLOWOS_HOOK_ISSUE=<N> or FLOWOS_HOOK_PR=<N>, or use a branch named *-<N>)." -ForegroundColor Yellow
    }
}

function Invoke-InternalIdentifierScan {
    # The same regexes the author-time PreToolUse guard uses, called as ONE source of truth
    # (FlowOS#4178). That guard only sees an Edit/Write, so a sed/heredoc rewrite — or any
    # commit made outside a Claude Code session — would otherwise reach the tree unexamined.
    # Every staged file, not only markdown: the whole repo ships verbatim on the open-core
    # release, and a .md-only scan is exactly what let a leak back into HEAD unnoticed inside
    # a .py test fixture (#4870). flowos-edit-guard.py itself excludes binary asset extensions.
    #
    # Only an early-out now — the guard reads the staged diff itself (flowos-ops#1678), so this
    # no longer builds the list it scans. The working-tree Test-Path filter that used to sit
    # here went with it: which paths exist on disk is not a question about what is committed.
    if (@(& git diff --cached --name-only --diff-filter=ACMR).Count -eq 0) { return }

    $python = Resolve-PythonInterpreter
    if (-not $python) {
        Write-Host "FlowOS pre-commit: internal-identifier scan skipped (no working python)." -ForegroundColor DarkGray
        return
    }

    $guard = Join-Path $repoRoot ".claude/hooks/flowos-edit-guard.py"
    if (-not (Test-Path -LiteralPath $guard)) { return }

    # flowos-ops#1678 — the STAGED DIFF, not the staged files in full. A whole-file scan
    # reports lines the commit never touched, so any tracked file that already contains a
    # matching byte sequence becomes permanently uncommittable, with no way back except
    # --no-verify, which this same hook forbids -- as docs/ui/sitemap.html's minified JS
    # bundle did, until #5067 deleted that file for unrelated reasons. It
    # also read the WORKING TREE rather than the index, so it judged text that was not being
    # committed. Same input `gitleaks protect --staged` above reads.
    Write-Host "FlowOS pre-commit: scanning the staged diff for internal ops identifiers"
    & $python.Source $guard "--scan-staged"
    $guardExit = $LASTEXITCODE

    # flowos-ops#1563: 2 is the guard's own "found something" (flowos-edit-guard.py's scan_staged);
    # 0 is clean. Anything else means the scan DID NOT HAPPEN, and saying "see the findings above"
    # about an empty output sends the author hunting through their own diff for an identifier that is
    # not there — measured at ~15 minutes on the host that reported this. Both still block, because a
    # scan that could not run is not evidence of a clean tree; only the sentence differs, and the
    # sentence is the whole point. AGENTS.md -> Evidence: "cannot tell" answered as a verdict is the
    # defect, in either direction.
    if ($guardExit -ne 0 -and $guardExit -ne 2) {
        throw "FlowOS pre-commit: the internal-identifier scan DID NOT RUN — ``$($python.Source)`` exited $guardExit, and nothing was scanned. This is not a finding in your diff. Check that the interpreter works (``$($python.Source) --version``) and that .claude/hooks/flowos-edit-guard.py is intact. Do not bypass with --no-verify."
    }
    if ($guardExit -eq 2) {
        throw @'
FlowOS pre-commit: internal-identifier scan BLOCKED this commit (see the file:line findings above).

This repository ships verbatim on the open-core release, so a staging host address or a Telegram
chat id must not be written into a tracked file. Refer to it by env-var NAME instead
(`$FLOWOS_STAGING_HOST` / `$FLOWOS_TEAM_CHAT_ID` / `$FLOWOS_OWNER_CHAT_ID`) and keep the value in
~/.flowos/local.env — see AGENTS.md -> Internal identifiers.

For a deliberate exception, put a `flowos-guard:allow` marker on the line.

Do not bypass with --no-verify.
'@
    }
}

function Invoke-SecretScan {
    # #11207: in a linked worktree `.flowos-tooling/bin` is the main checkout's, so look there too.
    $gitleaks = Resolve-HookTool -RepoRoot $repoRoot -Name "gitleaks"
    if (-not $gitleaks) {
        throw "FlowOS pre-commit: gitleaks not found. Run ./dev.ps1 setup to install the secret scanner (downloads gitleaks into .flowos-tooling/bin)."
    }

    Write-Host "FlowOS pre-commit: scanning staged changes for secrets (gitleaks)"
    $config = Join-Path $repoRoot ".gitleaks.toml"
    & $gitleaks protect --staged --redact --no-banner --config $config
    if ($LASTEXITCODE -ne 0) {
        throw @"
FlowOS pre-commit: secret scan BLOCKED this commit. gitleaks matched sensitive data in a staged change (see the finding above for file, line, and rule).

Remediate before committing:
  - remove the secret from the staged file; use a placeholder or move it to an untracked .env (see .env.example);
  - if it is a false positive, add a scoped allowlist entry (path or regex) to .gitleaks.toml;
  - rotate any credential that was real and is now exposed in history.

Do not bypass with --no-verify.
"@
    }
}

if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
    throw "FlowOS pre-commit hook cannot find tooling environment script at '$toolingEnvScript'."
}
if (-not (Test-Path -LiteralPath $devScript)) {
    throw "FlowOS pre-commit hook cannot find dev.ps1 at '$devScript'."
}

. $toolingEnvScript
$null = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot

Invoke-SecretScan
Invoke-InternalIdentifierScan

Invoke-OptionalGitHubCheck

# Wall-clock read gate (#9702): WallClockReadGuardTests (TIME-003) only runs in CI after the push, and a test
# file with two direct DateTimeOffset.UtcNow reads once kept main red for an hour. This is the same check as a
# text scan of the staged diff — same detector and baseline files as the test, so they cannot drift. BLOCKING;
# a text scan, so it is cheap enough for pre-commit. Override: FLOWOS_HOOK_WALLCLOCK_OFF=1.
if ($env:FLOWOS_HOOK_WALLCLOCK_OFF -eq "1") {
    Write-Host "FlowOS pre-commit: wall-clock read check skipped (FLOWOS_HOOK_WALLCLOCK_OFF=1)." -ForegroundColor Yellow
}
else {
    & (Join-Path $repoRoot "scripts/tooling/wall-clock-read-check.ps1") -RepoRoot $repoRoot
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-commit: wall-clock read check BLOCKED this commit (see above). Do not bypass with --no-verify; FLOWOS_HOOK_WALLCLOCK_OFF=1 skips the check if the read is deliberate — then raise the baseline by hand so the review sees it."
    }
}

# D52-H3 (#9893): a staged change to a page that a help article describes should carry the article. Report only — a change that leaves the user path as it was says so in the PR body
# («Help: none - <reason>»), and a hook cannot read that. Never blocks.
$stagedWeb = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -like "src/Web/*" }
if ($stagedWeb) {
    & (Join-Path $repoRoot "scripts/tooling/help-check.ps1") -Root $repoRoot -Changed -Staged
}

# flowos-ops#3128: a board-index row that flips between «нет доски» and a board must change its component's mockup.html with it, or MockupBoardGuardTests turns main red
# (2026-11-24, Gallery). Report only — names the mockup and what its first line has to say.
$stagedBoardIndex = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -eq "docs/ui/redesign/board-index.md" }
if ($stagedBoardIndex) {
    & (Join-Path $repoRoot "scripts/tooling/mockup-board-check.ps1") -Root $repoRoot -Staged
}

Write-Host "FlowOS pre-commit: formatting staged C# files"
$stagedCsFiles = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -like "*.cs" }

if ($LASTEXITCODE -ne 0) {
    throw "Failed to inspect staged files."
}

if ($stagedCsFiles) {
    # flowos-ops#1093: `dotnet ef migrations add` writes UTF-8 WITH a BOM — the migration, its
    # .Designer.cs, and the ModelSnapshot it rewrites — while .editorconfig sets `charset = utf-8`
    # and every committed .cs has none. Nothing local caught it: the whitespace pass below does not
    # check charset, so the commit and the push both passed and CI failed at `format` with
    # `error CHARSET: Fix file encoding` on a diff whose C# is fine. The natural reading of that is
    # "my code is misformatted", which is neither what happened nor where the fix is.
    $bomStripped = @()
    foreach ($file in $stagedCsFiles) {
        $full = Join-Path $repoRoot $file
        if (-not (Test-Path -LiteralPath $full)) { continue }
        $bytes = [IO.File]::ReadAllBytes($full)
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
            # A 3-byte file is a BOM and nothing else; PowerShell's 3..2 range would run backwards.
            $rest = if ($bytes.Length -eq 3) { [byte[]]@() } else { $bytes[3..($bytes.Length - 1)] }
            [IO.File]::WriteAllBytes($full, $rest)
            # Restage here, not by relying on the format pass's restage loop further down: this edits
            # the WORKING TREE, so without a `git add` the commit keeps the BOM'd version from the
            # index and the hook's own success line is a lie. Depending on the later loop would make
            # correctness a property of the ORDER of two independent blocks — anyone moving this
            # below it would silently disable it, with no failing test and a hook that still prints
            # "stripped" (caught in review on FlowOS#4125).
            & git add -- $file
            if ($LASTEXITCODE -ne 0) {
                throw "Failed to restage BOM-stripped file '$file'."
            }
            $bomStripped += $file
        }
    }
    if ($bomStripped) {
        Write-Host "FlowOS pre-commit: stripped a UTF-8 BOM from $($bomStripped.Count) staged file(s) — $($bomStripped -join ', ')"
    }

    # Whitespace-only, folder mode (fast: no MSBuild/solution load — ~5-10s vs ~2-3 min for a full
    # `dotnet format`, which loads and compiles the whole solution). Honours .editorconfig whitespace
    # rules. The full `dotnet format --verify-no-changes` (style + analyzers) stays the CI gate on
    # push (#149).
    $formatArgs = @(
        "format",
        "whitespace",
        $repoRoot,
        "--folder",
        "--verbosity",
        "minimal",
        "--include"
    ) + $stagedCsFiles

    & dotnet @formatArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet format failed."
    }

    foreach ($file in $stagedCsFiles) {
        & git add -- $file
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to restage formatted file '$file'."
        }
    }
}

Write-Host "FlowOS pre-commit: formatting staged Python files"
$stagedPyFiles = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -like "*.py" }

if ($LASTEXITCODE -ne 0) {
    throw "Failed to inspect staged files."
}

if ($stagedPyFiles) {
    # #4879: `lint-py` (ruff format --check + ruff check) is a required CI step on push (#1394), but
    # nothing local formatted a staged .py file before this — a .claude/hooks/*.py edit that skipped
    # a manual `ruff format` passed every local check and only failed once it reached CI, sometimes
    # after the PR's own head run had already gone green (#4877, #4307). Mirrors the .cs whitespace
    # pass above: reformat in place and restage, rather than block on a manual fix. `ruff check`
    # (lint) stays CI-only (dev.ps1's Invoke-PythonLint) — same format/lint split as
    # `dotnet format whitespace` here vs the full `dotnet format --verify-no-changes` on push.
    #
    # ruff is not assumed present: `./dev.ps1 setup` bootstraps it (pipx install ruff) and
    # docs/process/quality-gates.md documents it, but a contributor who hasn't run setup yet is
    # exactly who this gate exists to catch — so a missing ruff BLOCKS with install instructions
    # rather than silently skipping, which would reproduce the exact gap #4879 is closing.
    $ruffCmd = Get-Command "ruff" -ErrorAction SilentlyContinue
    if (-not $ruffCmd) {
        throw "FlowOS pre-commit: ruff not found — cannot format staged .py file(s) ($($stagedPyFiles -join ', ')). Install with './dev.ps1 setup' (or: pipx install ruff). Do not bypass with --no-verify."
    }

    $ruffConfig = Join-Path $repoRoot ".ruff.toml"
    if (-not (Test-Path -LiteralPath $ruffConfig)) {
        throw "FlowOS pre-commit: ruff config not found at $ruffConfig — expected .ruff.toml at the repo root."
    }

    # @(...) is load-bearing, not decorative — a single staged file would otherwise splat
    # character-by-character (same hazard the .cs block and dev.ps1's Invoke-PythonLint document).
    $absolutePyPaths = @($stagedPyFiles | ForEach-Object { Join-Path $repoRoot $_ })

    & ruff format --config $ruffConfig @absolutePyPaths
    if ($LASTEXITCODE -ne 0) {
        throw "ruff format failed on staged .py file(s)."
    }

    foreach ($file in $stagedPyFiles) {
        & git add -- $file
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to restage formatted file '$file'."
        }
    }

    # `ruff check` (#10805). `ruff format` above rewrites; it does not LINT, and `./dev.ps1 ci` runs
    # `ruff check` over every tracked .py and always blocks. A staged file that formats cleanly but carries a
    # lint finding (F541 — an f-string without a placeholder) passed every local check and turned `main` red
    # (#10799 → #10803). Same tool, same .ruff.toml, staged files only; it is a few hundred milliseconds. No
    # --fix: a lint rewrite is a change the author should read, so the hook reports and refuses.
    & ruff check --config $ruffConfig @absolutePyPaths
    if ($LASTEXITCODE -ne 0) {
        throw "FlowOS pre-commit: ruff check found finding(s) in staged .py file(s) (see above) — CI blocks on them. Fix them, or run: ruff check --config .ruff.toml --fix <file>"
    }
}

# Shell formatting (#10795). `./dev.ps1 ci` runs `shfmt -l` over every tracked .sh and always blocks, and
# nothing local formatted a staged .sh before this: a `( cmd & )` that shfmt prints as `(cmd &)` passed every
# local check and turned `main` red for every open PR (#10793). Same shape as the Python pass above: reformat in
# place and restage. shfmt reads its indent from .editorconfig. It is found the way dev.ps1 finds it — the
# repo-local `.flowos-tooling/bin` first (which `./dev.ps1 setup` fills; it is NOT on PATH), then PATH — and a
# missing shfmt BLOCKS with the install line rather than skipping, for the reason #4879 gave for ruff: a silent
# skip reproduces the gap. shellcheck stays CI-only (it judges, it does not rewrite).
$stagedShFiles = git diff --cached --name-only --diff-filter=ACMR | Where-Object { $_ -like "*.sh" }
if ($stagedShFiles) {
    Write-Host "FlowOS pre-commit: formatting staged shell files (shfmt)"
    $shfmtCmd = Resolve-HookTool -RepoRoot $repoRoot -Name "shfmt"
    if (-not $shfmtCmd) {
        throw "FlowOS pre-commit: shfmt not found — cannot format staged .sh file(s) ($($stagedShFiles -join ', ')). Install with './dev.ps1 setup' (a sudo-free binary into .flowos-tooling/bin). Do not bypass with --no-verify."
    }
    $absoluteShPaths = @($stagedShFiles | ForEach-Object { Join-Path $repoRoot $_ })
    & $shfmtCmd -w @absoluteShPaths
    if ($LASTEXITCODE -ne 0) {
        throw "shfmt failed on staged .sh file(s)."
    }
    foreach ($file in $stagedShFiles) {
        & git add -- $file
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to restage formatted file '$file'."
        }
    }
}

$allStagedFiles = & git diff --cached --name-only 2>$null
$compilableExts = @('.cs', '.razor', '.csproj', '.props', '.targets')
$hasCompilable = $allStagedFiles | Where-Object { $compilableExts -contains [IO.Path]::GetExtension($_).ToLower() }

# Diagram-drift gate (#2292): a module's class diagram under .tmp/flowos/diagrams/modules/
# describes its domain model, and once it stops matching the code it is worse than nothing
# because it is trusted. So a staged change to a module's domain types re-checks that module's
# diagram. Same shape as the canon gate below: NON-BLOCKING warn by default, hard block with
# FLOWOS_HOOK_DIAGRAM=1.
#
# Scoped to the touched modules on purpose. A bare `flowos diagram check` is repo-global, so
# drift in a module this commit never touched would warn (or, under enforcement, block) — and
# the cross-module dependency graph would trip it on every .csproj edge change, since that
# graph is regenerated seconds later by the `context rebuild` at the tail of this hook. Neither
# is a commit-time problem for the author. `.csproj` therefore does not trigger this gate.
#
# Note: `flowos diagram check` resolves the repo from the CLI config's RepoRoot, not from the
# tree being committed — the same coupling `flowos context rebuild` below already relies on. On
# a host whose RepoRoot points at a different checkout, this gate inspects that one.
#
# Since flowos-ops#3278 layer 2 a module diagram also lists its command handlers, so a staged file
# of the module's Application project re-checks it too. A diagram also lists subscribers and callers
# in src/Web and in other modules; those edits are not mapped to a module here, since any module
# could be affected and a repo-global check is what the scoping above avoids.
$stagedDomainFiles = $allStagedFiles | Where-Object {
    $_ -like "src/Modules/*/FlowOS.Modules.*.Domain/*.cs" -or $_ -like "src/Modules/*/FlowOS.Modules.*.Application/*.cs"
}
# @(...) forces an array: a single staged module collapses to a scalar string, and splatting a
# string (`@touchedModules`) would pass it character-by-character — `check C R M`, not `check CRM`.
$touchedModules = @($stagedDomainFiles | ForEach-Object { ($_ -split '/')[2] } | Sort-Object -Unique)
if ($touchedModules -and $flowosCmd) {
    Write-Host "FlowOS pre-commit: diagram check ($($touchedModules -join ', '))"
    & flowos diagram check @touchedModules
    $diagramExit = $LASTEXITCODE
    # Mutation-safety exit codes (AGENTS.md): 0 clean, 1 tool/daemon error, 2 findings.
    if ($diagramExit -eq 2) {
        $fixCmd = "flowos diagram check --fix $($touchedModules -join ' ')"
        if ($env:FLOWOS_HOOK_DIAGRAM -eq "1") {
            throw "FlowOS pre-commit: diagram check BLOCKED this commit (FLOWOS_HOOK_DIAGRAM=1). Regenerate with '$fixCmd', then commit again. Do not bypass with --no-verify."
        }
        Write-Host "FlowOS pre-commit: a changed module's class diagram no longer matches its domain types — run '$fixCmd' before relying on it or citing it in review. Non-blocking; set FLOWOS_HOOK_DIAGRAM=1 to enforce." -ForegroundColor Yellow
    }
    elseif ($diagramExit -eq 1) {
        Write-Host "FlowOS pre-commit: diagram check unavailable (tool error) — skipped." -ForegroundColor DarkGray
    }
}

# Canon-check gate (#2258): flag staged src/Web UI changes whose docs/ui canon wasn't
# touched. NON-BLOCKING warn by default (like the build gate) so iterative UI commits
# aren't stalled; opt in to a hard block with FLOWOS_HOOK_CANON=1. Only when the CLI is
# present and UI files are staged.
$stagedWebFiles = $allStagedFiles | Where-Object { $_ -like "src/Web/*" }
if ($stagedWebFiles -and $flowosCmd) {
    Write-Host "FlowOS pre-commit: canon-check (staged src/Web changes)"
    & flowos ui canon-check --staged
    $canonExit = $LASTEXITCODE
    # Mutation-safety exit codes (AGENTS.md): 0 clean, 1 tool/daemon error, 2 findings.
    # Only findings (2) warn/block; a tool error (1) is a SKIP so an infra hiccup never
    # fails the commit closed — the gate stays non-blocking as intended.
    if ($canonExit -eq 2) {
        if ($env:FLOWOS_HOOK_CANON -eq "1") {
            throw "FlowOS pre-commit: canon-check BLOCKED this commit (FLOWOS_HOOK_CANON=1). Update the docs/ui canon spec-first (mockup + spec + section) for the changed surface, or resolve the findings above. Do not bypass with --no-verify."
        }
        Write-Host "FlowOS pre-commit: canon-check found UI changes whose docs/ui canon wasn't touched — resolve before opening the PR ('flowos ui canon-check --staged'). Non-blocking; set FLOWOS_HOOK_CANON=1 to enforce." -ForegroundColor Yellow
    }
    elseif ($canonExit -eq 1) {
        Write-Host "FlowOS pre-commit: canon-check unavailable (tool/daemon error) — skipped." -ForegroundColor DarkGray
    }
}

# Hook-test gate (#3048): the guardrail hooks in .claude/hooks/ have 11 test suites and
# were wired into NO gate at all — not here, not pre-push, not CI — so they ran only when
# someone remembered. A hook that silently stops working is the #2545 failure mode, and
# these are exactly the files whose breakage is invisible until it costs someone a session.
#
# This gate is only possible as of #3048. Before it, canon-remind and suite-reach leaked
# per-session dedup state into the real /tmp and failed on every run after the first, so a
# commit-time gate would have false-failed on the second commit of any session — and a gate
# that cries wolf gets disabled, which is worse than not having one.
#
# Scoped to staged .claude/hooks changes, and NON-BLOCKING by default like the gates above;
# hard block with FLOWOS_HOOK_HOOKTESTS=1. Skips silently without python3.
$stagedHookFiles = $allStagedFiles | Where-Object { $_ -like ".claude/hooks/*" }
$hookTestPython = if ($stagedHookFiles) { Resolve-PythonInterpreter } else { $null }
if ($stagedHookFiles -and $hookTestPython) {
    Write-Host "FlowOS pre-commit: running hook test suites (staged .claude/hooks changes)"
    # flowos-ops#3343: git runs this hook with GIT_DIR / GIT_INDEX_FILE (and, in a worktree, more) set, and the
    # suites build their own repositories with git. Inherited, those variables point every such git call at THIS
    # repository: five passing suites reported failing, and a run with them set rewrote the worktree's index with
    # objects from the suites' temp repositories and set core.bare=true in the shared clone (measured 2026-12-10).
    # So the suites run without git's local variables, restored afterwards for the rest of this hook.
    # The temp variables too (layer 2): flowos-local-env.ps1 points TMP/TEMP into <repo>/.flowos-tooling/tmp, so a suite's
    # "throwaway" repository was created inside this checkout and board-gate, which reads the nearest .git up from a file,
    # found the real one: 3 of its 92 checks failed only under this hook. Without them Python falls back to the system temp.
    $gitLocalVars = @(git rev-parse --local-env-vars) + @("TMPDIR", "TMP", "TEMP")
    $savedGitVars = @{}
    foreach ($name in $gitLocalVars) {
        # Remove-Item, not SetEnvironmentVariable($name, $null): on Linux pwsh the latter left GIT_DIR= set to an empty
        # string, which git still honours, and every suite then failed.
        if (Test-Path "Env:$name") {
            $savedGitVars[$name] = (Get-Item "Env:$name").Value
            Remove-Item "Env:$name"
        }
    }
    $hookTestFailures = @()
    try {
        foreach ($suite in (Get-ChildItem ".claude/hooks/*.test.py" | Sort-Object Name)) {
            & $hookTestPython.Source $suite.FullName *> $null
            if ($LASTEXITCODE -ne 0) { $hookTestFailures += $suite.Name }
        }
    }
    finally {
        foreach ($name in $savedGitVars.Keys) { Set-Item "Env:$name" $savedGitVars[$name] }
    }
    if ($hookTestFailures) {
        $joined = $hookTestFailures -join ", "
        if ($env:FLOWOS_HOOK_HOOKTESTS -eq "1") {
            throw "FlowOS pre-commit: hook tests BLOCKED this commit (FLOWOS_HOOK_HOOKTESTS=1). Failing: $joined. Run the suite directly to see why. Do not bypass with --no-verify."
        }
        Write-Host "FlowOS pre-commit: hook test suites failing: $joined — run 'python3 .claude/hooks/<name>.test.py' before opening the PR. Non-blocking; set FLOWOS_HOOK_HOOKTESTS=1 to enforce." -ForegroundColor Yellow
    }
    else {
        Write-Host "FlowOS pre-commit: hook test suites pass." -ForegroundColor DarkGray
    }
}

# Script-test gate (#3434): the PowerShell suites under tests/Scripts/ were wired into no gate
# either — the same #3048 shape one directory over. They cover the build script's own decisions
# (which container endpoint the test suites get, which issue number a hook reads off the branch),
# and those decisions are invisible when wrong: dev.ps1 kept running the container suites at an
# endpoint Testcontainers could not open, and reported the fallout as 76 test failures.
#
# Scoped to staged changes in the scripts these suites cover, and NON-BLOCKING by default like
# the gates above; hard block with FLOWOS_HOOK_SCRIPTTESTS=1. Skips silently without pwsh.
$stagedScriptFiles = $allStagedFiles | Where-Object {
    $_ -eq "dev.ps1" -or $_ -like "scripts/tooling/*.ps1" -or $_ -like ".githooks/*.ps1" -or $_ -like "tests/Scripts/*.ps1"
}
if ($stagedScriptFiles) {
    Write-Host "FlowOS pre-commit: running PowerShell script test suites (staged build/hook script changes)"
    $scriptTestFailures = @()
    # A hook runs with GIT_DIR / GIT_INDEX_FILE / GIT_WORK_TREE set; a suite that runs `git init` in a temp
    # directory would then write into THIS repository (core.bare=true, flowos-ops#2778). Hand each suite a
    # process without them, whatever the suite does itself. Remove-Item, not SetEnvironmentVariable($null): on Linux pwsh that leaves an EMPTY `GIT_DIR=`, which git rejects (#11207).
    $gitEnvNames = @("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE")
    $savedGitEnv = @{}
    foreach ($n in $gitEnvNames) { $savedGitEnv[$n] = [Environment]::GetEnvironmentVariable($n); Remove-Item -LiteralPath "Env:$n" -ErrorAction SilentlyContinue }
    foreach ($suite in (Get-ChildItem "tests/Scripts/*.ps1" | Sort-Object Name)) {
        & pwsh -NoProfile -ExecutionPolicy Bypass -File $suite.FullName *> $null
        if ($LASTEXITCODE -ne 0) { $scriptTestFailures += $suite.Name }
    }
    foreach ($n in $gitEnvNames) { if ($null -ne $savedGitEnv[$n]) { [Environment]::SetEnvironmentVariable($n, $savedGitEnv[$n]) } }
    if ($scriptTestFailures) {
        $joined = $scriptTestFailures -join ", "
        if ($env:FLOWOS_HOOK_SCRIPTTESTS -eq "1") {
            throw "FlowOS pre-commit: script tests BLOCKED this commit (FLOWOS_HOOK_SCRIPTTESTS=1). Failing: $joined. Run the suite directly to see why. Do not bypass with --no-verify."
        }
        Write-Host "FlowOS pre-commit: script test suites failing: $joined — run 'pwsh tests/Scripts/<name>.ps1' before opening the PR. Non-blocking; set FLOWOS_HOOK_SCRIPTTESTS=1 to enforce." -ForegroundColor Yellow
    }
    else {
        Write-Host "FlowOS pre-commit: script test suites pass." -ForegroundColor DarkGray
    }
}

if (-not $hasCompilable) {
    Write-Host "FlowOS pre-commit: no compilable files staged — skipping build." -ForegroundColor DarkGray
    try { Invoke-FlowOSTool @("context", "rebuild") }
    catch { Write-Host "FlowOS pre-commit: context index rebuild skipped — $($_.Exception.Message)" -ForegroundColor DarkGray }
    exit 0
}

# The build gate is NON-BLOCKING by default — a commit must not wait on a full
# solution build. Build + tests run on push via the daemon pipeline, which reports
# the flowos/ci check on the PR. Opt in to a local synchronous build (stamp-cached)
# with FLOWOS_HOOK_BUILD=1. gitleaks + staged-file format above stay synchronous —
# they are fast and security-relevant.
if ($env:FLOWOS_HOOK_BUILD -eq "1") {
    $stampDir = Join-Path $repoRoot ".tmp\flowos\build-stamp"
    $stagedTreeHash = (& git write-tree 2>$null).Trim()
    $fastStamp = if (-not [string]::IsNullOrWhiteSpace($stagedTreeHash)) {
        Join-Path $stampDir "fast-$stagedTreeHash.stamp"
    } else { $null }

    if ($fastStamp -and (Test-Path -LiteralPath $fastStamp)) {
        Write-Host "FlowOS pre-commit: build stamp found for staged tree — skipping ./dev.ps1 fast (already passed)." -ForegroundColor DarkGray
    } else {
        Write-Host "FlowOS pre-commit: running ./dev.ps1 fast (FLOWOS_HOOK_BUILD=1)"
        & $devScript fast

        if ($LASTEXITCODE -ne 0) {
            throw "FlowOS pre-commit checks failed."
        }
    }
} else {
    Write-Host "FlowOS pre-commit: build skipped (non-blocking gate). Build + tests run on push via the daemon pipeline (flowos/ci check); opt in to a local sync build with FLOWOS_HOOK_BUILD=1." -ForegroundColor DarkGray
}

# Rebuild context index so guide.md stays fresh (daemon may be offline — non-blocking)
try { Invoke-FlowOSTool @("context", "rebuild") }
catch { Write-Host "FlowOS pre-commit: context index rebuild skipped — $($_.Exception.Message)" -ForegroundColor DarkGray }
