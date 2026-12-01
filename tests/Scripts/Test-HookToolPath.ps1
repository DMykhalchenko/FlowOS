#Requires -Version 7.0
<#
.SYNOPSIS
    Pins how a git hook finds a tool when the checkout is a linked worktree (#11207).
.DESCRIPTION
    `.flowos-tooling/bin` is untracked and lives in the main checkout only; a hook run from a linked worktree must
    still find gitleaks/shfmt there. Run with: pwsh tests/Scripts/Test-HookToolPath.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

function Assert-Equal {
    param($Expected, $Actual, $Label)
    if ($Expected -ne $Actual) {
        Write-Host "FAIL: $Label — expected '$Expected', got '$Actual'" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

# A hook runs with GIT_DIR / GIT_INDEX_FILE set; a `git init` below would then write into the real repository.
# Remove-Item, not SetEnvironmentVariable($null): on Linux pwsh the latter leaves an EMPTY `GIT_DIR=` that git rejects.
foreach ($n in @("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE")) {
    Remove-Item -LiteralPath "Env:$n" -ErrorAction SilentlyContinue
}

. (Join-Path $PSScriptRoot "../../scripts/tooling/hook-tool-path.ps1")

$root = Join-Path ([IO.Path]::GetTempPath()) ("hook-tool-path-" + [guid]::NewGuid().ToString("N"))
$main = Join-Path $root "main"
$linked = Join-Path $root "linked"
try {
    New-Item -ItemType Directory -Path $main -Force | Out-Null
    & git -C $main init -q -b main
    & git -C $main -c user.name=t -c user.email=t@example.test commit -q --allow-empty -m init
    & git -C $main worktree add -q $linked -b linked
    $exeSuffix = if ($IsWindows) { ".exe" } else { "" }
    $name = "hooktooltest" + [guid]::NewGuid().ToString("N").Substring(0, 8)
    New-Item -ItemType Directory -Path (Join-Path $main ".flowos-tooling/bin") -Force | Out-Null
    $mainTool = Join-Path $main ".flowos-tooling/bin/$name$exeSuffix"
    Set-Content -LiteralPath $mainTool -Value "x"

    Assert-Equal (Resolve-Path $main).Path (Resolve-Path (Get-MainCheckoutRoot -RepoRoot $linked)).Path "a linked worktree names the main checkout"
    Assert-Equal (Resolve-Path $main).Path (Resolve-Path (Get-MainCheckoutRoot -RepoRoot $main)).Path "the main checkout names itself"
    Assert-Equal (Resolve-Path $mainTool).Path (Resolve-Path (Resolve-HookTool -RepoRoot $linked -Name $name)).Path "a tool only in the main checkout's bin is found from the worktree"

    New-Item -ItemType Directory -Path (Join-Path $linked ".flowos-tooling/bin") -Force | Out-Null
    $ownTool = Join-Path $linked ".flowos-tooling/bin/$name$exeSuffix"
    Set-Content -LiteralPath $ownTool -Value "x"
    Assert-Equal (Resolve-Path $ownTool).Path (Resolve-Path (Resolve-HookTool -RepoRoot $linked -Name $name)).Path "the worktree's own bin wins over the main checkout's"

    Assert-Equal $null (Resolve-HookTool -RepoRoot $linked -Name ("absent" + [guid]::NewGuid().ToString("N"))) "a tool nobody has is null, not a guess"

    $notRepo = Join-Path $root "plain"
    New-Item -ItemType Directory -Path $notRepo -Force | Out-Null
    Assert-Equal (Resolve-Path $notRepo).Path (Resolve-Path (Get-MainCheckoutRoot -RepoRoot $notRepo)).Path "outside a repository the root stays as given"
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "`n$failures test(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host "`nAll tests passed." -ForegroundColor Green
exit 0
