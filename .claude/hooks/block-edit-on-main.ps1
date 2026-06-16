#Requires -Version 7
# PreToolUse hook for Edit|Write|NotebookEdit — mirrors block-edit-on-main.sh.
# Blocks mutating a non-ignored repo file while HEAD is a protected branch (main/master),
# so work begins only after `flowos-github work start --issue <N>`.
# Escape hatch: FLOWOS_ALLOW_MAIN_EDIT=1.

$ErrorActionPreference = 'Stop'
$payload = [Console]::In.ReadToEnd()
$json    = $payload | ConvertFrom-Json
$path    = [string]($json.tool_input.file_path)
if (-not $path) { $path = [string]($json.tool_input.notebook_path) }
if (-not $path) { exit 0 }

$projectDir = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { '.' }
$repoRoot   = git -C $projectDir rev-parse --show-toplevel 2>$null
if (-not $repoRoot) { exit 0 }

if ([System.IO.Path]::IsPathRooted($path)) { $abs = $path } else { $abs = Join-Path $repoRoot $path }
$abs      = [System.IO.Path]::GetFullPath($abs)
$rootFull = [System.IO.Path]::GetFullPath($repoRoot)

# Only police files that live inside this repository.
if (-not $abs.StartsWith($rootFull + [System.IO.Path]::DirectorySeparatorChar)) { exit 0 }
$rel = $abs.Substring($rootFull.Length + 1).Replace([System.IO.Path]::DirectorySeparatorChar, '/')

# Never police gitignored / tooling-scratch paths.
git -C $repoRoot check-ignore -q -- $rel 2>$null
if ($LASTEXITCODE -eq 0) { exit 0 }

$currentBranch = git -C $repoRoot rev-parse --abbrev-ref HEAD 2>$null

if ($currentBranch -match '^(main|master)$') {
    if ($env:FLOWOS_ALLOW_MAIN_EDIT -eq '1') {
        [Console]::Error.WriteLine("FLOWOS_ALLOW_MAIN_EDIT=1 — allowing edit of '$rel' on protected branch '$currentBranch'.")
        exit 0
    }
    [Console]::Error.WriteLine("BLOCKED: refusing to edit repo file '$rel' on protected branch '$currentBranch'.")
    [Console]::Error.WriteLine("Start work through the lifecycle first:")
    [Console]::Error.WriteLine("  flowos-github work start --issue <N>")
    [Console]::Error.WriteLine("It creates the branch, work-context, and commit template — then re-apply the edit.")
    [Console]::Error.WriteLine("(Deliberate one-off override: set FLOWOS_ALLOW_MAIN_EDIT=1.)")
    exit 2
}

# On a feature branch: soft-warn (non-blocking) when no work-context exists for it.
if ($currentBranch -match '(\d+)$') {
    $issueNum = $Matches[1]
    $wc = Join-Path $repoRoot ".tmp/flowos/work-context/$issueNum.json"
    if (-not (Test-Path $wc)) {
        [Console]::Error.WriteLine("NOTE: no work-context for issue #$issueNum ($wc missing). If you skipped 'flowos-github work start', the commit/PR template may be unset.")
    }
}

exit 0
