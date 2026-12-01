<#
.SYNOPSIS
    Finds a tool binary for a git hook running in a checkout that may be a linked worktree (#11207).
.DESCRIPTION
    `.flowos-tooling/bin` is untracked, so a linked worktree has none: `./dev.ps1 setup` filled the main checkout's
    copy only. Order: this checkout's own bin, the main checkout's bin (the parent of the git common dir), then PATH.
    Returns $null when none has it; the caller decides whether that blocks.
#>
function Get-MainCheckoutRoot {
    param([Parameter(Mandatory = $true)][string]$RepoRoot)

    $common = & git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($common)) { return $RepoRoot }
    $common = ([string]$common).Trim()
    if ((Split-Path -Leaf $common) -ne ".git") { return $RepoRoot }
    return (Split-Path -Parent $common)
}

function Resolve-HookTool {
    param(
        [Parameter(Mandatory = $true)][string]$RepoRoot,
        [Parameter(Mandatory = $true)][string]$Name
    )

    $exeSuffix = if ($IsWindows) { ".exe" } else { "" }
    $roots = @($RepoRoot, (Get-MainCheckoutRoot -RepoRoot $RepoRoot)) | Select-Object -Unique
    foreach ($root in $roots) {
        $candidate = Join-Path $root ".flowos-tooling/bin/$Name$exeSuffix"
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }

    $found = Get-Command "$Name$exeSuffix" -ErrorAction SilentlyContinue
    if (-not $found) { $found = Get-Command $Name -ErrorAction SilentlyContinue }
    if ($found) { return $found.Source }
    return $null
}
