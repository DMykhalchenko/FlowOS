#Requires -Version 7
# PreToolUse hook for Edit|Write|NotebookEdit — mirrors block-edit-on-main.sh.
# Blocks mutating a non-ignored repo file while HEAD is a protected branch (main/master),
# so work begins only after `flowos issue start <N>`.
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
    [Console]::Error.WriteLine("  flowos issue start <N>")
    [Console]::Error.WriteLine("It creates the branch, work-context, and sets the active context — then re-apply the edit.")
    [Console]::Error.WriteLine("(Deliberate one-off override: set FLOWOS_ALLOW_MAIN_EDIT=1.)")
    exit 2
}

# On a feature branch: soft-warn (non-blocking) about the work context.
# FlowOS#3034: this used to look for `.tmp/flowos/work-context/<N>.json`, which nothing writes any
# more — so the note fired on EVERY edit on a numbered branch, including right after a successful
# `flowos issue start`.
# flowos-ops#714: that path is not one that "has never existed", as this comment first claimed —
# `flowos-github work start` wrote it, and 4681d0e8 (#1509) removed the writer while renaming the
# references to it, leaving stale directories on hosts that ran the old tooling and none elsewhere.
# The real store is a single CLI-local file holding ONE context,
# so the useful question is whether it still points at THIS branch's issue (flowos-ops#689/#696).
if ($currentBranch -match '(\d+)$') {
    $issueNum = $Matches[1]
    $dataHome = if ($env:XDG_DATA_HOME) { $env:XDG_DATA_HOME } else { Join-Path $HOME ".local/share" }
    $wc = Join-Path $dataHome "flowos-ops/context.json"
    if (-not (Test-Path $wc)) {
        [Console]::Error.WriteLine("NOTE: no work context recorded ($wc missing). If you skipped 'flowos issue start', the commit/PR template may be unset.")
    }
    else {
        $ctxIssue = $null
        try { $ctxIssue = (Get-Content $wc -Raw | ConvertFrom-Json).issueNumber } catch { }
        if ($null -ne $ctxIssue -and "$ctxIssue" -ne "$issueNum") {
            [Console]::Error.WriteLine("NOTE: work context points at issue #$ctxIssue, but this branch is for #$issueNum. Commands that read it (pr open, pipeline run) will act on #$ctxIssue — run 'flowos issue start $issueNum' to correct it.")
        }
    }
}

exit 0
