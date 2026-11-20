#Requires -Version 7.0
<#
.SYNOPSIS
    Validates the CI change-scope classifier (flowos-ops#2537, A1).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/ci-scope.ps1. Pins the property that matters: `light` is
    granted only to a change made ENTIRELY of documentation and process files, and every doubt —
    an unlisted path, a docs path the build consumes, an empty or unreadable diff, an event that is
    not a pull request — resolves to `full`. Also drives Resolve-CiScope against a throwaway git repo
    (no mocks), and checks the build-input derivation against this repository's own build files.

    Run with: pwsh tests/Scripts/Test-CiScope.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

# This test creates and commits to throwaway git repositories. Run from a git hook (the pre-commit
# hook runs the script tests), the process inherits GIT_DIR / GIT_INDEX_FILE / GIT_WORK_TREE, which
# make every `git -C <temp>` act on the REAL repository instead: `git init` wrote core.bare=true into
# the shared config (breaking the main checkout), `git config user.email` wrote an identity into it,
# and `git add -A` replaced the real index, so the commit being made recorded a two-file tree
# (2026-10-23). Scrub them for this process before the first git call.
foreach ($name in @("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE")) {
    Remove-Item -Path "Env:$name" -ErrorAction SilentlyContinue
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/ci-scope.ps1")

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) {
        Write-Host "FAIL: $Label" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

function Scope([string[]]$Files, [string[]]$Inputs = @()) { (Get-CiScope -ChangedFiles $Files -DocsBuildInputs $Inputs).Scope }

# --- the allowlist -----------------------------------------------------------------------------------
Assert-True ((Scope @("docs/ui/redesign/canvas/a.html", "docs/ui/redesign/board-index.md")) -eq "light") "boards and the index under docs/ are light"
Assert-True ((Scope @(".claude/hooks/x.py", ".claude/skills/flowos-build/SKILL.md")) -eq "light") ".claude/ is light"
Assert-True ((Scope @("README.md", "AGENTS.md", "CLAUDE.md")) -eq "light") "root markdown is light"
Assert-True ((Scope @(".github/ISSUE_TEMPLATE/bug.yml", ".github/pull_request_template.md")) -eq "light") "issue and PR templates are light"
Assert-True ((Scope @("LICENSE", "NOTICE")) -eq "light") "LICENSE and NOTICE are light"
Assert-True ((Scope @("docs\\ui\\a.md")) -eq "light") "a Windows-style path is normalised"

# --- the `none` scope (flowos-ops#2878) --------------------------------------------------------------
Assert-True ((Scope @(".claude/rules/learned-gotchas.md")) -eq "none") "a learned-*.md file alone is none"
Assert-True ((Scope @(".claude/rules/learned-gotchas.md", ".claude/rules/learned-flowos-cli.md")) -eq "none") "several learned-*.md files are none"
Assert-True ((Scope @(".claude/rules/learned-gotchas.md", "docs/process/x.md")) -eq "light") "a learned file plus a docs file stays light"
Assert-True ((Scope @(".claude/rules/learned-gotchas.md", "src/Web/FlowOS.Web/Program.cs")) -eq "full") "a learned file plus code stays full"
Assert-True ((Scope @(".claude/rules/hooks.md")) -eq "light") "hooks.md is a path-scoped rule, not a living file: light"
Assert-True ((Scope @(".claude/rules/learned-x.txt")) -eq "light") "only .md under learned- counts"
Assert-True ((Scope @(".claude/rules/sub/learned-x.md")) -eq "light") "a nested learned file does not count"
Assert-True ((Scope @(".claude/hooks/learned-x.md")) -eq "light") "learned-*.md elsewhere in .claude/ does not count"

# --- everything else is full -------------------------------------------------------------------------
foreach ($path in @(
        "src/Web/FlowOS.Web/Pages/Index.razor", "tests/Unit/X/YTests.cs", "pro/Billing/A.cs", "FlowOS.sln",
        "Directory.Build.props", "Directory.Packages.props", "global.json", "NuGet.Config", "VERSION",
        "Containerfile", ".containerignore", "dev.ps1", ".editorconfig", "package.json", "package-lock.json",
        "config/appsettings.json", "scripts/tooling/ci-scope.ps1", ".github/workflows/ci.yml",
        ".github/dependabot.yml", ".githooks/pre-commit", "something-new/at-the-top.txt", "src/Web/Legal/terms.md")) {
    Assert-True ((Scope @($path)) -eq "full") "$path is full"
}

Assert-True ((Scope @("docs/a.md", "src/B.cs")) -eq "full") "one heavy path among light ones makes the whole change full"
Assert-True ((Scope @()) -eq "full") "an empty change list is full, not light"
Assert-True ((Scope @("", "  ")) -eq "full") "blank entries are not paths: full"
Assert-True ((Scope @("docs/a.md", "src/B.cs", "docs/c.md")) -eq "full") "order does not matter"

# a file moved out of src/ into docs/ lists both paths under --no-renames
Assert-True ((Scope @("src/Web/Old.razor", "docs/old.md")) -eq "full") "a move out of src/ into docs/ is full"

# --- docs/ paths the build consumes ------------------------------------------------------------------
$inputs = @("docs/changelog/", "docs/ui/icon-registry.solar.reference.json")
Assert-True ((Scope @("docs/changelog/2026-w43.md") $inputs) -eq "full") "an embedded changelog file is full"
Assert-True ((Scope @("docs/ui/icon-registry.solar.reference.json") $inputs) -eq "full") "the icon registry the Containerfile COPYs is full"
Assert-True ((Scope @("docs/ui/redesign/a.md") $inputs) -eq "light") "other docs/ui files stay light"

$real = Get-DocsBuildInput -Root $repoRoot
Assert-True (($real -contains "docs/changelog/") -and ($real -contains "docs/ui/icon-registry.solar.reference.json")) "derived from this repo's build files: the changelog embed and the icon registry"
Assert-True (@($real).Count -le 6) "derivation did not sweep in every docs mention ($(@($real).Count) inputs)"

# --- derivation on a controlled tree -----------------------------------------------------------------
function Initialize-TempRepo {
    $dir = Join-Path ([System.IO.Path]::GetTempPath()) "ci-scope-test-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $dir | Out-Null
    & git -C $dir init -q -b main 2>&1 | Out-Null
    & git -C $dir config user.email "t@example.invalid"
    & git -C $dir config user.name "t"
    & git -C $dir config commit.gpgsign false
    return $dir
}

$tmp = Initialize-TempRepo
try {
    New-Item -ItemType Directory -Path (Join-Path $tmp "src") | Out-Null
    Set-Content -LiteralPath (Join-Path $tmp "src/A.csproj") -Value @'
<Project>
  <!-- see docs/process/not-an-input.md for the rationale -->
  <ItemGroup>
    <EmbeddedResource Include="..\docs\embedded\*.md" />
  </ItemGroup>
</Project>
'@
    Set-Content -LiteralPath (Join-Path $tmp "Containerfile") -Value @'
# docs/process/also-not-an-input.md is only mentioned here
COPY docs/copied/file.json ./docs/copied/file.json
'@
    & git -C $tmp add -A
    $derived = Get-DocsBuildInput -Root $tmp
    Assert-True (($derived -contains "docs/embedded/") -and ($derived -contains "docs/copied/file.json")) "an attribute value and a COPY line are inputs"
    Assert-True (-not ($derived | Where-Object { $_ -match "not-an-input" })) "paths in comments are not inputs"

    # --- Resolve-CiScope against real git ----------------------------------------------------------
    & git -C $tmp commit -q -m base
    $baseSha = (& git -C $tmp rev-parse HEAD).Trim()

    $clone = Join-Path ([System.IO.Path]::GetTempPath()) "ci-scope-clone-$([guid]::NewGuid().ToString('N'))"
    & git clone -q $tmp $clone 2>&1 | Out-Null
    & git -C $clone config user.email "t@example.invalid"
    & git -C $clone config user.name "t"
    & git -C $clone config commit.gpgsign false

    Push-Location $clone
    try {
        New-Item -ItemType Directory -Path (Join-Path $clone "docs") -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $clone "docs/note.md") -Value "x"
        & git add -A; & git commit -q -m "docs only"
        $docsOnly = Resolve-CiScope -EventName "pull_request" -BaseSha $baseSha
        Assert-True ($docsOnly.Scope -eq "light") "a pull request that only adds a docs file is light ($($docsOnly.Reason))"

        New-Item -ItemType Directory -Path (Join-Path $clone "docs/embedded") -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $clone "docs/embedded/e.md") -Value "x"
        & git add -A; & git commit -q -m "embedded docs"
        Assert-True ((Resolve-CiScope -EventName "pull_request" -BaseSha $baseSha).Scope -eq "full") "a pull request that adds an embedded docs file is full"

        & git reset -q --hard $baseSha
        Set-Content -LiteralPath (Join-Path $clone "src/B.cs") -Value "class B {}"
        & git add -A; & git commit -q -m "code"
        Assert-True ((Resolve-CiScope -EventName "pull_request" -BaseSha $baseSha).Scope -eq "full") "a pull request that adds source is full"

        Assert-True ((Resolve-CiScope -EventName "push" -BaseSha $baseSha).Scope -eq "full") "a push is full"
        Assert-True ((Resolve-CiScope -EventName "workflow_dispatch" -BaseSha "").Scope -eq "full") "a manual dispatch is full"
        Assert-True ((Resolve-CiScope -EventName "pull_request" -BaseSha "").Scope -eq "full") "an unknown base is full"
        Assert-True ((Resolve-CiScope -EventName "pull_request" -BaseSha "0123456789012345678901234567890123456789").Scope -eq "full") "a base that cannot be fetched is full"
    }
    finally {
        Pop-Location
        Remove-Item -LiteralPath $clone -Recurse -Force -ErrorAction SilentlyContinue
    }

    # No build files to read the docs inputs from: cannot tell, so full.
    $bareTree = Initialize-TempRepo
    try {
        Set-Content -LiteralPath (Join-Path $bareTree "a.txt") -Value "x"
        & git -C $bareTree add -A
        Assert-True ($null -eq (Get-DocsBuildInput -Root $bareTree)) "a tree with no build files cannot say what is an input: null, not an empty list"
    }
    finally { Remove-Item -LiteralPath $bareTree -Recurse -Force -ErrorAction SilentlyContinue }
}
finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All CI-scope assertions passed." -ForegroundColor Green
