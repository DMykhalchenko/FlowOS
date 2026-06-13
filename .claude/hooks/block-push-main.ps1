#Requires -Version 7
# PreToolUse(PowerShell) hook — mirrors block-push-main.sh for the PowerShell tool.
# Blocks git push commands that target main or master.

$ErrorActionPreference = 'Stop'
$payload = [Console]::In.ReadToEnd()
$json    = $payload | ConvertFrom-Json
$cmd     = [string]($json.tool_input.command)

if (-not $cmd) { exit 0 }

# Only check git push commands.
if ($cmd -notmatch '(?:^|[^a-zA-Z0-9_])git\s+push') { exit 0 }

# Block explicit refspecs targeting main/master (e.g. "git push origin main", "git push origin +HEAD:main").
if ($cmd -match '(?:^|\s)\+?(?:[^:\s]+:)?(?:main|master)(?:\s|$)') {
    [Console]::Error.WriteLine("BLOCKED: push to protected 'main' is forbidden by FlowOS.")
    exit 2
}

# Block bare "git push" or "git push origin" when the current branch is main/master.
if ($cmd -match '(?:^|[^a-zA-Z0-9_])git\s+push(?:\s*$|\s+(?:origin|--[a-z-]+)\s*$)') {
    $projectDir    = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { '.' }
    $currentBranch = git -C $projectDir rev-parse --abbrev-ref HEAD 2>$null
    if ($currentBranch -match '^(main|master)$') {
        [Console]::Error.WriteLine("BLOCKED: current branch '$currentBranch' is protected. Make a PR instead of a direct push.")
        exit 2
    }
}

exit 0
